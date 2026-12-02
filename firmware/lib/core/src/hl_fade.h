#pragma once
// Smooth changes: the lamp moves from where it is to where it's told over a short time. A new
// target mid-fade starts from the current position, so a dragged slider never jumps. Color and
// brightness move together but separately (see Drive), brightness on the eye's scale. Times are
// milliseconds from millis(); differences are unsigned, so a fade across the 49-day wrap runs
// normally, and settle() marks a finished fade done so the wrap can't replay it.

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

    /// Marks the fade done once it has finished. Call it every loop: 2^32 ms after a fade started,
    /// millis() reads the same again, and an unmarked fade would run a second time.
    void settle(uint32_t now);

    const Drive &target() const { return to_; }

  private:
    Drive from_;
    Drive to_;
    uint32_t start_ = 0;
    uint32_t duration_ = 0;
};

}  // namespace hl
