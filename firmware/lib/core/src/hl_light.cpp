#include "hl_light.h"

namespace hl {

namespace {

float clamp01(float x) { return x < 0 ? 0 : (x > 1 ? 1 : x); }

Channels lerp(const Channels &a, const Channels &b, float t) {
    Channels c;
    c.r = a.r + (b.r - a.r) * t;
    c.g = a.g + (b.g - a.g) * t;
    c.b = a.b + (b.b - a.b) * t;
    c.w = a.w + (b.w - a.w) * t;
    return c;
}

}  // namespace

bool operator==(const Light &a, const Light &b) {
    return a.power == b.power && a.mode == b.mode && a.brightness == b.brightness && a.kelvin == b.kelvin &&
           a.hue == b.hue && a.saturation == b.saturation;
}

Channels whiteMix(uint16_t kelvin, const Calibration &calibration) {
    const WhitePoint *points = calibration.whites;
    const size_t count = calibration.whiteCount;
    if (count == 0) return Channels{};
    if (kelvin <= points[0].kelvin) return points[0].mix;
    if (kelvin >= points[count - 1].kelvin) return points[count - 1].mix;

    for (size_t i = 1; i < count; i++) {
        if (kelvin > points[i].kelvin) continue;
        // Interpolate in mireds (1e6 / K): equal steps there look like equal steps in color.
        const float lower = 1e6f / points[i - 1].kelvin;
        const float upper = 1e6f / points[i].kelvin;
        const float t = (lower - 1e6f / kelvin) / (lower - upper);
        return lerp(points[i - 1].mix, points[i].mix, clamp01(t));
    }
    return points[count - 1].mix;
}

Channels colorMix(uint16_t hue, uint8_t saturation) {
    const float h = static_cast<float>(hue % 360) / 60.0f;  // sector 0-6
    const float s = clamp01(saturation / 100.0f);
    const int sector = static_cast<int>(h);
    const float f = h - sector;
    // HSV with V = 1.
    const float p = 1 - s;
    const float q = 1 - s * f;
    const float t = 1 - s * (1 - f);
    Channels c;
    switch (sector) {
        case 0: c.r = 1; c.g = t; c.b = p; break;
        case 1: c.r = q; c.g = 1; c.b = p; break;
        case 2: c.r = p; c.g = 1; c.b = t; break;
        case 3: c.r = p; c.g = q; c.b = 1; break;
        case 4: c.r = t; c.g = p; c.b = 1; break;
        default: c.r = 1; c.g = p; c.b = q; break;
    }
    return c;
}

Drive driveFor(const Light &light, const Calibration &calibration) {
    Drive drive;
    drive.mix = light.mode == Mode::Color ? colorMix(light.hue, light.saturation)
                                           : whiteMix(light.kelvin, calibration);
    const uint8_t percent = light.brightness < 1 ? 1 : (light.brightness > 100 ? 100 : light.brightness);
    drive.brightness = light.power ? percent / 100.0f : 0.0f;
    return drive;
}

float levelFor(float brightness, const Calibration &calibration) {
    if (brightness <= 0) return 0;
    // CIE 1976 lightness L* (0-100) to relative luminance Y (0-1).
    const float lightness = clamp01(brightness) * 100.0f;
    float y;
    if (lightness > 8.0f) {
        const float f = (lightness + 16.0f) / 116.0f;
        y = f * f * f;
    } else {
        y = lightness / 903.3f;
    }
    const float floor = clamp01(calibration.minimumLevel);
    return floor + (1 - floor) * y;
}

Channels output(const Drive &drive, const Calibration &calibration) {
    const float level = levelFor(drive.brightness, calibration);
    Channels duty;
    duty.r = clamp01(drive.mix.r) * level * calibration.caps.r;
    duty.g = clamp01(drive.mix.g) * level * calibration.caps.g;
    duty.b = clamp01(drive.mix.b) * level * calibration.caps.b;
    duty.w = clamp01(drive.mix.w) * level * calibration.caps.w;
    return duty;
}

}  // namespace hl
