/* SPDX-License-Identifier: GPL-3.0-or-later */
/* Modified by the AirDows project on 2026-12-25 for the Windows release. */
/* Windows replacement for OWL's daemon/io.c. The "WLAN device" is the radio
 * daemon reached over its pipe, and the host device is a Wintun adapter. */
#include "io.h"

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <bcrypt.h>
#include <errno.h>
#include <stdio.h>
#include <string.h>

/* upstream (#142): the AWDL address the service derived for this machine.
 * A fresh random one per run makes every peer's neighbour cache and mDNS
 * record stale, so they keep answering on an address that is gone. */
static struct ether_addr fixed_ether_addr;
static int fixed_ether_addr_set;

int winawdl_set_fixed_mac(const char *text) {
	unsigned v[ETHER_ADDR_LEN];
	int i;

	if (sscanf(text, "%x:%x:%x:%x:%x:%x", &v[0], &v[1], &v[2], &v[3], &v[4],
		   &v[5]) != ETHER_ADDR_LEN)
		return -EINVAL;
	for (i = 0; i < ETHER_ADDR_LEN; i++) {
		if (v[i] > 0xff)
			return -EINVAL;
		fixed_ether_addr.ether_addr_octet[i] = (uint8_t) v[i];
	}
	/* Locally administered and unicast: never a real card's address. */
	if (!(fixed_ether_addr.ether_addr_octet[0] & 0x02) ||
	    (fixed_ether_addr.ether_addr_octet[0] & 0x01))
		return -EINVAL;
	fixed_ether_addr_set = 1;
	return 0;
}

#include <ev.h>

#include "frame_fixup.h"
#include "host_frame.h"
#include "host_if.h"
#include "log.h"
#include "netutils.h"
#include "radio_client.h"
#include "radio_link.h"
#include "service_bridge.h"
#include "tcp_merge.h"
#include "win_internal.h"

/* core.c hands io_state.wlan_handle to pcap_dispatch, so that is where the
 * radio connection lives. */
struct pcap {
	struct radio_client *radio;
};

static struct pcap wlan;
/* NULL when the adapter could not be created; data frames are then dropped. */
static struct host_if *host;

struct radio_client *winawdl_radio(void) {
	return wlan.radio;
}

/* However long frames keep coming, joined data reaches the host this soon. */
#define JOIN_MAX_HOLD_US 3000

static struct {
	int wait_us; /* 0: segments are not joined */
	uint64_t since_us;
	uint64_t last_frame_us;
	unsigned long long joined;
} joining;
static struct tcp_merge merge;

void winawdl_join_segments(int wait_us) {
	joining.wait_us = wait_us;
}

unsigned long long winawdl_segments_joined(void) {
	return joining.joined;
}

static unsigned long long unicast_rx;

unsigned long long winawdl_unicast_rx(void) {
	return unicast_rx;
}

static unsigned long long host_drops;

unsigned long long winawdl_host_drops(void) {
	return host_drops;
}

static int write_to_host(const uint8_t *packet, int length) {
	if (host_if_write(host, packet, length) < 0) {
		host_drops++;
		return -ENOBUFS;
	}
	return 0;
}

static uint64_t now_us(void) {
	static LARGE_INTEGER frequency;
	LARGE_INTEGER ticks;
	if (frequency.QuadPart == 0)
		QueryPerformanceFrequency(&frequency);
	QueryPerformanceCounter(&ticks);
	return (uint64_t) (ticks.QuadPart / frequency.QuadPart) * 1000000u +
	       (uint64_t) (ticks.QuadPart % frequency.QuadPart) * 1000000u /
		       (uint64_t) frequency.QuadPart;
}

static void deliver_joined(void) {
	static uint8_t packet[TCP_MERGE_MAX_PACKET];
	int length = tcp_merge_take(&merge, packet);
	if (length && host)
		write_to_host(packet, length);
}

/* Spins until the radio has another frame or the held data has waited long
 * enough, and returns which: no timer on Windows is this fine. */
static int frame_before_delivery(void) {
	uint64_t quiet = joining.last_frame_us + (uint64_t) joining.wait_us;
	uint64_t latest = joining.since_us + JOIN_MAX_HOLD_US;
	uint64_t due = quiet < latest ? quiet : latest;
	for (;;) {
		if (now_us() >= due)
			return 0;
		if (radio_client_has_frame(wlan.radio))
			return 1;
		YieldProcessor();
	}
}

static void on_radio_disconnect(void) {
	ev_win_stop(ev_default_loop());
}

