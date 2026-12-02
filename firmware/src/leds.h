#pragma once
// The four LED channels: duty 0-1 each (already mixed, dimmed and capped by hl::output).

#include "hl_light.h"

namespace leds {

void begin();
void write(const hl::Channels &duty);

}  // namespace leds
