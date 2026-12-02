# Loomyn

Local control for smart bulbs. Loomyn replaces a supported bulb's cloud firmware over WiFi, with
nothing to open, and runs it from a small hub on your own network with a dashboard in any browser. No
cloud, no account, no internet needed.

> **Early days:** installing means building from source and keeping one configuration file.

## Features

- Rooms, names and live control of every lamp: brightness, white from 1800 to 6500 K, or any color,
  for one lamp or a whole room.
- Warmer whites than the bulbs shipped with, down to candlelight.
- Updates over the air, accepted only when signed for that lamp and checked in full first.
- A lamp that loses its WiFi offers its own network again; five quick flicks of the wall switch reset
  it.
- Every command to a lamp is signed with that lamp's own key.

## Supported bulbs

Sylvania Smart+ WiFi A19 Full Color (A19CCECWF). Details: [supported bulbs](docs/guide/supported-bulbs.md).

## Getting started

1. [Build and install the hub](docs/guide/getting-started.md)
2. [Flash your bulbs](docs/guide/flashing.md)
3. [Add them](docs/guide/adding-lamps.md)
4. [Update lamps and the hub](docs/guide/updating.md)

Bulbs still on their stock firmware can be controlled too: [stock bulbs](docs/guide/stock-bulbs.md).

## Roadmap

- A Docker image and a first-run wizard
- Sign-in for the dashboard
- Finding, adding and updating lamps from the dashboard
- Flashing from the dashboard, through a Raspberry Pi
- More bulb models

## License

[MIT](LICENSE). Loomyn is not affiliated with Sylvania, LEDVANCE or Tuya.
