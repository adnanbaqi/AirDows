/* SPDX-License-Identifier: GPL-3.0-or-later */
/* Modified by the AirDows project on 2026-12-25 for the Windows release. */
/* Shared between the Windows replacements for OWL's io.c and netutils.c. */
#pragma once

struct radio_client;

/* upstream (#142): use this address for AWDL instead of a random one;
 * "xx:xx:xx:xx:xx:xx", locally administered and unicast. 0 on success. */
int winawdl_set_fixed_mac(const char *text);

/* The radio connection opened by io_state_init; NULL before and after. */
struct radio_client *winawdl_radio(void);

/* Joins the TCP segments of a burst into one packet for the host, waiting
 * `wait_us` after each frame for the next: see tcp_merge.h. 0 turns it off. */
void winawdl_join_segments(int wait_us);
/* How many segments have gone to the host inside another one's packet. */
unsigned long long winawdl_segments_joined(void);
/* airdows: data frames addressed to us alone that went to the host. */
unsigned long long winawdl_unicast_rx(void);
struct io_state;
struct ether_addr;
/* Hot-rotates radio MAC + Wintun IPv6 in place (zero adapter/radio restart). */
int winawdl_rotate_host_and_radio(struct io_state *io, struct ether_addr *new_mac);
/* Enables (default 1) or disables (-R) automatic black-hole MAC rotation. */
void winawdl_set_bh_rotation(int enable);
int winawdl_bh_rotation_enabled(void);
/* Packets dropped because the Wintun host ring was full. */
unsigned long long winawdl_host_drops(void);