/* A fresh locally administered unicast address per run, as Apple devices use
 * for AWDL. */
static int random_ether_addr(struct ether_addr *addr) {
	if (BCryptGenRandom(NULL, addr->ether_addr_octet, ETHER_ADDR_LEN,
			    BCRYPT_USE_SYSTEM_PREFERRED_RNG) != 0)
		return -EIO;
	addr->ether_addr_octet[0] = (uint8_t) ((addr->ether_addr_octet[0] | 0x02) & 0xFE);
	return 0;
}

/* The address the service asked for, or a random one. */
static int choose_ether_addr(struct ether_addr *addr) {
	if (fixed_ether_addr_set) {
		*addr = fixed_ether_addr;
		return 0;
	}
	return random_ether_addr(addr);
}

static int bh_rotation_enabled = 1;
static int has_cur_ip6;
static uint8_t cur_ip6[16];

void winawdl_set_bh_rotation(int enable) {
	bh_rotation_enabled = enable ? 1 : 0;
}

int winawdl_bh_rotation_enabled(void) {
	return bh_rotation_enabled;
}

int winawdl_rotate_host_and_radio(struct io_state *io, struct ether_addr *new_mac) {
	if (!io || !wlan.radio || !new_mac)
		return -EINVAL;
	struct ether_addr old_mac = io->if_ether_addr;
	struct ether_addr cand;
	int got = 0;
	for (int tries = 0; tries < 4; tries++) {
		if (random_ether_addr(&cand) < 0)
			return -EIO;
		if (memcmp(&cand, &old_mac, sizeof(cand)) != 0) {
			got = 1;
			break;
		}
	}
	if (!got)
		return -EIO;

	/* 1. Update radio MAC first (resets radio HW MAC/BA/retry state in place). */
	if (radio_client_send(wlan.radio, RADIO_LINK_SET_ADDRESS,
			      cand.ether_addr_octet, ETHER_ADDR_LEN) < 0)
		return -EIO;

	/* 2. Swap Wintun IPv6 link-local in place (gives radio pipe time to apply). */
	struct in6_addr new_in6;
	rfc4291_addr(&cand, &new_in6);
	if (host && host_if_set_address(host, new_in6.s6_addr) < 0) {
		/* Roll back radio MAC if Windows IP Helper rejected the new IPv6. */
		radio_client_send(wlan.radio, RADIO_LINK_SET_ADDRESS,
				  old_mac.ether_addr_octet, ETHER_ADDR_LEN);
		return -EIO;
	}

	/* 3. Drop half-merged segments for the retired IPv6 & update allowlist. */
	memset(&merge, 0, sizeof(merge));
	memcpy(cur_ip6, new_in6.s6_addr, sizeof(cur_ip6));
	has_cur_ip6 = 1;
	io->if_ether_addr = cand;
	*new_mac = cand;
	return 0;
}

static void open_host_interface(struct io_state *state) {
	struct in6_addr address;
	char error[128];
	rfc4291_addr(&state->if_ether_addr, &address);
	host = host_if_open(address.s6_addr, error, sizeof(error));
	if (!host) {
		log_warn("no host interface, AWDL data will be dropped: %s", error);
		return;
	}
	memcpy(cur_ip6, address.s6_addr, sizeof(cur_ip6));
	has_cur_ip6 = 1;
	state->host_fd = ev_win_fd_for_handle(host_if_read_event(host));
	state->host_ifindex = (int) host_if_index(host);
	strncpy(state->host_ifname, HOST_IF_NAME, sizeof(state->host_ifname) - 1);
}

int io_state_init(struct io_state *state, const char *wlan_name, const char *host_name,
		  const struct ether_addr *bssid_filter) {
	memset(state, 0, sizeof(*state));

	wlan.radio = radio_client_open(on_radio_disconnect);
	if (!wlan.radio)
		return -ENODEV;
	state->wlan_handle = &wlan;
	state->wlan_fd = ev_win_fd_for_handle(radio_client_rx_event(wlan.radio));
	state->wlan_ifindex = 1;
	strncpy(state->wlan_ifname, wlan_name, sizeof(state->wlan_ifname) - 1);

	if (radio_client_send(wlan.radio, RADIO_LINK_SET_BSSID_FILTER,
			      bssid_filter->ether_addr_octet, ETHER_ADDR_LEN) < 0)
		return -EIO;
	if (choose_ether_addr(&state->if_ether_addr) < 0 ||
	    radio_client_send(wlan.radio, RADIO_LINK_SET_ADDRESS,
			      state->if_ether_addr.ether_addr_octet, ETHER_ADDR_LEN) < 0)
		return -EIO;
	if (host_name[0])
		open_host_interface(state);
	return 0;
}

