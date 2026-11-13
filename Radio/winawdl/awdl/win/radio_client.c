/* SPDX-License-Identifier: GPL-3.0-or-later */
/* Modified by the AirDows project on 2026-12-25 for the Windows release. */
#include "radio_client.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <stdlib.h>
#include <string.h>

#include "log.h"
#include "radio_link.h"

#define SLOT_COUNT 2048
#define PIPE_READ_BUF 65536
#define RADIO_SHM_MAGIC 0x4E4B5348u
#define RADIO_SHM_VERSION 1u
#define RADIO_SHM_RING_SIZE (4u * 1024u * 1024u)
#define RADIO_SHM_RING_MASK (RADIO_SHM_RING_SIZE - 1u)
#define RADIO_LINK_CAP_SHM_GLOBAL 1u
#define RADIO_LINK_CAP_SHM_LOCAL 2u

struct radio_shm_ring {
	volatile LONG write_pos;
	volatile LONG pad0[15];
	volatile LONG read_pos;
	volatile LONG waiting;
	volatile LONG pad1[14];
	uint8_t data[RADIO_SHM_RING_SIZE];
};

struct radio_shm_layout {
	uint32_t magic;
	uint32_t version;
	volatile LONG epoch;
	volatile LONG client_ready;
	uint32_t reserved[12];
	struct radio_shm_ring rx;
	struct radio_shm_ring tx;
};
_Static_assert(sizeof(struct radio_shm_ring) == 128u + RADIO_SHM_RING_SIZE, "shm ring ABI");
_Static_assert(sizeof(struct radio_shm_layout) == 64u + 2u * sizeof(struct radio_shm_ring), "shm layout ABI");

static void shm_write_bytes(uint8_t *ring, uint32_t pos, const uint8_t *src, uint32_t n) {
	uint32_t idx = pos & RADIO_SHM_RING_MASK;
	uint32_t first = RADIO_SHM_RING_SIZE - idx;
	if (first > n) first = n;
	memcpy(ring + idx, src, first);
	if (n > first) memcpy(ring, src + first, n - first);
}

static void shm_read_bytes(const uint8_t *ring, uint32_t pos, uint8_t *dst, uint32_t n) {
	uint32_t idx = pos & RADIO_SHM_RING_MASK;
	uint32_t first = RADIO_SHM_RING_SIZE - idx;
	if (first > n) first = n;
	memcpy(dst, ring + idx, first);
	if (n > first) memcpy(dst + first, ring, n - first);
}
#define CONNECT_TIMEOUT_MS 15000
#define CONNECT_RETRY_MS 100
#define HELLO_TIMEOUT_MS 10000

struct slot {
	int length;
	uint8_t frame[RADIO_CLIENT_MAX_FRAME];
};

struct radio_client {
	HANDLE pipe;
	HANDLE reader;
	HANDLE rx_event;    /* auto-reset: a frame was queued */
	HANDLE hello_event; /* manual-reset: the hello arrived */
	HANDLE read_done;
	HANDLE write_done;
	CRITICAL_SECTION queue_lock;
	CRITICAL_SECTION write_lock;
	struct slot *slots;
	int head, count;
	uint64_t dropped;
	uint32_t version;
	uint8_t channel;
	uint8_t width_mhz;
	volatile LONG closing;
	void (*on_disconnect)(void);
	uint8_t *pipe_buf;
	DWORD pipe_pos, pipe_len;
	HANDLE shm_map;
	HANDLE shm_rx_event;
	HANDLE shm_tx_event;
	struct radio_shm_layout *shm;
};

/* The pipe is overlapped so the reader thread never blocks a send. */
static BOOL finish(struct radio_client *client, OVERLAPPED *io, BOOL started, DWORD *transferred) {
	if (!started && GetLastError() != ERROR_IO_PENDING)
		return FALSE;
	return GetOverlappedResult(client->pipe, io, transferred, TRUE);
}

static BOOL read_exact(struct radio_client *client, void *data, DWORD length) {
	uint8_t *bytes = data;
	while (length > 0) {
		if (client->pipe_pos == client->pipe_len) {
			OVERLAPPED io = {.hEvent = client->read_done};
			DWORD got = 0;
			BOOL started = ReadFile(client->pipe, client->pipe_buf, PIPE_READ_BUF, &got, &io);
			if (!finish(client, &io, started, &got) || got == 0)
				return FALSE;
			client->pipe_pos = 0;
			client->pipe_len = got;
		}
		DWORD avail = client->pipe_len - client->pipe_pos;
		DWORD step = length < avail ? length : avail;
		memcpy(bytes, client->pipe_buf + client->pipe_pos, step);
		client->pipe_pos += step;
		bytes += step;
		length -= step;
	}
	return TRUE;
}

