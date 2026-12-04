# Bulbs on their stock firmware

The hub can also drive bulbs still on their vendor firmware, over Tuya's local protocol (version
3.3) and without the cloud, as long as it has each bulb's **local key**. You get no warmer whites, no
updates, and firmware that keeps trying to reach its cloud, but it's a way to start before flashing.

## Discovery

- Every few seconds each bulb broadcasts on **UDP 6667**, encrypted with Tuya's public discovery key
  (the MD5 of `yGAdlopoPVldABfn`). The packet holds its IP address, device id, product key and protocol
  version. `tools/network/tuya-listen.ps1` (PowerShell) decodes them. The bulbs don't answer ping.
- While unpaired they also advertise over Bluetooth LE as "TY"; the BLE address is the WiFi MAC
  written backward.

## Talking to a bulb

- TCP **port 6668**, one connection at a time, AES-128-ECB with the bulb's 16-character local key.
- Frame: `000055AA | seq | cmd | length | payload | CRC32 | 0000AA55`.
- Status query: command 10 (DP_QUERY); the payload is the encrypted JSON.
- Control: command 7 (CONTROL); the payload is `"3.3"`, 12 zero bytes, then the encrypted JSON.
- After a change the bulb pushes command 8 messages for every data point that changed, then a
  command 7 acknowledgment.

## Data points

| DP | Meaning | Values |
|---|---|---|
| 20 | Power | `true` / `false` |
| 21 | Mode | `white`, `colour` (Tuya's spelling), `scene`, `music` |
| 22 | Brightness (white mode) | 10–1000 |
| 23 | Color temperature | 0 (warm) – 1000 (cool) |
| 24 | Color | `HHHHSSSSVVVV` hex: hue 0–360, saturation 0–1000, value 0–1000 |
| 25 | Scene data | Tuya's scene string |
| 26 | Countdown | seconds |

## Quirks without the cloud

Bulbs blocked from the internet keep working locally, with two quirks the hub handles:

- **An empty state after a reboot.** A bulb that restarts without reaching its cloud may answer status
  queries with `json obj data unvalid` (and its clock counts from boot). One local control command
  makes it report its full state again; the hub sends a harmless one (DP 26, the countdown, set to 0).
- **Quiet every five minutes.** A bulb cut off from the cloud stops answering for a few seconds every
  five minutes (one to three missed status checks), most likely while its cloud connection attempt
  times out. The hub shows a bulb offline only after 25 seconds without an answer
  (`Hub:OfflineAfterSeconds`) and retries a command that lands in a quiet spell after 1.5 and 3
  seconds.

## Getting the local keys

The keys come from the vendor's cloud. For Sylvania bulbs on Sylvania's US cloud (the one the US app
uses), `tools/tuya/fetch-keys.py` gets them using
[FlagX/ha-ledvance-tuya-resync-localkey](https://github.com/FlagX/ha-ledvance-tuya-resync-localkey)
(MIT), which only signs in and lists your devices:

1. Find the bulbs: `tools/network/tuya-listen.ps1` lists each one's address and device id.
2. Download FlagX at a fixed commit into its own folder under `local/`, read it, and make a throwaway
   virtual environment there with `pip install requests`.
3. Run `tools/tuya/fetch-keys.py` with that environment's Python (`-I`), the FlagX folder, the config
   file (`config/bulbs.local.json`), `<deviceId>=<ip>` for each bulb and
   `--hub http://<the hub's address>`, and type your Sylvania account's email and password, then your
   hub account's name and password. It keeps the keys in the config file, adds each bulb to the hub
   (which checks the bulb answers with its key, then shows it as a lamp, no restart needed), and never
   prints a key.
4. Delete the download and the environment.
5. Reserve each bulb's address in your router, then block its internet access.

When you flash a stock bulb later and add it with `lamp.py adopt` at the same address, it keeps its
name, room and scenes.

Keys change only if a bulb is reset or paired again in the vendor's app. Once the bulbs are blocked
from the internet, fetching keys again means lifting the block for a moment.
