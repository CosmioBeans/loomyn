#include "hl_command.h"

#include <cstdio>
#include <cstring>

namespace hl {

namespace {

/// Reads a plain decimal number (digits only, at most 5) from [begin, end).
bool readNumber(const char *begin, const char *end, uint32_t &out) {
    const size_t length = static_cast<size_t>(end - begin);
    if (length == 0 || length > 5) return false;
    uint32_t value = 0;
    for (const char *p = begin; p < end; p++) {
        if (*p < '0' || *p > '9') return false;
        value = value * 10 + static_cast<uint32_t>(*p - '0');
    }
    out = value;
    return true;
}

bool is(const char *begin, const char *end, const char *word) {
    const size_t length = static_cast<size_t>(end - begin);
    return std::strlen(word) == length && std::strncmp(begin, word, length) == 0;
}

}  // namespace

const char *parseChange(const char *body, Change &out) {
    out = Change{};
    if (body == nullptr || *body == '\0') return "nothing to change";
    if (std::strlen(body) > kMaxCommandLength) return "command is too long";

    bool any = false;
    const char *p = body;
    while (*p != '\0') {
        const char *pairEnd = std::strchr(p, '&');
        if (pairEnd == nullptr) pairEnd = p + std::strlen(p);
        const char *equals = static_cast<const char *>(std::memchr(p, '=', static_cast<size_t>(pairEnd - p)));
        if (equals == nullptr) return "every field needs a value (name=value)";
        const char *key = p;
        const char *keyEnd = equals;
        const char *value = equals + 1;
        const char *valueEnd = pairEnd;
        uint32_t number = 0;

        if (is(key, keyEnd, "power")) {
            if (out.hasPower) return "power is given twice";
            if (is(value, valueEnd, "1") || is(value, valueEnd, "true")) {
                out.power = true;
            } else if (is(value, valueEnd, "0") || is(value, valueEnd, "false")) {
                out.power = false;
            } else {
                return "power is 1 or 0";
            }
            out.hasPower = true;
        } else if (is(key, keyEnd, "brightness")) {
            if (out.hasBrightness) return "brightness is given twice";
            if (!readNumber(value, valueEnd, number) || number < 1 || number > 100) return "brightness is 1 to 100";
            out.brightness = static_cast<uint8_t>(number);
            out.hasBrightness = true;
        } else if (is(key, keyEnd, "kelvin")) {
            if (out.hasKelvin) return "kelvin is given twice";
            if (!readNumber(value, valueEnd, number) || number < kKelvinMin || number > kKelvinMax)
                return "kelvin is 1800 to 6500";
            out.kelvin = static_cast<uint16_t>(number);
            out.hasKelvin = true;
        } else if (is(key, keyEnd, "hue")) {
            if (out.hasHue) return "hue is given twice";
            if (!readNumber(value, valueEnd, number) || number > 359) return "hue is 0 to 359";
            out.hue = static_cast<uint16_t>(number);
            out.hasHue = true;
        } else if (is(key, keyEnd, "saturation")) {
            if (out.hasSaturation) return "saturation is given twice";
            if (!readNumber(value, valueEnd, number) || number > 100) return "saturation is 0 to 100";
            out.saturation = static_cast<uint8_t>(number);
            out.hasSaturation = true;
        } else if (is(key, keyEnd, "fade")) {
            if (out.hasFade) return "fade is given twice";
            if (!readNumber(value, valueEnd, number) || number > kMaxFadeMs) return "fade is 0 to 10000 ms";
            out.fadeMs = static_cast<uint16_t>(number);
            out.hasFade = true;
        } else {
            return "unknown field (power, brightness, kelvin, hue, saturation, fade)";
        }

        if (!(is(key, keyEnd, "fade"))) any = true;
        p = *pairEnd == '&' ? pairEnd + 1 : pairEnd;
        if (*pairEnd == '&' && *p == '\0') return "every field needs a value (name=value)";
    }
    if (!any) return "nothing to change";
    if (out.hasKelvin && (out.hasHue || out.hasSaturation)) return "kelvin is for white, hue and saturation for color";
    return nullptr;
}

Light applied(const Light &light, const Change &change) {
    Light next = light;
    if (change.hasPower) next.power = change.power;
    if (change.hasBrightness) next.brightness = change.brightness;
    if (change.hasHue || change.hasSaturation) {
        next.mode = Mode::Color;
        if (change.hasHue) next.hue = change.hue;
        if (change.hasSaturation) next.saturation = change.saturation;
    } else if (change.hasKelvin) {
        next.mode = Mode::White;
        next.kelvin = change.kelvin;
    }
    return next;
}

bool formField(const char *body, const char *name, char *out, size_t size) {
    if (body == nullptr || name == nullptr || out == nullptr || size == 0) return false;
    const size_t nameLength = std::strlen(name);
    const char *p = body;
    while (*p != '\0') {
        const char *pairEnd = std::strchr(p, '&');
        if (pairEnd == nullptr) pairEnd = p + std::strlen(p);
        if (static_cast<size_t>(pairEnd - p) > nameLength && std::strncmp(p, name, nameLength) == 0 &&
            p[nameLength] == '=') {
            size_t written = 0;
            for (const char *v = p + nameLength + 1; v < pairEnd; v++) {
                char c = *v;
                if (c == '+') {
                    c = ' ';
                } else if (c == '%') {
                    if (pairEnd - v < 3) return false;
                    int value = 0;
                    for (int i = 1; i <= 2; i++) {
                        const char d = v[i];
                        value <<= 4;
                        if (d >= '0' && d <= '9') value |= d - '0';
                        else if (d >= 'a' && d <= 'f') value |= d - 'a' + 10;
                        else if (d >= 'A' && d <= 'F') value |= d - 'A' + 10;
                        else return false;
                    }
                    if (value == 0) return false;  // no NULs inside a value
                    c = static_cast<char>(value);
                    v += 2;
                }
                if (written + 1 >= size) return false;
                out[written++] = c;
            }
            out[written] = '\0';
            return true;
        }
        p = *pairEnd == '&' ? pairEnd + 1 : pairEnd;
    }
    return false;
}

size_t stateJson(const Light &light, char *out, size_t size) {
    const int written = std::snprintf(
        out, size, "{\"power\":%s,\"mode\":\"%s\",\"brightness\":%u,\"kelvin\":%u,\"hue\":%u,\"saturation\":%u}",
        light.power ? "true" : "false", light.mode == Mode::Color ? "color" : "white",
        static_cast<unsigned>(light.brightness), static_cast<unsigned>(light.kelvin), static_cast<unsigned>(light.hue),
        static_cast<unsigned>(light.saturation));
    if (written < 0 || static_cast<size_t>(written) >= size) return 0;
    return static_cast<size_t>(written);
}

}  // namespace hl
