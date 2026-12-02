#include "hl_persist.h"

namespace hl {

Light lightAtBoot(const Light &saved, bool fromWall) {
    Light light = saved;
    if (fromWall) light.power = true;
    return light;
}

void SaveSchedule::changed(uint32_t now) {
    dirty_ = true;
    changedAt_ = now;
}

bool SaveSchedule::due(uint32_t now) const {
    if (!dirty_) return false;
    if (now - changedAt_ < settle_) return false;
    return !everSaved_ || now - savedAt_ >= gap_;
}

void SaveSchedule::saved(uint32_t now) {
    dirty_ = false;
    everSaved_ = true;
    savedAt_ = now;
}

PowerCycles::PowerCycles(uint8_t stored, bool fromWall)
    : stored_(stored), count_(fromWall && stored < kResetAfter ? stored : 0), waiting_(fromWall) {}

bool PowerCycles::update(uint32_t uptimeMs) {
    if (uptimeMs >= kQuickMs) {
        // On long enough: not a quick flick, so the sequence starts again.
        waiting_ = false;
        count_ = 0;
        return false;
    }
    if (!waiting_ || uptimeMs < kCountAfterMs) return false;
    waiting_ = false;
    count_++;
    if (count_ < kResetAfter) return false;
    count_ = 0;
    return true;
}

}  // namespace hl