static void try_open_shm(struct radio_client *client, uint8_t cap) {
	const char *map_name = (cap & RADIO_LINK_CAP_SHM_GLOBAL) ? "Global\\airdows-radio-shm-v1"
	                     : (cap & RADIO_LINK_CAP_SHM_LOCAL)  ? "Local\\airdows-radio-shm-v1" : NULL;
	const char *rx_name  = (cap & RADIO_LINK_CAP_SHM_GLOBAL) ? "Global\\airdows-radio-shm-rx-v1"
	                     : "Local\\airdows-radio-shm-rx-v1";
	const char *tx_name  = (cap & RADIO_LINK_CAP_SHM_GLOBAL) ? "Global\\airdows-radio-shm-tx-v1"
	                     : "Local\\airdows-radio-shm-tx-v1";
	if (!map_name)
		return;
	HANDLE map = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, map_name);
	if (!map)
		return;
	struct radio_shm_layout *shm =
	    MapViewOfFile(map, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(struct radio_shm_layout));
	if (!shm || shm->magic != RADIO_SHM_MAGIC || shm->version != RADIO_SHM_VERSION) {
		if (shm) UnmapViewOfFile(shm);
		CloseHandle(map);
		return;
	}
	HANDLE rx_ev = OpenEventA(SYNCHRONIZE | EVENT_MODIFY_STATE, FALSE, rx_name);
	HANDLE tx_ev = OpenEventA(SYNCHRONIZE | EVENT_MODIFY_STATE, FALSE, tx_name);
	if (!rx_ev || !tx_ev) {
		if (rx_ev) CloseHandle(rx_ev);
		if (tx_ev) CloseHandle(tx_ev);
		UnmapViewOfFile(shm);
		CloseHandle(map);
		return;
	}
	client->shm_map = map;
	client->shm_rx_event = rx_ev;
	client->shm_tx_event = tx_ev;
	client->shm = shm;
	EnterCriticalSection(&client->queue_lock);
	if (client->count == 0 && client->slots) {
		free(client->slots);
		client->slots = NULL;
	}
	LeaveCriticalSection(&client->queue_lock);
	InterlockedExchange(&shm->rx.waiting, 1);
	MemoryBarrier();
	InterlockedExchange(&shm->client_ready, 1);
	log_info("radio data plane: zero-pipe shared-memory rings active (4 MiB RX + 4 MiB TX)");
}

static BOOL write_all(struct radio_client *client, const void *data, DWORD length) {
	const uint8_t *bytes = data;
	while (length > 0) {
		OVERLAPPED io = {.hEvent = client->write_done};
		DWORD put = 0;
		BOOL started = WriteFile(client->pipe, bytes, length, &put, &io);
		if (!finish(client, &io, started, &put))
			return FALSE;
		bytes += put;
		length -= put;
	}
	return TRUE;
}

static void queue_frame(struct radio_client *client, const uint8_t *frame, uint32_t length) {
	if (length > RADIO_CLIENT_MAX_FRAME)
		return;
	EnterCriticalSection(&client->queue_lock);
	if (client->count == SLOT_COUNT) {
		/* The loop fell behind: the oldest frame is the least useful one. */
		client->head = (client->head + 1) % SLOT_COUNT;
		client->count--;
		client->dropped++;
	}
	struct slot *slot = &client->slots[(client->head + client->count) % SLOT_COUNT];
	slot->length = (int) length;
	memcpy(slot->frame, frame, length);
	client->count++;
	LeaveCriticalSection(&client->queue_lock);
	SetEvent(client->rx_event);
}

