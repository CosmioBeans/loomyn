#include "hl_persist.h"

namespace hl {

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

}  // namespace hl
