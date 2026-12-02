#include "leds.h"

#include <Arduino.h>

#include "pins.h"

namespace leds {

namespace {

constexpr int kMax = (1 << PWM_RESOLUTION_BITS) - 1;
int last[4] = {-1, -1, -1, -1};

void writeChannel(int index, pin_size_t pin, float duty) {
    if (duty < 0) duty = 0;
    if (duty > 1) duty = 1;
    const int value = static_cast<int>(duty * kMax + 0.5f);
    if (value == last[index]) return;  // the SDK call is slow; skip repeats while a fade is still
    last[index] = value;
    analogWrite(pin, value);
}

}  // namespace

void begin() {
    analogWriteFrequency(PWM_FREQUENCY_HZ);
    analogWriteResolution(PWM_RESOLUTION_BITS);
}

void write(const hl::Channels &duty) {
    writeChannel(0, LED_RED, duty.r);
    writeChannel(1, LED_GREEN, duty.g);
    writeChannel(2, LED_BLUE, duty.b);
    writeChannel(3, LED_WARM, duty.w);
}

}  // namespace leds
