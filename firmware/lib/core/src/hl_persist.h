#pragma once
// When to write to flash. No Arduino here.
//
// The light is saved so the lamp comes back the same after the wall switch, but flash wears out
// with writes, so it is saved only once it has stopped changing for 3 s (dragging a slider is one
// save, not fifty), and at most every 15 s. Short enough that a change made just before the wall
// switch goes off is kept; FlashDB's wear levelling makes that decades of writes on 32 KB.
//
// A quick off-on at the wall switch, five times in a row, resets the lamp to setup mode: each power-up
// counts one, and staying on for a few seconds clears the count.

#include <cstdint>

namespace hl {

class SaveSchedule {
  public:
    explicit SaveSchedule(uint32_t settleMs = 3000, uint32_t minimumGapMs = 15000)
        : settle_(settleMs), gap_(minimumGapMs) {}

    /// The light changed at `now`.
    void changed(uint32_t now);
    /// True when there's an unsaved change that has settled and the last save was long enough ago.
    bool due(uint32_t now) const;
    void saved(uint32_t now);
    bool pending() const { return dirty_; }

  private:
    uint32_t settle_;
    uint32_t gap_;
    bool dirty_ = false;
    bool everSaved_ = false;
    uint32_t changedAt_ = 0;
    uint32_t savedAt_ = 0;
};

class PowerCycles {
  public:
    static constexpr uint8_t kResetAfter = 5;
    static constexpr uint32_t kQuickMs = 4000;

    /// At boot, from the stored count: the count to store now.
    static uint8_t onBoot(uint8_t stored) { return stored >= kResetAfter ? 1 : static_cast<uint8_t>(stored + 1); }
    /// True when this boot completes the sequence.
    static bool resetNow(uint8_t count) { return count >= kResetAfter; }
    /// True once the lamp has stayed on long enough that this boot wasn't a quick flick.
    static bool settled(uint32_t uptimeMs) { return uptimeMs >= kQuickMs; }
};

}  // namespace hl
