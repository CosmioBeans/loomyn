#pragma once
// Uptime that doesn't wrap. No Arduino here.

#include <cstdint>

namespace hl {

/// millis() extended to 64 bits by counting its wraps (every 49.7 days). Call update() at least
/// once per wrap; every loop is plenty.
class Uptime {
  public:
    uint64_t update(uint32_t nowMs) {
        if (nowMs < last_) high_ += uint64_t{1} << 32;
        last_ = nowMs;
        return high_ | nowMs;
    }

  private:
    uint32_t last_ = 0;
    uint64_t high_ = 0;
};

}  // namespace hl
