#!/usr/bin/env python3
"""
Fetch the local keys of new stock (Tuya) bulbs from the Sylvania cloud, keep them in
config/bulbs.local.json and add the bulbs to the hub, without ever printing a key
(docs/guide/stock-bulbs.md).

It uses FlagX/ha-ledvance-tuya-resync-localkey (MIT), downloaded at a pinned commit and reviewed:
pass its folder. That code only signs in and lists devices here; nothing else is called.

    <venv-python> -I tools/tuya/fetch-keys.py <flagx-folder> config/bulbs.local.json \\
        <deviceId>=<ip> [<deviceId>=<ip> ...] [--hub http://<hub>]

<venv-python> is the virtual environment's Python (Scripts\\python.exe on Windows, bin/python
elsewhere). The Sylvania email and password are typed at the prompt and never stored, logged or
printed.

Bulbs already in the config keep their keys; one given a different address here gets that address.
With --hub (or LOOMYN_HUB set), each bulb named is also added to the hub, which checks it answers
with its key and adds it as a lamp. Adding needs a sign-in to the hub, typed at the prompt too.
"""

import argparse
import getpass
import http.client
import importlib
import ipaddress
import json
import os
import pathlib
import re
import sys
import urllib.error
import urllib.parse
import urllib.request

SYLVANIA_ENDPOINT = "https://a1.tuyaus.com/api.json"  # the US Sylvania cloud
SYLVANIA_COUNTRY_CODE = 1
# The hub answers only after it has checked that the bulb answers with its key.
HUB_TIMEOUT = 30
# As the hub checks it: letters, digits, - and _, up to 64.
DEVICE_ID = re.compile(r"[A-Za-z0-9_-]{1,64}")
SESSION_COOKIES = ("loomyn-session", "__Host-loomyn-session")  # the hub's sign-in cookie, over HTTP and HTTPS


def bulb_argument(text: str) -> tuple[str, str]:
    """`<deviceId>=<ip>` from the command line, checked."""
    device_id, equals, ip = text.partition("=")
    if not equals or not DEVICE_ID.fullmatch(device_id):
        raise argparse.ArgumentTypeError(
            f"{text!r} isn't <deviceId>=<ip> (the id is letters, digits, - and _, as tuya-listen.ps1 shows it)")
    try:
        ipaddress.IPv4Address(ip)
    except ValueError:
        raise argparse.ArgumentTypeError(f"{text!r}: {ip!r} isn't an IPv4 address, such as 192.168.1.41") from None
    return device_id, ip


def hub_url(raw: str) -> str:
    """The hub's base URL: http:// added when no scheme is given, no trailing slash."""
    hub = raw.strip().rstrip("/")
    if hub and "://" not in hub:
        hub = "http://" + hub
    parts = urllib.parse.urlsplit(hub)
    if parts.scheme not in ("http", "https") or not parts.netloc:
        sys.exit(f"{raw!r} isn't a hub address. Give one such as http://192.168.1.10.")
    return hub


def sylvania_app_credentials(const_file: pathlib.Path) -> tuple[str, str]:
    """The Sylvania app's (public) client id and secret, from the commented lines in FlagX's const.py."""
    try:
        text = const_file.read_text(encoding="utf-8")
    except (OSError, ValueError) as error:
        sys.exit(f"Couldn't read {const_file}: {error}")
    _, found, after = text.partition("SYLVANIA")
    client_id = re.search(r'#\s*TUYA_CLIENT_ID\s*=\s*"([^"]+)"', after) if found else None
    secret = re.search(r'#\s*TUYA_SECRET_KEY\s*=\s*"([^"]+)"', after) if found else None
    if not client_id or not secret:
        sys.exit(f"Couldn't find the Sylvania client id and secret in {const_file}. "
                 "Is that FlagX at the commit you reviewed?")
    return client_id.group(1), secret.group(1)


def read_config(path: pathlib.Path) -> dict:
    """The config file, or an empty one if it doesn't exist yet."""
    if not path.exists():
        return {"bulbs": []}
    try:
        config = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as error:
        sys.exit(f"Couldn't read {path}: {error}")
    if not isinstance(config, dict) or not isinstance(config.get("bulbs"), list):
        sys.exit(f"{path} has no \"bulbs\" list.")
    return config


def write_config(path: pathlib.Path, bulbs: list[dict]) -> None:
    """One bulb per line, so the file stays easy to read."""
    lines = ",\n".join("    " + json.dumps(b, ensure_ascii=False) for b in bulbs)
    write_private(path, '{\n  "bulbs": [\n' + lines + "\n  ]\n}\n")


def write_private(path: pathlib.Path, text: str) -> None:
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


def no_answer(error: BaseException) -> str:
    """Why the hub didn't answer, in words."""
    if isinstance(error, urllib.error.URLError):
        error = error.reason if not isinstance(error.reason, str) else error
    if isinstance(error, TimeoutError):
        return "the hub didn't answer in time"
    return f"the hub didn't answer: {error}"