static DWORD WINAPI reader_main(void *arg) {
	struct radio_client *client = arg;
	uint8_t *payload = malloc(RADIO_LINK_MAX_PAYLOAD);
	struct radio_link_header header;

	while (payload && read_exact(client, &header, sizeof(header))) {
		if (header.length > RADIO_LINK_MAX_PAYLOAD ||
		    (header.length && !read_exact(client, payload, header.length)))
			break;
		if (header.type == RADIO_LINK_RX) {
			if (!client->shm && client->slots)
				queue_frame(client, payload, header.length);
		} else if (header.type == RADIO_LINK_HELLO &&
			   header.length == sizeof(struct radio_link_hello)) {
			const struct radio_link_hello *hello = (const void *) payload;
			client->version = hello->version;
			client->channel = hello->channel;
			client->width_mhz = hello->width_mhz;
			try_open_shm(client, hello->reserved[0]);
			SetEvent(client->hello_event);
		}
	}
	free(payload);
	if (!client->closing) {
		log_error("radio daemon disconnected");
		if (client->on_disconnect)
			client->on_disconnect();
	}
	return 0;
}

/* The daemon may still be starting, or its single pipe instance may still be
 * tied to a client that just left, so keep trying for a while. */
static HANDLE connect_pipe(void) {
	ULONGLONG deadline = GetTickCount64() + CONNECT_TIMEOUT_MS;
	for (;;) {
		HANDLE pipe = CreateFileA(RADIO_LINK_PIPE_NAME, GENERIC_READ | GENERIC_WRITE, 0,
					  NULL, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, NULL);
		if (pipe != INVALID_HANDLE_VALUE)
			return pipe;
		DWORD error = GetLastError();
		BOOL may_appear = error == ERROR_FILE_NOT_FOUND || error == ERROR_PIPE_BUSY;
		if (!may_appear || GetTickCount64() >= deadline) {
			SetLastError(error);
			return INVALID_HANDLE_VALUE;
		}
		Sleep(CONNECT_RETRY_MS);
	}
}

struct radio_client *radio_client_open(void (*on_disconnect)(void)) {
	HANDLE pipe = connect_pipe();
	if (pipe == INVALID_HANDLE_VALUE) {
		log_error("cannot reach the radio daemon at %s (error %lu)", RADIO_LINK_PIPE_NAME,
			  GetLastError());
		return NULL;
	}

	struct radio_client *client = calloc(1, sizeof(*client));
	client->pipe = pipe;
	client->on_disconnect = on_disconnect;
	client->slots = calloc(SLOT_COUNT, sizeof(*client->slots));
	client->pipe_buf = malloc(PIPE_READ_BUF);
	client->rx_event = CreateEventA(NULL, FALSE, FALSE, NULL);
	client->hello_event = CreateEventA(NULL, TRUE, FALSE, NULL);
	client->read_done = CreateEventA(NULL, TRUE, FALSE, NULL);
	client->write_done = CreateEventA(NULL, TRUE, FALSE, NULL);
	InitializeCriticalSection(&client->queue_lock);
	InitializeCriticalSection(&client->write_lock);
	client->reader = CreateThread(NULL, 0, reader_main, client, 0, NULL);

	if (WaitForSingleObject(client->hello_event, HELLO_TIMEOUT_MS) != WAIT_OBJECT_0 ||
	    client->version != RADIO_LINK_VERSION) {
		log_error("radio daemon did not greet with protocol version %u",
			  RADIO_LINK_VERSION);
		radio_client_close(client);
		return NULL;
	}
	return client;
}

void radio_client_close(struct radio_client *client) {
	if (!client)
		return;
	InterlockedExchange(&client->closing, 1);
	CancelIoEx(client->pipe, NULL);
	WaitForSingleObject(client->reader, INFINITE);
	CloseHandle(client->reader);
	CloseHandle(client->pipe);
	CloseHandle(client->rx_event);
	CloseHandle(client->hello_event);
	CloseHandle(client->read_done);
	CloseHandle(client->write_done);
	DeleteCriticalSection(&client->queue_lock);
	DeleteCriticalSection(&client->write_lock);
	if (client->dropped)
		log_warn("%llu received frames were dropped unread",
			 (unsigned long long) client->dropped);
	if (client->shm) {
		InterlockedExchange(&client->shm->client_ready, 0);
		UnmapViewOfFile(client->shm);
	}
	if (client->shm_map) CloseHandle(client->shm_map);
	if (client->shm_rx_event) CloseHandle(client->shm_rx_event);
	if (client->shm_tx_event) CloseHandle(client->shm_tx_event);
	free(client->pipe_buf);
	free(client->slots);
	free(client);
}

void *radio_client_rx_event(const struct radio_client *client) {
	return client->shm_rx_event ? client->shm_rx_event : client->rx_event;
}

uint8_t radio_client_channel(const struct radio_client *client) {
	return client->channel;
}

