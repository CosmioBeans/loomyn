#pragma once
// Hardware map for the Sylvania Smart+ A19CCECWF.

#include <Arduino.h>

// LED channels: plain PWM into the BP2306 constant-current driver.
constexpr pin_size_t LED_RED   = PIN_P7;
constexpr pin_size_t LED_GREEN = PIN_P8;
constexpr pin_size_t LED_BLUE  = PIN_P9;
constexpr pin_size_t LED_WARM  = PIN_P24;   // warm white; there are no cool-white LEDs

constexpr int PWM_FREQUENCY_HZ = 2000;      // what the stock Tuya firmware uses
// The PWM counts 26 MHz / 2 kHz = 13000 steps per period; 13 bits (0-8191) uses most of them, so
// fades stay smooth near the dim end.
constexpr int PWM_RESOLUTION_BITS = 13;

// The stock color caps (green 70 %, blue 75 %) live in calibration.h with the white mixes.
