#!/usr/bin/env python3
"""Set up, control and update lamps running Loomyn's firmware (docs/guide/).

    python tools/firmware/lamp.py info    <address>
    python tools/firmware/lamp.py state   <address>
    python tools/firmware/lamp.py set     <address> power=1 brightness=60 kelvin=3000 [fade=400]
    python tools/firmware/lamp.py channels <address> red=50 green=9 blue=0 warm=100   (calibration, 0.3.0+)
    python tools/firmware/lamp.py restart <address>
    python tools/firmware/lamp.py update  <address> <image.uf2>
    python tools/firmware/lamp.py setup   <name> [--ssid NAME]     (PC joined to the lamp's own network)
    python tools/firmware/lamp.py adopt   <name> <address> --hub http://<hub>   (add it to the hub; asks
                                                                               you to sign in to the hub)

Keys live in the config folder: `config/lamps.local.json` in this repository, or wherever
LOOMYN_CONFIG_DIR points. The file is ignored by git and holds secrets. This tool never prints a key.
`setup` makes a new random key for the lamp, asks for the WiFi password without echoing it, and sends
both to the lamp at 192.168.43.1 (the Beken chip's own access-point address).

Standard library only; run with `python -I` like the other tools.
"""

from __future__ import annotations

import argparse
import getpass
import hashlib
import hmac
import http.client
import json
import os
import secrets
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
CONFIG = Path(os.environ.get("LOOMYN_CONFIG_DIR") or REPO / "config")
KEYS = CONFIG / "lamps.local.json"  # each lamp's key, by MAC
SETUP_ADDRESS = "192.168.43.1"  # the BK7231T's access point; Loomyn's firmware keeps it
TIMEOUT = 10
# The lamp answers once it has written and checked the whole image: about 11 s for 1.8 MB, just
# over TIMEOUT. It installs and is back on the network about 15 s later.
UPDATE_TIMEOUT = 120
# The hub answers `adopt` only after it has asked the lamp who it is and checked the key.
HUB_TIMEOUT = 30
SESSION_COOKIES = ("loomyn-session", "__Host-loomyn-session")  # the hub's sign-in cookie, over HTTP and HTTPS
LOOMYN_FIRMWARE = ("loomyn", "home-lighting")  # "firmware" in /api/info; the second before 0.4.0


# ---------------------------------------------------------------- keys

def load_keys() -> dict:
    if not KEYS.exists():
        return {"lamps": []}
    try:
        data = json.loads(KEYS.read_text(encoding="utf-8"))
    except (OSError, ValueError) as error:
        sys.exit(f"Couldn't read {shown(KEYS)}: {error}")
    if not isinstance(data, dict) or not isinstance(data.get("lamps"), list):
        sys.exit(f"{shown(KEYS)} has no \"lamps\" list.")
    return data


def save_keys(data: dict) -> None:
    write_private(KEYS, json.dumps(data, indent=2) + "\n")


def write_private(path: Path, text: str) -> None:
    """Replaces `path` with `text`, readable by its owner only (0600 on Linux and macOS).

    The text goes to `<name>.tmp`, is flushed to disk, then renamed over the file, so a crash leaves
    the old file or the new one, never half of one.
    """
    path.parent.mkdir(parents=True, exist_ok=True)
    temp = path.with_name(path.name + ".tmp")
    temp.unlink(missing_ok=True)  # one left by a crash could have any mode; a new file gets 0600
    descriptor = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_BINARY", 0), 0o600)
    try:
        with os.fdopen(descriptor, "wb") as file:
            file.write(text.encode("utf-8"))
            file.flush()
            os.fsync(file.fileno())
        os.replace(temp, path)
    except BaseException:
        temp.unlink(missing_ok=True)
        raise
    if os.name == "posix":
        os.chmod(path, 0o600)  # the umask may have taken more than group and other bits


def key_for(info: dict) -> bytes:
    """The key for a lamp, found by its MAC address (from GET /api/info)."""
    for lamp in load_keys()["lamps"]:
        if lamp.get("mac", "").lower() == info.get("mac", "").lower():
            return bytes.fromhex(lamp["key"])
    sys.exit(f"No key for {info.get('mac')} in {shown(KEYS)}. Was it set up with this tool?")


# ---------------------------------------------------------------- HTTP