void io_state_free(struct io_state *state) {
	host_if_close(host);
	host = NULL;
	radio_client_close(wlan.radio);
	wlan.radio = NULL;
	state->wlan_handle = NULL;
}

int pcap_dispatch(pcap_t *handle, int count, pcap_handler callback, unsigned char *user) {
	(void) count;
	static uint8_t frame[RADIO_CLIENT_MAX_FRAME];
	static uint8_t announced[SERVICE_BRIDGE_MAX_PACKET];
	int handled = 0;
	while (handled < 32) {
		int length = radio_client_pop(handle->radio, frame);
		if (length == 0 && merge.length) {
			/* The queue is empty, but the rest of an aggregate may still be
			 * on its way from the radio. */
			if (frame_before_delivery())
				length = radio_client_pop(handle->radio, frame);
			else
				deliver_joined();
		}
		if (length == 0)
			break;
		joining.last_frame_us = now_us();
		length = frame_fixup_received(frame, length);
		int announced_len = service_bridge_packet(frame, length, announced);
		if (announced_len && host)
			write_to_host(announced, announced_len);
		struct pcap_pkthdr header = {.caplen = (uint32_t) length, .len = (uint32_t) length};
		callback(user, &header, frame);
		handled++;
	}
	return handled;
}

int wlan_send(const struct io_state *state, const uint8_t *buf, int len) {
	static uint8_t frame[RADIO_CLIENT_MAX_FRAME];
	if (!state || !state->wlan_handle || len < 0 || len > (int) sizeof(frame))
		return -EINVAL;
	memcpy(frame, buf, (size_t) len);
	len = frame_fixup_sent(frame, len, sizeof(frame));
	return radio_client_send(state->wlan_handle->radio, RADIO_LINK_TX, frame, (uint32_t) len);
}

int host_send(const struct io_state *state, const uint8_t *buf, int len) {
	(void) state;
	int packet_len = 0;
	const uint8_t *packet = host_frame_ip6(buf, len, &packet_len);
	if (!host || !packet)
		return 0;
	uint8_t learned_ip6[16], learned_mac[6];
	if (!(buf[0] & 1))
		unicast_rx++;
	if (host_frame_take_learned(learned_ip6, learned_mac))
		log_info("fe80::%02x%02x:%02x%02x:%02x%02x:%02x%02x sends from "
			 "%02x:%02x:%02x:%02x:%02x:%02x, not the MAC its address names; "
			 "replies go there",
			 learned_ip6[8], learned_ip6[9], learned_ip6[10], learned_ip6[11],
			 learned_ip6[12], learned_ip6[13], learned_ip6[14], learned_ip6[15],
			 learned_mac[0], learned_mac[1], learned_mac[2], learned_mac[3],
			 learned_mac[4], learned_mac[5]);
	if (joining.wait_us) {
		int continued = merge.length != 0;
		if (!tcp_merge_offer(&merge, packet, packet_len)) {
			/* What is held was received first and goes first. */
			deliver_joined();
			continued = 0;
			if (!tcp_merge_offer(&merge, packet, packet_len))
				return write_to_host(packet, packet_len);
		}
		if (continued)
			joining.joined++;
		else
			joining.since_us = now_us();
		if (merge.closed)
			deliver_joined();
		return 0;
	}
	return write_to_host(packet, packet_len);
}

int host_recv(const struct io_state *state, uint8_t *buf, int *len) {
	static uint8_t packet[HOST_IF_MAX_PACKET];
	if (!host)
		return -EWOULDBLOCK;
	/* Skip what AWDL cannot carry instead of reporting it: the read event
	 * fires again only once the adapter's queue has been seen empty. */
	for (;;) {
		int packet_len = host_if_read(host, packet);
		if (packet_len == 0)
			return -EWOULDBLOCK;
		/* Drop lingering packets from any retired or auto-assigned link-local IPv6. */
		if (has_cur_ip6 && packet_len >= 40 && packet[8] == 0xfe && packet[9] == 0x80 &&
		    memcmp(packet + 8, cur_ip6, 16) != 0)
			continue;
		int frame_len = host_frame_from_ip6(
			packet, packet_len, state->if_ether_addr.ether_addr_octet, buf, *len);
		if (frame_len > 0) {
			*len = frame_len;
			return 0;
		}
	}
}
