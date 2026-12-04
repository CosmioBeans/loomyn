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

Open `http://<the hub's address>/`. On the first visit the dashboard asks for the setup code, which
the hub writes to its log at every start until the first account exists. Read it on the hub machine:

```bash
sudo journalctl -u loomyn | grep "setup code"
```

Then choose your name and a password (any password works). The dashboard opens, with no lamps yet.
That browser stays signed in until you sign out, or until it goes 90 days unused.

The service unit runs the hub under its own locked account in systemd's sandbox. Its state folder,
`/var/lib/loomyn`, holds your lamps and their keys (`devices.json`, readable by the hub only), your
rooms, names and scenes (`home.json`), and the accounts and signed-in browsers (`accounts.json`,
`sessions.json`); its logs go to journald and `/var/log/loomyn`.

## 3. Put Loomyn's firmware on your bulbs

See [flashing](flashing.md). It goes over WiFi; there's nothing to open or solder.

## 4. Set the lamps up and add them to the hub

See [adding lamps](adding-lamps.md): each lamp joins your WiFi, gets its own key, and appears in the
dashboard.

## 5. Use it

- **Edit** (top left) sorts your lamps into rooms, renames them, and blinks one so you can tell which
  bulb it is. It asks you to sign in first.
- Your name (top left, next to Edit) signs you out.
- A lamp's name opens its controls: brightness, white from 1800 to 6500 K, or color.
- A room's name opens the same controls for every lamp in the room at once.

## Good to know

- **One hub per home.** Each bulb accepts one connection at a time, so two hubs fight over them.
- **Block the bulbs' internet access** at your router: they don't need it.
- **Who can do what.** Anyone on your network can see and switch the lamps; changing rooms, names,
  scenes and devices needs a sign-in. To ask for a sign-in before the lamps too, add
  `Hub__SignInForLightControl=true` to `/etc/loomyn/loomyn.env` (create it if it isn't there) and
  run `sudo systemctl restart loomyn`.
- **Forgot your password?** The link on the sign-in page writes a reset code to the hub's log, good
  for 15 minutes: `sudo journalctl -u loomyn | grep "reset code"`.
- **Opening the hub by name.** The hub answers to its IP address and to names ending in `.local`,
  `.lan`, `.home.arpa` or `.internal`. For any other name, add it to `/etc/loomyn/loomyn.env`, such
  as `Hub__AllowedHosts=lights.example.com` (several separated by `;`, or `*.example.com` for every
  name under it), and restart the hub.
- **Don't open the hub to the internet.** It serves plain HTTP. Reach it from outside through your
  own VPN.
- **Setup isn't encrypted.** A lamp's setup network is open, so your WiFi password and the lamp's key
  cross it unencrypted, and keys reach the hub over plain HTTP.
- **Back up `/var/lib/loomyn`** and keep the copy as safe as a password: it holds your lamps' keys as
  well as your rooms, names and scenes. (Lost keys aren't a disaster: reset each lamp with five
  flicks and add it again.)
