# Updating

## Lamps

Lamps update over the air with a signed image, the UF2 file from a release or from your own build
(`firmware/.pio/build/a19ccecwf/firmware.uf2`):

```bash
python -I tools/firmware/lamp.py update 192.168.1.40 firmware.uf2
python -I tools/firmware/lamp.py info 192.168.1.40        # the new version
```

The lamp checks the signature and the whole image before it lets the bootloader install it, so a
broken or tampered image is refused and erased. It answers after about 11 seconds, goes dark for a few
seconds while it installs, and is back on your WiFi about 15 seconds later with its light as it was.

The chip has a single app slot and no rollback, so **update one lamp first**, check it comes back with
the new version and still answers the hub, and only then update the rest. Each release on GitHub
says what changed and gives its images' SHA-256.

## The hub and the dashboard

Build again (see [getting started](getting-started.md), step 1), then on the hub machine:

```bash
sudo systemctl stop loomyn
sudo rsync -a --delete artifacts/publish/loomyn/ /opt/loomyn/     # copied over from the build machine
sudo systemctl start loomyn
```

The home layout (`/var/lib/loomyn/home.json`) and the bulb list (`/etc/loomyn/bulbs.json`) are not
touched. Open dashboards reconnect by themselves.
