#pragma once
// When to write to flash, and what a boot brings back. No Arduino here.
//
// The light is saved so the lamp comes back the same after a restart, but flash wears out
// with writes, so it is saved only once it has stopped changing for 3 s (dragging a slider is one
// save, not fifty), and at most every 15 s. Short enough that a change made shortly before the wall
// switch goes off is kept; FlashDB's wear leveling makes that decades of writes on 32 KB.
//
// A quick off-on at the wall switch, five times in a row, resets the lamp to setup mode: a power-up
// counts once the lamp has been on for 0.5 s, and staying on for 4 s clears the count.

#include <cstdint>

#include "hl_light.h"

namespace hl {

/// The light to show at boot, from the saved one. A power-up from the wall switch turns it on (a
/// switch should give light); any other restart (an update, a restart request, the watchdog, a
/// crash) brings it back as it was, on or off.
Light lightAtBoot(const Light &saved, bool fromWall);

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

/// The five-flick reset. A power-up counts once the lamp has been on for kCountAfterMs, so contact
/// bounce and brief brownouts don't; one that lasts kQuickMs clears the count, and so does any
/// restart that isn't from the wall. The count is kept in flash between power-ups.
class PowerCycles {
  public:
    static constexpr uint8_t kResetAfter = 5;
    static constexpr uint32_t kCountAfterMs = 500;
    static constexpr uint32_t kQuickMs = 4000;

    /// At boot: the stored count, and whether the power came from the wall switch.
    PowerCycles(uint8_t stored, bool fromWall);

    /// Call with the uptime at boot and every loop. True once, when this power-up completes the
    /// sequence: reset to setup mode (the count is back at 0).
    bool update(uint32_t uptimeMs);

    uint8_t count() const { return count_; }
    /// True when count() differs from what's stored; saved() once it's written.
    bool unsaved() const { return count_ != stored_; }
    void saved() { stored_ = count_; }

  private:
    uint8_t stored_;
    uint8_t count_;
    bool waiting_;  // this power-up hasn't counted yet
};

}  // namespace hl
