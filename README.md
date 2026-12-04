# Loomyn

[![CI](https://github.com/CosmioBeans/loomyn/actions/workflows/ci.yml/badge.svg)](https://github.com/CosmioBeans/loomyn/actions/workflows/ci.yml)

Open-source firmware, hub and web dashboard for controlling smart home devices locally. Devices run
Loomyn's firmware in place of the vendor's, a hub on the local network talks to them, and the
dashboard works in any browser. Nothing depends on a cloud service, a vendor account or an internet
connection.

Smart bulbs are supported today. Other devices are on the [roadmap](#roadmap).

> **Early development.** Installing means building from source and setting devices up from a
> terminal.

## How it works

| Part | What it does |
|---|---|
| Firmware | Runs on each device instead of the vendor's firmware. Installs over WiFi on supported bulbs, without opening them. Accepts only requests signed with the device's own key. |
| Hub | A .NET service on an always-on machine: a Raspberry Pi, a VM or a home server. Keeps the devices, their keys and the home layout, sends the commands, and serves the dashboard and an HTTP API with live events. |
| Dashboard | A web app served by the hub, designed for phones first and usable on any screen. |

The hub can also control bulbs still on their stock Tuya firmware, given each bulb's local key.

## Features

### Dashboard

- Rooms and their lamps, kept live: a change made anywhere shows on every open dashboard.
- On and off, brightness, white from 1800 to 6500 K, and full color, for one lamp or a whole room.
- All on and all off for the home, with a count of the lamps that are lit.
- Edit mode: add, rename, reorder and delete rooms; rename, reorder and move lamps; blink a lamp to
  find it.
- Lamp details open as a sheet on phones, a dialog on tablets and a side pane on wide screens.
- Reconnects by itself and shows which lamps aren't answering.
- Sign-in with a name and password. The first account is made with a setup code from the hub's
  log, and a forgotten password is reset with a code written there too.
- Labeled for screen readers, and follows the system's reduced-motion setting.

### Hub

- Devices are added, moved and removed through the API with no restart. Before saving a device, the
  hub checks that it answers and accepts its key. The API never returns keys.
- A lamp that is reset and set up again keeps its name, room and scenes. So does a stock bulb flashed
  at the same address.
- Commands go to one lamp, a list of lamps, a room, a zone or the whole home. Zones and scenes are in
  the API; their dashboard screens are planned.
- State is saved with atomic writes and a backup copy. A damaged file is set aside, not overwritten.
- Live events over Server-Sent Events, a `/healthz` check, and logs to the console, rolling files and
  journald.

### Firmware

For the Sylvania A19 Full Color bulb:

- White from 1800 to 6500 K (the stock firmware stops at 2700 K) and full color, with smooth fades
  and an even brightness curve.
- After a power cut or the wall switch, the light comes on with its last color and brightness. Any
  other restart, such as an update, keeps it on or off as it was.
- Requests are signed with HMAC-SHA256 and the lamp's own key, with a new session each boot and a
  counter against replays.
- Signed updates over the air. The image is checked in full before it's installed.
- Setup over the lamp's own WiFi network, `loomyn-xxxx`. A lamp that loses its network for 5 minutes
  opens it again, and five short power-ups from the wall switch reset the lamp.
- Found on the network by mDNS as `loomyn-xxxx.local`, service `_loomyn._tcp`.

### Tools

| Script | Use |
|---|---|
| `tools/firmware/lamp.py` | Set up a lamp, add it to the hub, read its state, send commands, update its firmware |
| `tools/tuya/fetch-keys.py` | Fetch stock bulbs' local keys from the Sylvania cloud (US accounts) and add the bulbs to the hub |
| `tools/network/tuya-listen.ps1` | List stock Tuya bulbs on the network from their broadcasts |
| `tools/check.ps1` | Run every check that CI runs |

## Supported devices

| Device | Model | Inside | Status |
|---|---|---|---|
| Sylvania Smart+ WiFi A19 Full Color bulb | A19CCECWF | Beken BK7231T on a Tuya WB8P module; RGB and warm-white LEDs | Flashed over WiFi from stock firmware v1.0.9 and v1.1.7; tested on seven bulbs |

How to identify the bulb and its firmware version: [supported bulbs](docs/guide/supported-bulbs.md).
To ask for another model, open an issue with the model number, a photo of its label and its firmware
version.

## Getting started

You need an always-on Linux machine for the hub, the .NET 10 SDK and Node.js with pnpm to build, a
Linux machine with WiFi and Docker to flash bulbs (a Raspberry Pi 4 works), and Python 3.10 or later
to set lamps up. The [getting started](docs/guide/getting-started.md) page has the details.

1. [Build and install the hub](docs/guide/getting-started.md)
2. [Flash the bulbs](docs/guide/flashing.md)
3. [Add them to the hub](docs/guide/adding-lamps.md)
4. [Update lamps and the hub](docs/guide/updating.md)

To control bulbs that keep their stock firmware, see [stock bulbs](docs/guide/stock-bulbs.md).

## Security

- Changing rooms, lamps, scenes, devices and accounts needs a sign-in. Seeing and switching the
  lamps doesn't, unless `Hub__SignInForLightControl` is `true`. Sign-in attempts are rate-limited,
  and sessions end after 90 days unused.
- Creating the first account and resetting a password take a code the hub writes to its log, so
  only someone who can read the log can do either.
- The hub answers only to an IP address, `localhost`, names ending in `.local`, `.lan`,
  `.home.arpa` or `.internal`, and the names listed in `Hub__AllowedHosts`. It refuses changes that
  a browser says come from another site.
- The hub serves plain HTTP, so passwords, session cookies and the keys sent when adding a device
  cross the network unencrypted. Keep the hub on the local network, and reach it from outside
  through a VPN.
- A lamp's setup network is open. During setup, the WiFi password and the lamp's key cross it
  unencrypted.
- Lamps accept only requests signed with their own key. The hub keeps the keys in `devices.json` in
  its state folder, readable only by the hub's account. Keep backups of that folder private.
- The bulbs don't need internet access. Block it at the router.

## API

All endpoints take and return JSON. Changes need a session cookie from `POST /api/session`;
seeing and switching the lamps don't, unless `Hub__SignInForLightControl` is `true`.

| Endpoint | Purpose |
|---|---|
| `GET`, `POST`, `DELETE /api/session` | Who is signed in; sign in; sign out |
| `POST /api/setup` | The first account, with the setup code from the hub's log |
| `POST /api/password-reset`, `POST /api/password-reset/complete` | A reset code written to the hub's log; a new password with it |
| `/api/accounts`, `/api/sessions`, `PUT /api/account/password` | People, signed-in browsers, your own password |
| `GET /api/lamps`, `GET /api/lamps/{id}` | Lamps with their current state |
| `POST /api/lamps/{id}/command`, `POST /api/lamps/command` | Commands to one lamp, or to lamps, a room, a zone or the home |
| `POST /api/lamps/{id}/identify` | Blink a lamp |
| `PATCH /api/lamps/{id}`, `PUT /api/lamps/order` | Rename a lamp, move it to a room, reorder lamps |
| `GET /api/home` | Rooms, zones, scenes, names and order |
| `/api/rooms`, `/api/zones`, `/api/scenes` | Add, change and delete them; `POST /api/scenes/{id}/activate` |
| `/api/devices` | List, add, change the address of and remove devices |
| `GET /api/events` | Live events (Server-Sent Events) |
| `GET /healthz` | Health check |

## Development

| Folder | Contents |
|---|---|
| `firmware/` | PlatformIO project for LibreTiny (C++). The hardware-independent logic is in `lib/core`, with native unit tests. |
| `hub/` | .NET 10 solution: `Hub.Core` (models and edit rules), `Hub.Devices` (drivers for Loomyn and stock Tuya firmware), `Hub.Server` (API, live events, storage) and their tests. |
| `web/` | The dashboard: SvelteKit with Svelte 5 and TypeScript, built as static files into the hub. |
| `tools/` | The scripts above. |
| `deploy/linux/` | The systemd unit. |
| `docs/guide/` | The user guide. |

```bash
dotnet run --project hub/src/Hub.Server     # the hub, on http://localhost:8090
pnpm --dir web install
pnpm --dir web dev                          # the dashboard with live reload, on http://localhost:5173
pio run -d firmware                         # the firmware image
pwsh tools/check.ps1 -Firmware              # every check that CI runs
```

The dashboard's dev server forwards API calls to the hub at `HUB_URL` (default
`http://localhost:8090`). Run `tools/check.ps1` before opening a pull request; CI runs the same
checks on every push.

## Roadmap

- A Docker image
- Settings in the dashboard: people, signed-in browsers, passwords, and sign-in for the lamps
- Finding, adding and updating devices from the dashboard
- Scene and zone screens in the dashboard
- A `loomyn` command-line tool for flashing and setup
- Flashing from the dashboard through a Raspberry Pi
- More bulb models
- Other devices: appliances built on Tuya WiFi modules, such as humidifiers, fans and plugs, and ESP32
  retrofits for appliances with no WiFi

## License

[MIT](LICENSE). Loomyn is not affiliated with Sylvania, LEDVANCE or Tuya.