uint8_t radio_client_width_mhz(const struct radio_client *client) {
	return client->width_mhz;
}

static int shm_pop_rx(struct radio_client *client, uint8_t *frame) {
	struct radio_shm_ring *ring = &client->shm->rx;
	for (int attempt = 0; attempt < 2; attempt++) {
		uint32_t r = (uint32_t) ring->read_pos;
		uint32_t w = (uint32_t) InterlockedCompareExchange(&ring->write_pos, 0, 0);
		if (w == r) {
			if (attempt == 0) {
				ResetEvent(client->shm_rx_event);
				InterlockedExchange(&ring->waiting, 1);
				MemoryBarrier();
				continue;
			}
			return 0;
		}
		if (attempt == 1) {
			InterlockedExchange(&ring->waiting, 0);
			SetEvent(client->shm_rx_event);
		}
		MemoryBarrier();
		uint32_t len = 0;
		shm_read_bytes(ring->data, r, (uint8_t *) &len, 4u);
		uint32_t total = (4u + len + 3u) & ~3u;
		if (len == 0 || len > RADIO_CLIENT_MAX_FRAME || (w - r) < total) {
			InterlockedExchange(&ring->read_pos, (LONG) w);
			return 0;
		}
		shm_read_bytes(ring->data, r + 4u, frame, len);
		MemoryBarrier();
		InterlockedExchange(&ring->read_pos, (LONG) (r + total));
		return (int) len;
	}
	return 0;
}

int radio_client_pop(struct radio_client *client, uint8_t *frame) {
	if (client->shm)
		return shm_pop_rx(client, frame);
	int length = 0;
	EnterCriticalSection(&client->queue_lock);
	if (client->count > 0) {
		const struct slot *slot = &client->slots[client->head];
		length = slot->length;
		memcpy(frame, slot->frame, (size_t) length);
		client->head = (client->head + 1) % SLOT_COUNT;
		client->count--;
	}
	LeaveCriticalSection(&client->queue_lock);
	return length;
}

int radio_client_has_frame(struct radio_client *client) {
	if (client->shm) {
		struct radio_shm_ring *ring = &client->shm->rx;
		return (uint32_t) InterlockedCompareExchange(&ring->write_pos, 0, 0) !=
		       (uint32_t) ring->read_pos;
	}
	EnterCriticalSection(&client->queue_lock);
	int waiting = client->count > 0;
	LeaveCriticalSection(&client->queue_lock);
	return waiting;
}

int radio_client_send(struct radio_client *client, uint16_t type, const uint8_t *payload,
		      uint32_t length) {
	if (type == RADIO_LINK_TX && client->shm && length > 0 && length <= RADIO_LINK_MAX_PAYLOAD) {
		struct radio_shm_ring *ring = &client->shm->tx;
		uint32_t total = (4u + length + 3u) & ~3u;
		for (int spins = 0; spins < 2000; spins++) {
			uint32_t w = (uint32_t) ring->write_pos;
			uint32_t r = (uint32_t) InterlockedCompareExchange(&ring->read_pos, 0, 0);
			if (RADIO_SHM_RING_SIZE - (w - r) >= total) {
				shm_write_bytes(ring->data, w, (const uint8_t *) &length, 4u);
				shm_write_bytes(ring->data, w + 4u, payload, length);
				MemoryBarrier();
				InterlockedExchange(&ring->write_pos, (LONG) (w + total));
				if (client->shm_tx_event && InterlockedCompareExchange(&ring->waiting, 0, 1) == 1)
					SetEvent(client->shm_tx_event);
				return 0;
			}
			YieldProcessor();
		}
		return 0; /* ring full under stall: drop rather than block AWDL sync */
	}
	struct radio_link_header header = {.type = type, .length = length};
	/* Header and frame in one write: one system call a frame, not two. */
	static uint8_t message[sizeof(struct radio_link_header) + RADIO_CLIENT_MAX_FRAME];
	BOOL ok;
	EnterCriticalSection(&client->write_lock);
	if (length <= RADIO_CLIENT_MAX_FRAME) {
		memcpy(message, &header, sizeof(header));
		if (length)
			memcpy(message + sizeof(header), payload, length);
		ok = write_all(client, message, (DWORD) sizeof(header) + length);
	} else {
		ok = write_all(client, &header, sizeof(header)) &&
		     write_all(client, payload, length);
	}
	LeaveCriticalSection(&client->write_lock);
	return ok ? 0 : -1;
}
