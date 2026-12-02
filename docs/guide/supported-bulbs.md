# Supported bulbs

| Bulb | Inside | Stock firmware | Status |
|---|---|---|---|
| **Sylvania Smart+ WiFi A19 Full Color** (A19CCECWF), E26, 9 W | Beken BK7231T on a Tuya WB8P module; red, green, blue and warm-white LEDs | v1.0.9 and v1.1.7 flashed over WiFi (a profile exists for v1.1.4) | Tested on seven bulbs |

## Telling which bulb you have

- The base is printed `A19CCECWF` and "SMART+ WiFi A19 Full Color".
- The stock firmware's version is shown in the Sylvania app (the bulb's settings, firmware update,
  main module). **Don't update it**: the flashing tool supports the versions above, and an update
  can't be undone.

Inside is a Tuya WB8P module with a Beken BK7231T chip (2.4 GHz WiFi only) driving red, green, blue
and warm-white LEDs on pins P7, P8, P9 and P24. There are no cool-white LEDs: cooler whites mix RGB
into the warm white.

## What Loomyn's firmware gives these bulbs

- White from 1800 to 6500 K (the stock firmware stops at 2700 K), and full color.
- Smooth fades; brightness that looks even from 1 to 100 %.
- The light comes back as it was after a power cut or the wall switch.
- Signed commands only, updates over the air, and no cloud.

## Bulbs still on their stock firmware

The hub can also drive stock Tuya bulbs on your network, if you have each bulb's local key: see
[stock bulbs](stock-bulbs.md).

## Other bulbs

Many Tuya bulbs use the same Beken chips with different pins and LEDs. Each needs a profile (its pin
map, current limits and white calibration), which is on the [roadmap](../../README.md#roadmap).
If you'd like yours supported, open an issue with the model, a photo of the label, the stock firmware
version, and, if you've opened one, a photo of the module.
