#pragma once
// Commands from the hub and the state it reads back.
//
// A command is a form-encoded body, e.g. "power=1&brightness=60&kelvin=3000&fade=400". Fields left
// out stay as they are; hue or saturation switch the lamp to color, kelvin to white (the same rule
// as the hub's BulbCommand). Unknown fields and out-of-range values are refused with a message that
// names the field. No Arduino here.

#include <cstddef>
#include <cstdint>

#include "hl_light.h"

namespace hl {

constexpr size_t kMaxCommandLength = 256;
constexpr uint16_t kMaxFadeMs = 10000;

/// A change to the light; only the fields marked present are changed.
struct Change {
    bool hasPower = false;
    bool power = false;
    bool hasBrightness = false;
    uint8_t brightness = 0;
    bool hasKelvin = false;
    uint16_t kelvin = 0;
    bool hasHue = false;
    uint16_t hue = 0;
    bool hasSaturation = false;
    uint8_t saturation = 0;
    bool hasFade = false;
    uint16_t fadeMs = 0;
};

/// Parses a command body. Returns nullptr when it's valid, otherwise what's wrong ("brightness is
/// 1 to 100"); `out` is only complete on success.
const char *parseChange(const char *body, Change &out);

/// The light after a change.
Light applied(const Light &light, const Change &change);

/// One field of a form-encoded body, percent-decoded ("+" is a space). False if it's missing,
/// badly encoded, or longer than size - 1.
bool formField(const char *body, const char *name, char *out, size_t size);

/// The light as the hub reads it:
/// {"power":true,"mode":"white","brightness":60,"kelvin":3000,"hue":0,"saturation":100}
/// Returns the length written (without the terminator), or 0 if `size` is too small.
size_t stateJson(const Light &light, char *out, size_t size);

}  // namespace hl
