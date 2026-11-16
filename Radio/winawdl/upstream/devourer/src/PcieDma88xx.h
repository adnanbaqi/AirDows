#pragma once

/* PcieDma88xx — the HalMAC-generation (11ac, rtw88) PCIe DMA plane: 88xx
 * buffer-descriptor rings, ported from rtw88 pci.{c,h} (v6.12). 8-byte BD
 * entries, 16-byte TX BD slots (entry0 = 48-byte tx desc, entry1 = payload),
 * ring base/num/idx registers at 0x300..0x3B8 + the H2C ring at 0x1320. RX
 * completion is the hardware write index in RTK_PCI_RXBD_IDX_MPDUQ (0x3B4),
 * polled or MSI-woken. First (and so far only) chip: the RTL8821CE. */

#include <atomic>
#include <chrono>
#include <cstdint>
#include <functional>

#include "PcieDmaPlane.h"
#include "logger.h"

namespace devourer {

class PcieTransport;

class PcieDma88xx final : public IPcieDmaPlane {
public:
  /* TX queues, indexing _tx. Order is fixed (ring register map). */
  enum Queue : int {
    Q_BCN = 0, /* beacon / reserved-page (the DLFW path) */
    Q_MGMT,
    Q_VO,
    Q_VI,
    Q_BE,
    Q_BK,
    Q_HI0,
    Q_H2C,
    Q_MAX
  };

  PcieDma88xx(PcieTransport &t, Logger_t logger, uint32_t rx_ring_len,
              uint32_t rx_buf_size, int rx_poll_us);

  const char *name() const override { return "88xx-bd"; }
  size_t slab_bytes() const override;
  bool attach(const DmaSlab &slab) override;
  void setup_rings() override;
  std::vector<DmaQuiesceOp> quiesce_ops() const override;
  int tx_submit(uint8_t hint, uint8_t *buf, size_t len,
                int timeout_ms) override;
  void rx_loop(const std::function<void(const uint8_t *, int)> &on_data,
               const std::function<bool()> &should_stop) override;
  bool uses_msi() const override { return true; }
  void irq_mask() override;
  /* 0xFE00..0xFEFF is USB-only register space — undefined over MMIO. The
   * jaguar users (0xFE5B/0xFE10/0xFE11) are is_usb()-gated; catch stragglers
   * instead of poking a hole in the BAR. */
  bool reg_allowed(uint32_t reg) const override { return reg < 0xFE00; }

  /* TX submit on `queue`: copy into one of the queue's bounce slots, fill the
   * BD slot, kick the doorbell unless the kick is deferred.
   *
   * Pipelined (small frames): the queue's 32 KiB bounce area is cut into
   * TX_SLOTS slots, so up to that many frames ride the ring at once. The
   * hardware read pointer is only read when the slots are all busy, which
   * turns "one doorbell + one read-pointer poll per frame" into "one of each
   * per TX_SLOTS frames" — the difference between ~2 MB/s and this link's
   * actual rate. The BCN queue keeps the old contract (one slot, its
   * completion is the caller-polled bcn-valid latch, same as USB DLFW).
   *
   * Large frames (> TX_SLOT_SZ, e.g. an injected 16 KiB payload) drain the
   * ring and reuse the whole bounce area synchronously as before.
   *
   * Returns bytes submitted or <0. */
  int tx_submit_sync(int queue, const uint8_t *buf, size_t len, int timeout_ms);

  /* PcieTransport::set_tx_kick_deferred / tx_kick: with the kick deferred the
   * caller (the radio's serve loop) collects frames in the ring and rings the
   * doorbell once for the batch. PcieDmaAx has had this since it was written;
   * this plane ignoring it was the reason every 88xx frame paid a full
   * submit-and-wait round trip. */
  void set_tx_kick_deferred(bool deferred) override;
  bool tx_kick() override;

private:
  struct TxRing {
    volatile uint8_t *bd = nullptr; /* BD slots (16 B each) in the DMA slab */
    uint64_t bd_iova = 0;
    uint8_t *bounce = nullptr; /* TX_SLOTS in-flight frames per queue */
    uint64_t bounce_iova = 0;
    uint32_t bounce_len = 0;
    uint32_t len = 0; /* slots */
    uint32_t wp = 0;
    /* Ring index the caller last rang the doorbell for (deferred kicks), and
     * the hardware read pointer as last read. hw_rp only moves forward; it is
     * refreshed only when the pipeline is full. */
    uint32_t told = 0;
    uint32_t hw_rp = 0;
    uint16_t reg_desa = 0, reg_num = 0, reg_idx = 0;
  };
  struct RxRing {
    volatile uint8_t *bd = nullptr; /* 8-byte BDs */
    uint64_t bd_iova = 0;
    uint8_t *bufs = nullptr; /* rx_ring_len × rx_buf_size */
    uint64_t bufs_iova = 0;
    uint32_t len = 0;
    uint32_t rp = 0;
  };

  void arm_rx_bd(uint32_t idx);
  /* Rings the doorbell for one queue if the caller's frames are still untold. */
  bool kick_queue(TxRing &r);
  /* Waits until at least one of the TX_SLOTS bounce slots is free, reading the
   * hardware read pointer (one proxy round trip, so not per frame). */
  bool wait_slot(TxRing &r, int queue, int timeout_ms);
  /* Waits until the ring is drained: every submitted frame consumed. */
  bool wait_drained(TxRing &r, int queue, int timeout_ms);

  PcieTransport &_t;
  Logger_t _logger;
  uint32_t _rx_ring_len;
  uint32_t _rx_buf_size;
  int _rx_poll_us;
  bool _kick_deferred = false;
  TxRing _tx[Q_MAX];
  RxRing _rx;
};

} /* namespace devourer */