def hub_sign_in(hub: str) -> str:
    """Signs in to the hub with a name and password typed here (never stored or shown).

    Returns the session cookie, as `name=value`, for the requests that follow.
    """
    print(f"\nSign in to the hub at {hub} (the password is not shown or stored).")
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
        sys.exit(no_answer(error))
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


def add_to_hub(hub: str, cookie: str, bulb: dict) -> str:
    """Adds one bulb to the hub, signed in; returns what happened, in words (never the key)."""
    body = {"driver": "tuya", "id": bulb.get("id"), "address": bulb.get("ip"), "key": bulb.get("key"),
            "name": bulb.get("name")}
    try:
        request = urllib.request.Request(hub + "/api/devices", data=json.dumps(body).encode(), method="POST",
                                         headers={"Content-Type": "application/json", "Cookie": cookie})
        with urllib.request.urlopen(request, timeout=HUB_TIMEOUT) as response:
            return "added to the hub" if response.status == 201 else "already in the hub; key and address updated"
    except urllib.error.HTTPError as error:
        return f"the hub refused it: {hub_problem(error)}"
    except (OSError, http.client.HTTPException, ValueError) as error:
        return no_answer(error)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("flagx", type=pathlib.Path, help="the FlagX folder")
    parser.add_argument("config", type=pathlib.Path, help="the config file, such as config/bulbs.local.json")
    parser.add_argument("bulbs", nargs="+", type=bulb_argument, metavar="<deviceId>=<ip>")
    parser.add_argument("--hub", help="the hub's address, such as http://192.168.1.10 (or set LOOMYN_HUB)")
    args = parser.parse_args()
    raw_hub = args.hub or os.environ.get("LOOMYN_HUB", "")
    hub = hub_url(raw_hub) if raw_hub.strip() else ""
    flagx = args.flagx.resolve()
    config_path = args.config.resolve()
    wanted = dict(args.bulbs)  # device id -> IP
    config = read_config(config_path)

    sys.path.insert(0, str(flagx))
    try:
        api_module = importlib.import_module("pyscript_modules.tuya.api")
    except ImportError as error:
        sys.exit(f"Couldn't load FlagX from {flagx} ({error}). Is that its folder, with requests installed?")
    api_module.TUYA_ENDPOINT = SYLVANIA_ENDPOINT
    client_id, secret = sylvania_app_credentials(flagx / "pyscript_modules" / "tuya" / "const.py")

    print("Sign in to the Sylvania account (the password is not shown, stored or logged).")
    email = input("Email: ").strip()
    password = getpass.getpass("Password: ")
    api = api_module.TuyaAPI(email, password, client_id=client_id, tuya_key=secret,
                             country_code=SYLVANIA_COUNTRY_CODE)
    try:
        api.login()
    except Exception as error:  # noqa: BLE001 - report any sign-in failure plainly
        sys.exit(f"Sign-in failed: {type(error).__name__}. Check the email and password.")
    del password

    on_account: dict[str, tuple[str, str]] = {}
    try:
        for group in api.groups():
            for device in api.devices(group["groupId"]):
                on_account[device.id] = (device.name, device.localKey)
    except Exception as error:  # noqa: BLE001 - FlagX's errors vary; never show a response
        sys.exit(f"Listing the account's devices failed: {type(error).__name__}.")

    print("\nDevices on the account:")
    for device_id, (name, _) in on_account.items():
        print(f"  {name:<28} {device_id}{'   <- adding' if device_id in wanted else ''}")

    bulbs: list[dict] = config["bulbs"]
    known = {b.get("id"): b for b in bulbs if isinstance(b, dict)}
    added = []
    moved = []
    for device_id, ip in wanted.items():
        if device_id in known:
            entry = known[device_id]
            if entry.get("ip") != ip:
                print(f"  {device_id} is already in the config; its address changes from {entry.get('ip')} to {ip}.")
                entry["ip"] = ip
                moved.append(f"{entry.get('name', device_id)} ({ip})")
            else:
                print(f"  {device_id} is already in the config; left alone.")
        elif device_id not in on_account:
            print(f"  {device_id} isn't on this account; skipped.")
        else:
            name, key = on_account[device_id]
            known[device_id] = {"name": name, "id": device_id, "ip": ip, "key": key, "version": "3.3"}
            bulbs.append(known[device_id])
            added.append(f"{name} ({ip})")

    if added or moved:
        write_config(config_path, bulbs)
    print(f"\nAdded {len(added)}: {', '.join(added) or 'none'}. Keys went to {config_path.name}.")
    if moved:
        print(f"New addresses for {len(moved)}: {', '.join(moved)}.")
    if hub:
        cookie = hub_sign_in(hub)
        try:
            for device_id in wanted:
                if device_id in known:
                    print(f"  {known[device_id].get('name', device_id)}: {add_to_hub(hub, cookie, known[device_id])}")
        finally:
            hub_sign_out(hub, cookie)
    else:
        print("To add them to the hub, run this again with --hub http://<the hub's address>.")


if __name__ == "__main__":
    main()
