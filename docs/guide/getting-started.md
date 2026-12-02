# Getting started

Loomyn replaces your smart bulbs' cloud firmware with its own and gives them a private dashboard on
your own network. The bulbs, the hub and the dashboard never need the internet.

> **Early days.** Installing means building from source and setting lamps up from a terminal. A Docker
> image, a setup wizard, and adding and updating lamps from the dashboard are on the
> [roadmap](../../README.md#roadmap).

## What you need

- **[Supported bulbs](supported-bulbs.md).**
- **An always-on machine for the hub** on the same network as the bulbs: a Linux VM, a Raspberry Pi
  or a home server. One or two CPU cores and 1 GB of memory are plenty.
- **To build:** the [.NET 10 SDK](https://dotnet.microsoft.com/download) (10.0.404 or later),
  [Node.js](https://nodejs.org) 22.17 or later with [pnpm](https://pnpm.io), and Git.
- **To flash bulbs:** a Linux machine with a WiFi adapter that can act as an access point (a Raspberry
  Pi 4 works) and Docker. See [flashing](flashing.md).
- **To set up lamps:** Python 3.10 or later, and a computer with WiFi.

## 1. Build the hub and the dashboard

```bash
git clone https://github.com/CosmioBeans/loomyn.git
cd loomyn
pnpm --dir web install
pnpm --dir web build                 # the dashboard, into the hub's wwwroot
dotnet publish hub/src/Hub.Server -c Release -o artifacts/publish/loomyn
```

`artifacts/publish/loomyn/` now holds the hub with the dashboard. To try it on your own computer
first, run `dotnet run --project hub/src/Hub.Server` and open http://localhost:8090.

## 2. Install the hub as a service (Linux)

On the hub machine, install the **ASP.NET Core 10 runtime**
([Microsoft's instructions](https://learn.microsoft.com/dotnet/core/install/linux)). The service runs
`/usr/bin/dotnet`: if the runtime is installed elsewhere (by Microsoft's install script, for example),
link it there or change `ExecStart` in the unit. Then:

```bash
sudo useradd --system --no-create-home --shell /usr/sbin/nologin loomyn
sudo mkdir -p /opt/loomyn /etc/loomyn
sudo cp -r artifacts/publish/loomyn/. /opt/loomyn/     # copied over from the build machine
sudo cp deploy/linux/loomyn.service /etc/systemd/system/
```

```bash
sudo systemctl daemon-reload && sudo systemctl enable --now loomyn
```

Open `http://<the hub's address>/`: the dashboard appears, with no lamps yet. The service unit runs
the hub under its own locked account in systemd's sandbox. Its state folder, `/var/lib/loomyn`,
holds your lamps and their keys (`devices.json`, readable by the hub only) and your rooms, names and
scenes (`home.json`); its logs go to journald and `/var/log/loomyn`.

## 3. Put Loomyn's firmware on your bulbs

See [flashing](flashing.md). It goes over WiFi; there's nothing to open or solder.

## 4. Set the lamps up and add them to the hub

See [adding lamps](adding-lamps.md): each lamp joins your WiFi, gets its own key, and appears in the
dashboard.

## 5. Use it

- **Edit** (top left) sorts your lamps into rooms, renames them, and blinks one so you can tell which
  bulb it is.
- A lamp's name opens its controls: brightness, white from 1800 to 6500 K, or color.
- A room's name opens the same controls for every lamp in the room at once.

## Good to know

- **One hub per home.** Each bulb accepts one connection at a time, so two hubs fight over them.
- **Block the bulbs' internet access** at your router: they don't need it.
- **There is no sign-in yet.** Anyone on your network can change the lights. Don't open the hub to the
  internet; reach it from outside through your own VPN.
- **Setup isn't encrypted.** A lamp's setup network is open, so your WiFi password and the lamp's key
  cross it unencrypted, and keys reach the hub over plain HTTP.
- **Back up `/var/lib/loomyn`** and keep the copy as safe as a password: it holds your lamps' keys as
  well as your rooms, names and scenes. (Lost keys aren't a disaster: reset each lamp with five
  flicks and add it again.)
