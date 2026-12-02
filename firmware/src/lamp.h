#pragma once
// The light itself: what it shows, fading there, and saving it once it settles.

#include <Arduino.h>

#include "hl_command.h"
#include "hl_light.h"

namespace lamp {

/// Fades up to `light` from dark. `saved` is what flash holds; if `light` differs (the wall switch
/// turned it on), that is saved too, so a later restart brings back what the lamp shows.
void begin(const hl::Light &light, const hl::Light &saved, uint32_t now);
void loop(uint32_t now);

const hl::Light &light();

/// Applies a command; fades over its `fade` (or a default: 400 ms for on/off, 250 ms otherwise).
void change(const hl::Change &change, uint32_t now);

/// For calibration: drive the four channels directly (0-1 each, the stock caps still applied)
/// until the next change. Not saved.
void showChannels(const hl::Channels &mix);

/// Three quick blinks, then back: says "reset to setup mode". Blocks for about 1.5 s.
void acknowledge();

/// Saves now if a change is waiting (before a restart).
void saveNow(uint32_t now);

}  // namespace lamp
