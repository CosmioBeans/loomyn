#pragma once
// What a lamp shows, and how that becomes four LED channel levels.
//
// The bulb has red, green, blue and one warm-white LED (about 2700 K) and no cool-white LED, so
// cooler whites are the warm LED plus some blue, green and red, and warmer ones (down to 1800 K)
// the warm LED plus red and a little green. The mix for each color temperature
// comes from a calibration table; between table rows it is interpolated in mireds (even steps to the
// eye). Brightness follows the CIE L* curve, so 50 % looks like half. No Arduino here.

#include <cstddef>
#include <cstdint>

namespace hl {

enum class Mode : uint8_t { White, Color };

constexpr uint16_t kKelvinMin = 1800;
constexpr uint16_t kKelvinMax = 6500;

/// What the lamp should show, in the hub's terms (percent, kelvin, degrees).
struct Light {
    bool power = true;
    Mode mode = Mode::White;
    uint8_t brightness = 100;  // 1-100 %
    uint16_t kelvin = 2700;    // 1800-6500 K
    uint16_t hue = 0;          // 0-359 degrees
    uint8_t saturation = 100;  // 0-100 %
};

bool operator==(const Light &a, const Light &b);
inline bool operator!=(const Light &a, const Light &b) { return !(a == b); }

/// Four LED channel levels, 0-1.
struct Channels {
    float r = 0, g = 0, b = 0, w = 0;
};

/// The channel mix for one color temperature at full brightness (each channel 0-1).
struct WhitePoint {
    uint16_t kelvin;
    Channels mix;
};

/// What depends on the lamp model.
struct Calibration {
    /// Ascending kelvin, covering kKelvinMin to kKelvinMax.
    const WhitePoint *whites;
    size_t whiteCount;
    /// Highest duty per channel: the stock firmware's color balance (green 70 %, blue 75 %).
    Channels caps;
    /// Drive level at 1 % brightness, so the dimmest setting still glows steadily.
    float minimumLevel;
};

/// The light as the fader moves it: the color as a channel mix, and brightness 0-1 (perceptual,
/// 0 = off). Fading the two apart keeps the color steady while it dims.
struct Drive {
    Channels mix;
    float brightness = 0;
};

/// The channel mix for a color temperature (clamped to the table's range).
Channels whiteMix(uint16_t kelvin, const Calibration &calibration);

/// Red, green and blue for a hue and saturation, the strongest channel at 1.
Channels colorMix(uint16_t hue, uint8_t saturation);

/// Where the fader should head for a light. Off keeps the color and goes to brightness 0.
Drive driveFor(const Light &light, const Calibration &calibration);

/// Perceptual brightness 0-1 to a linear drive level 0-1 (CIE L*), never below minimumLevel when on.
float levelFor(float brightness, const Calibration &calibration);

/// The duty for each channel: mix x level x cap.
Channels output(const Drive &drive, const Calibration &calibration);

}  // namespace hl