def call(method: str, url: str, body: bytes | None = None, headers: dict | None = None,
         timeout: float = TIMEOUT) -> dict:
    """One request to a lamp; its JSON answer. Any failure ends the program with a short message."""
    try:
        request = urllib.request.Request(url, data=body, method=method, headers=headers or {})
        with urllib.request.urlopen(request, timeout=timeout) as response:
            raw = response.read()
    except urllib.error.HTTPError as error:
        try:
            detail = json.loads(error.read()).get("error", "")
        except (OSError, ValueError, AttributeError):
            detail = ""
        sys.exit(f"{method} {url}: {error.code} {detail}".rstrip())
    except (OSError, http.client.HTTPException, ValueError) as error:
        sys.exit(f"{method} {url}: {network_problem(error)}")
    try:
        answer = json.loads(raw or b"{}")
    except ValueError:
        answer = None
    if not isinstance(answer, dict):
        sys.exit(f"{method} {url}: the answer isn't a Loomyn lamp's JSON.")
    return answer


def network_problem(error: BaseException) -> str:
    """A request's failure in a few words."""
    if isinstance(error, urllib.error.URLError) and not isinstance(error.reason, str):
        error = error.reason
    if isinstance(error, TimeoutError):
        return "no answer in time"
    if isinstance(error, http.client.RemoteDisconnected):
        return "the connection closed without an answer"
    if isinstance(error, urllib.error.URLError):
        return str(error.reason)
    return str(error) or type(error).__name__


def base(address: str) -> str:
    return f"http://{address}"


def lamp_info(address: str) -> dict:
    """GET /api/info, from a lamp on Loomyn's firmware (anything else ends the program)."""
    info = call("GET", base(address) + "/api/info")
    if info.get("firmware") not in LOOMYN_FIRMWARE or not info.get("mac"):
        sys.exit(f"{address} isn't a lamp on Loomyn's firmware (it says firmware {info.get('firmware')!r}).")
    return info


def hub_url(raw: str) -> str:
    """The hub's base URL: http:// added when no scheme is given, no trailing slash."""
    hub = raw.strip().rstrip("/")
    if hub and "://" not in hub:
        hub = "http://" + hub
    parts = urllib.parse.urlsplit(hub)
    if parts.scheme not in ("http", "https") or not parts.netloc:
        sys.exit(f"{raw!r} isn't a hub address. Give one such as http://192.168.1.10.")
    return hub


def signed_headers(key: bytes, path: str, session: str, counter: int, content_sha256: str) -> dict:
    message = f"POST {path}\n{session}\n{counter}\n{content_sha256}".encode()
    return {
        "X-Session": session,
        "X-Counter": str(counter),
        "X-Content-Sha256": content_sha256,
        "X-Signature": hmac.new(key, message, hashlib.sha256).hexdigest(),
    }


def signed_post(address: str, path: str, body: bytes, content_type: str, content_sha256: str | None = None,
                timeout: float = TIMEOUT) -> dict:
    info = lamp_info(address)
    key = key_for(info)
    digest = content_sha256 or hashlib.sha256(body).hexdigest()
    # The lamp refuses any counter not above the last one it accepted this boot, from anyone. The
    # hub counts in milliseconds since 1970 (FirmwareDriver), so this tool does too.
    counter = time.time_ns() // 1_000_000
    headers = signed_headers(key, path, str(info.get("session", "")), counter, digest)
    headers["Content-Type"] = content_type
    return call("POST", base(address) + path, body, headers, timeout)


# ---------------------------------------------------------------- commands

def cmd_info(args) -> None:
    print(json.dumps(call("GET", base(args.address) + "/api/info"), indent=2))


def cmd_state(args) -> None:
    print(json.dumps(call("GET", base(args.address) + "/api/state"), indent=2))


def cmd_set(args) -> None:
    body = "&".join(args.fields).encode()
    print(json.dumps(signed_post(args.address, "/api/state", body, "text/plain"), indent=2))


def cmd_channels(args) -> None:
    """Calibration: the four LED channels directly, in percent, until the next change (not saved)."""
    body = "&".join(args.fields).encode()
    print(json.dumps(signed_post(args.address, "/api/channels", body, "text/plain"), indent=2))


def cmd_restart(args) -> None:
    print(json.dumps(signed_post(args.address, "/api/restart", b"restart=1", "text/plain"), indent=2))


