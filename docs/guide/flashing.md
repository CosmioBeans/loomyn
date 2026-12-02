# Flashing a bulb with Loomyn's firmware

Over WiFi with [tuya-cloudcutter](https://github.com/tuya-cloudcutter/tuya-cloudcutter): nothing to
open or solder. Tested with cloudcutter commit `9d00f43` on a Raspberry Pi 4.

> **Read this first.** Flashing replaces the stock firmware for good. cloudcutter keeps no copy of
> it, there is no reliable download of it, and going back needs a serial connection inside the bulb.
> A flash that fails partway also needs serial to recover. It worked on every bulb tested, but go in
> knowing that.

## What you need

- A **Linux machine with a WiFi adapter that can act as an access point**, and Ethernet for its own
  network connection (the tool takes over the WiFi for the whole run). A Raspberry Pi 4 on Raspberry Pi
  OS works.
- On it: Docker, `iw`, `tmux` and Git.
- The firmware image for cloudcutter: `image_bk7231t_app.ota.ug.bin`, from a release or from your own
  build (`firmware/.pio/build/a19ccecwf/` after `pio run -d firmware`).
- The bulb, in a lamp or socket you can switch off and on.

## 1. Prepare the flashing machine

```bash
sudo apt install docker.io iw tmux git
git clone https://github.com/tuya-cloudcutter/tuya-cloudcutter.git ~/tuya-cloudcutter
cd ~/tuya-cloudcutter && git checkout 9d00f43
```

Copy the image into `~/tuya-cloudcutter/custom-firmware/`, keeping the `.ug.bin` ending (cloudcutter
lists files by it), for example as `loomyn-0.4.0_bk7231t_app.ota.ug.bin`. If it came from a release,
check its SHA-256 against the one the release gives.

## 2. Start a run

In tmux, so it survives a dropped SSH connection:

```bash
tmux new -s cc
cd ~/tuya-cloudcutter
sudo ./tuya-cloudcutter.sh -w wlan0 -p sylvania-smartplus-a19ccecwf-rgbw-bulb-v1.1.7 \
    -f loomyn-0.4.0_bk7231t_app.ota.ug.bin
```

The first run builds cloudcutter's Docker image (several minutes on a Pi) and downloads the profile.
Then it shows `Scanning for open Tuya SmartLife AP`.

**Which profile:** try `…-v1.1.7` first. If the bulb doesn't take it (step 3), use `…-v1.0.9`. On the
bulbs tested, the version the app showed didn't predict which one worked.

## 3. Put the bulb in pairing mode

Switch the bulb off and on 3 times until it **blinks fast**, then 3 more times until it **blinks
slowly**, and leave it on. Some bulbs need 4–5 switches each round.

The tool finds the bulb's network (`SYLVANIA Smart-XXXX`), runs its first stage and saves the bulb's
cloud identity in `~/tuya-cloudcutter/configured-devices/` (keep that file if you might ever want to
go back). The bulb then reappears by itself as **`A-XXXX`** and the tool moves on to the flash.

If it reappears as `SYLVANIA Smart-XXXX` instead, the tool reports that the profile "did not result in
a successful exploit". Nothing is harmed: start a run with the other profile; if the bulb is still
blinking slowly, it needs no more switching.

Several bulbs can wait in pairing mode at once: the tool takes one, and finishes that same one.

## 4. The flash

The bulb joins the tool's own network (`cloudcutterflash`) and downloads the image.

- **v1.1.7 profile:** done when the screen shows `Done.`
- **v1.0.9 profile:** the tool never says it's finished; it stops at "Firmware update progress: 90%".
  Once it has shown `send complete` and the bulb has left `cloudcutterflash`
  (`sudo docker exec cloudcutter iw dev wlan0 station dump` prints nothing), wait half a minute and
  stop it with Ctrl-C.

Afterward, on a Raspberry Pi, the onboard WiFi doesn't come back from the tool's container. Reload
its driver:

```bash
sudo docker rm -f cloudcutter
sudo modprobe -r brcmfmac_cyw brcmfmac && sudo modprobe brcmfmac
```

## 5. Check it

The bulb comes on at full brightness, 2700 K, and opens its own open network `loomyn-xxxx` (the last
two bytes of its MAC). Join that network from any device and open http://192.168.43.1/api/info: it
answers with `"firmware":"loomyn"`, its version and `"claimed":false`.

Don't start another cloudcutter run while a freshly flashed lamp is waiting for setup: the scan can
pick up its network too.

Next: [adding lamps](adding-lamps.md).

## If something goes wrong

- **The tool never finds the bulb:** it isn't blinking slowly. Try 4–5 switches per round.
- **"did not result in a successful exploit":** the other profile (step 3).
- **No `loomyn-xxxx` network after the flash:** wait two minutes, then switch the bulb off and on once.
  If it still doesn't appear, it needs serial (below).

## Serial, as a last resort

Only if a WiFi flash fails. Unplug the bulb and wait a few minutes (it has a 160 V capacitor), warm
the dome's seam with a hair dryer and work a guitar pick around it; two screws hold the LED board,
and the WB8P module stands upright on the driver board underneath. Its edge pins, from pin 1: 3V3,
GND, P7, P8, P9, P24, P26, ADC, TX1, RX1. Flash with
[ltchiptool](https://docs.libretiny.eu/docs/flashing/tools/ltchiptool/), power-cycling 3V3 as it
connects (there's no reset pin).

- **Never connect a USB-serial adapter while the bulb is in a socket:** its supply isn't isolated from
  mains. Power the module from its own regulated 3.3 V supply.
- Read the full 2 MB flash twice (matching hashes) before writing anything, and never write the
  bootloader. The dump holds your WiFi password and the bulb's cloud keys: keep it private.
