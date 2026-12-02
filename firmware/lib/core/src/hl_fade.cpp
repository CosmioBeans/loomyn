#include "hl_fade.h"

namespace hl {

void Fader::jump(const Drive &to) {
    from_ = to;
    to_ = to;
    duration_ = 0;
}

void Fader::start(const Drive &to, uint32_t durationMs, uint32_t now) {
    from_ = at(now);
    to_ = to;
    start_ = now;
    duration_ = durationMs;
    // Coming on from off: take the new color at once and only fade the brightness up, so the lamp
    // doesn't pass through the old color on its way.
    if (from_.brightness <= 0) from_.mix = to.mix;
}

Drive Fader::at(uint32_t now) const {
    const uint32_t elapsed = now - start_;
    if (duration_ == 0 || elapsed >= duration_) return to_;
    // Ease in and out (smoothstep): no sudden start or stop.
    const float x = static_cast<float>(elapsed) / static_cast<float>(duration_);
    const float t = x * x * (3 - 2 * x);
    Drive d;
    d.mix.r = from_.mix.r + (to_.mix.r - from_.mix.r) * t;
    d.mix.g = from_.mix.g + (to_.mix.g - from_.mix.g) * t;
    d.mix.b = from_.mix.b + (to_.mix.b - from_.mix.b) * t;
    d.mix.w = from_.mix.w + (to_.mix.w - from_.mix.w) * t;
    d.brightness = from_.brightness + (to_.brightness - from_.brightness) * t;
    return d;
}

bool Fader::moving(uint32_t now) const { return duration_ != 0 && now - start_ < duration_; }

void Fader::settle(uint32_t now) {
    if (duration_ == 0 || moving(now)) return;
    from_ = to_;
    duration_ = 0;
}

}  // namespace hl