def cmd_update(args) -> None:
    path = Path(args.image)
    if not path.is_file():
        sys.exit(f"There's no file {args.image}.")
    try:
        image = path.read_bytes()
    except OSError as error:
        sys.exit(f"Couldn't read {args.image}: {error.strerror or error}")
    digest = hashlib.sha256(image).hexdigest()
    boundary = uuid.uuid4().hex
    # A fixed file name: the lamp ignores it, and the real one could break the header.
    body = (
        f"--{boundary}\r\n"
        'Content-Disposition: form-data; name="image"; filename="firmware.uf2"\r\n'
        "Content-Type: application/octet-stream\r\n\r\n"
    ).encode() + image + f"\r\n--{boundary}--\r\n".encode()
    print(f"Sending {len(image)} bytes (sha256 {digest[:12]}...); back on the network in about half a minute")
    result = signed_post(args.address, "/api/update", body, f"multipart/form-data; boundary={boundary}", digest,
                         UPDATE_TIMEOUT)
    print(json.dumps(result, indent=2))


def cmd_setup(args) -> None:
    info = call("GET", base(SETUP_ADDRESS) + "/api/info")
    # The WiFi password goes only to a Loomyn lamp in setup mode, never to whatever else answers at
    # this address (a phone's hotspot can use it too).
    if info.get("firmware") not in LOOMYN_FIRMWARE or not info.get("mac"):
        sys.exit(f"What answers at {SETUP_ADDRESS} isn't a Loomyn lamp. Join the lamp's own network, "
                 "loomyn-xxxx, first.")
    if info.get("claimed"):
        sys.exit("That lamp is already set up. Five quick power cycles return it to setup mode.")
    if info.get("network") != "setup":
        sys.exit(f"That lamp isn't in setup mode (its network is {info.get('network')!r}).")
    ssid = args.ssid or input("Home WiFi name: ").strip()
    password = getpass.getpass("Home WiFi password (not shown): ")
    key = secrets.token_bytes(32)

    data = load_keys()
    data["lamps"] = [l for l in data["lamps"] if l.get("mac", "").lower() != info["mac"].lower()]
    data["lamps"].append({"name": args.name, "mac": info["mac"], "key": key.hex()})
    save_keys(data)  # before sending, so the key is never lost

    form = urllib.parse.urlencode({"ssid": ssid, "password": password, "key": key.hex(), "name": args.name})
    call("POST", base(SETUP_ADDRESS) + "/api/setup", form.encode(),
         {"Content-Type": "application/x-www-form-urlencoded"})
    print(f"{args.name} ({info['mac']}) is joining {ssid}; key saved in {shown(KEYS)}.")


def cmd_adopt(args) -> None:
    """Give the hub a set-up lamp and its key (from the config folder).

    The hub checks that the lamp answers and takes the key, then adds it as a lamp with this name. A
    lamp the hub already knows (the same MAC: say, one reset and set up again) gets its new key and
    keeps its id, name, room and scenes; so does a stock bulb the hub had at the same address.
    """
    raw_hub = args.hub or os.environ.get("LOOMYN_HUB") or ""
    if not raw_hub.strip():
        sys.exit("Which hub? Give --hub http://<the hub's address>, or set LOOMYN_HUB.")
    hub = hub_url(raw_hub)
    info = lamp_info(args.address)
    if not info.get("claimed"):
        sys.exit(f"{args.address} isn't set up yet: run setup first.")
    if info.get("name") != args.name:
        print(f'Note: the lamp calls itself "{info.get("name")}".')
    body = {"address": args.address, "key": key_for(info).hex(), "name": args.name}
    cookie = hub_sign_in(hub)
    try:
        status, device = hub_post(hub + "/api/devices", body, cookie)
    finally:
        hub_sign_out(hub, cookie)
    if status == 201:
        print(f"{args.name} ({info['mac']}) at {args.address}: added to the hub as lamp {device.get('lampId')}.")
    else:
        print(f"{info['mac']} at {args.address}: the hub already knew it as {device.get('id')}; it now has this "
              f"key and keeps its name and room (lamp {device.get('lampId')}).")


