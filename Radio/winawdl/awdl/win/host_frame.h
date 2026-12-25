/* SPDX-License-Identifier: GPL-3.0-or-later */
/* Modified by the AirDows project on 2026-12-25 for the Windows release. */
/* OWL's core exchanges Ethernet frames with the host, while the Windows
 * adapter carries bare IPv6 packets. These convert between the two. */
#pragma once
#include <stdint.h>

#define HOST_FRAME_HEADER_LEN 14

/* Wraps an IPv6 packet in an Ethernet header, taking the destination MAC from
 * its address. Returns the length, or -1 if that fails or it is too big. */
int host_frame_from_ip6(const uint8_t *packet, int packet_len, const uint8_t self[6],
			uint8_t *frame, int frame_cap);

/* Returns the IPv6 packet inside an Ethernet frame, as long as its own header
 * says and without what follows it. NULL when the frame carries another
 * protocol or less than that. */
const uint8_t *host_frame_ip6(const uint8_t *frame, int frame_len, int *packet_len);

/* upstream (#30): host_frame_ip6 remembers the MAC each link-local source
 * sends from when its address names another, and host_frame_from_ip6 sends
 * there.  Returns 1 once for each new or changed pairing, with what it was. */
int host_frame_take_learned(uint8_t ip6[16], uint8_t mac[6]);
