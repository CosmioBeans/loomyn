#pragma once
// Color calibration for the A19CCECWF.
//
// Chosen by eye on real bulbs, not measured with a meter. Whites cooler than the warm LED are mixed
// from it with blue, green and a little red (the stock firmware's own mix is unknown). Warmer ones
// are red with a little green, with the warm LED turned down, since it far outshines
// the red: red at half over a full warm LED looks no different from 2700 K. The 1800 K row reads as
// candlelight; 2100 and 2400 K step the red-to-warm ratio evenly toward it. To tune a row, try mixes
// on a lamp with `lamp.py channels` first. Each channel 0-1; interpolated in mireds.

#include "hl_light.h"

constexpr hl::WhitePoint WHITE_POINTS[] = {
    // kelvin  {  red,   green,  blue,  warm }
    {1800, {1.00f, 0.15f, 0.00f, 0.45f}},
    {2100, {0.80f, 0.11f, 0.00f, 0.65f}},
    {2400, {0.55f, 0.07f, 0.00f, 0.90f}},
    {2700, {0.00f, 0.00f, 0.00f, 1.00f}},
    {3500, {0.00f, 0.10f, 0.12f, 1.00f}},
    {4500, {0.00f, 0.22f, 0.30f, 0.95f}},
    {5500, {0.02f, 0.32f, 0.48f, 0.85f}},
    {6500, {0.05f, 0.40f, 0.62f, 0.75f}},
};

// Stock caps (green 70 %, blue 75 %) and the level at 1 % brightness.
constexpr hl::Calibration CALIBRATION = {
    WHITE_POINTS,
    sizeof WHITE_POINTS / sizeof WHITE_POINTS[0],
    {1.00f, 0.70f, 0.75f, 1.00f},
    0.004f,
};