def hub_sign_in(hub: str) -> str:
    """Signs in to the hub with a name and password typed here (never stored or shown).

    Returns the session cookie, as `name=value`, for the requests that follow.
    """
    print(f"Sign in to the hub at {hub} (the password is not shown or stored).")
    name = input("Name: ").strip()
    body = json.dumps({"name": name, "password": getpass.getpass("Password: ")}).encode()
    try:
        request = urllib.request.Request(hub + "/api/session", data=body, method="POST",
                                         headers={"Content-Type": "application/json"})
        del body
        with urllib.request.urlopen(request, timeout=HUB_TIMEOUT) as response:
            cookies = response.headers.get_all("Set-Cookie") or []
    except urllib.error.HTTPError as error:
        sys.exit(f"The hub refused the sign-in: {hub_problem(error)}")
    except (OSError, http.client.HTTPException, ValueError) as error:
        sys.exit(f"POST {hub}/api/session: {network_problem(error)}")
    for cookie in cookies:
        pair = cookie.split(";", 1)[0].strip()
        if pair.partition("=")[0] in SESSION_COOKIES:
            return pair
    sys.exit("The hub didn't start a session. Is that a Loomyn hub's address?")


def hub_sign_out(hub: str, cookie: str) -> None:
    """Ends the session, so it doesn't linger in the hub's list. A failure here changes nothing."""
    try:
        request = urllib.request.Request(hub + "/api/session", method="DELETE", headers={"Cookie": cookie})
        with urllib.request.urlopen(request, timeout=HUB_TIMEOUT):
            pass
    except (OSError, http.client.HTTPException, ValueError):
        pass


def hub_problem(error: urllib.error.HTTPError) -> str:
    """The hub's reasons for refusing a request (RFC 9457 problem details), in a sentence."""
    try:
        problem = json.loads(error.read() or b"{}")
    except (OSError, ValueError):
        problem = {}
    if not isinstance(problem, dict):
        problem = {}
    errors = problem.get("errors")
    reasons = [m for messages in errors.values() for m in messages] if isinstance(errors, dict) else []
    return " ".join(reasons) or " ".join(str(p) for p in (problem.get("title"), problem.get("detail")) if p) or str(error.code)


def hub_post(url: str, body: dict, cookie: str) -> tuple[int, dict]:
    """POST JSON to the hub, signed in; on a refusal, exit with the hub's reasons (never the body: it has a key)."""
    try:
        request = urllib.request.Request(url, data=json.dumps(body).encode(), method="POST",
                                         headers={"Content-Type": "application/json", "Cookie": cookie})
        with urllib.request.urlopen(request, timeout=HUB_TIMEOUT) as response:
            status, raw = response.status, response.read()
    except urllib.error.HTTPError as error:
        sys.exit(f"The hub refused: {hub_problem(error)}")
    except (OSError, http.client.HTTPException, ValueError) as error:
        sys.exit(f"POST {url}: {network_problem(error)}")
    try:
        answer = json.loads(raw or b"{}")
    except ValueError:
        answer = None
    if not isinstance(answer, dict):
        sys.exit(f"POST {url}: the answer isn't the hub's JSON. Is that the hub's address?")
    return status, answer


def shown(path: Path) -> str:
    """A path as people see it: relative to the repository when it's inside it."""
    try:
        return str(path.relative_to(REPO))
    except ValueError:
        return str(path)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)
    for name, handler in (("info", cmd_info), ("state", cmd_state), ("restart", cmd_restart)):
        p = sub.add_parser(name)
        p.add_argument("address")
        p.set_defaults(handler=handler)
    p = sub.add_parser("set")
    p.add_argument("address")
    p.add_argument("fields", nargs="+", help="power=1 brightness=60 kelvin=3000 hue=0 saturation=100 fade=400")
    p.set_defaults(handler=cmd_set)
    p = sub.add_parser("channels")
    p.add_argument("address")
    p.add_argument("fields", nargs="+", help="red=50 green=9 blue=0 warm=100 (percent; stock caps still apply)")
    p.set_defaults(handler=cmd_channels)
    p = sub.add_parser("update")
    p.add_argument("address")
    p.add_argument("image")
    p.set_defaults(handler=cmd_update)
    p = sub.add_parser("setup")
    p.add_argument("name")
    p.add_argument("--ssid")
    p.set_defaults(handler=cmd_setup)
    p = sub.add_parser("adopt")
    p.add_argument("name")
    p.add_argument("address")
    p.add_argument("--hub", help="the hub's address, such as http://192.168.1.10 (or set LOOMYN_HUB)")
    p.set_defaults(handler=cmd_adopt)
    args = parser.parse_args()
    args.handler(args)


if __name__ == "__main__":
    main()
