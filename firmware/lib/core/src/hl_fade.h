#pragma once
// Smooth changes: the lamp moves from where it is to where it's told over a short time. A new
// target mid-fade starts from the current position, so a dragged slider never jumps. Color and
// brightness move together but separately (see Drive), brightness on the eye's scale. Times are
// milliseconds from millis(); differences are unsigned, so the 49-day wrap does no harm.

#include <cstdint>

#include "hl_light.h"

namespace hl {

class Fader {
  public:
    /// Go straight there.
    void jump(const Drive &to);

    /// Head for `to` over `durationMs`, starting from wherever the light is at `now`.
    void start(const Drive &to, uint32_t durationMs, uint32_t now);

    /// Where the light is at `now`.
    Drive at(uint32_t now) const;

    /// True until the fade has finished.
    bool moving(uint32_t now) const;

    const Drive &target() const { return to_; }

  private:
    Drive from_;
    Drive to_;
    uint32_t start_ = 0;
    uint32_t duration_ = 0;
};

}  // namespace hl
