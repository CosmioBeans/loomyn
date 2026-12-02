#!/usr/bin/env python3
"""
Fetch the local keys of new stock (Tuya) bulbs from the Sylvania cloud and add them to
config/bulbs.local.json, without ever printing a key (docs/guide/stock-bulbs.md).

It uses FlagX/ha-ledvance-tuya-resync-localkey (MIT), downloaded at a pinned commit and reviewed:
pass its folder. That code only signs in and lists devices here; nothing else is called.

    <venv>\\Scripts\\python.exe -I tools\\tuya\\fetch-keys.py <flagx-folder> config\\bulbs.local.json \\
        <deviceId>=<ip> [<deviceId>=<ip> ...]

The account owner types the Sylvania email and password; they are not stored, logged or printed.
Bulbs already in the config are left alone. Afterwards, restart the hub: it adds each new bulb as
a lamp.
"""

import getpass
import importlib
import json
import pathlib
import re
import sys

SYLVANIA_ENDPOINT = "https://a1.tuyaus.com/api.json"  # the US Sylvania cloud
SYLVANIA_COUNTRY_CODE = 1


def sylvania_app_credentials(const_file: pathlib.Path) -> tuple[str, str]:
    """The Sylvania app's (public) client id and secret, from the commented lines in FlagX's const.py."""
    text = const_file.read_text(encoding="utf-8").split("SYLVANIA", 1)[1]
    client_id = re.search(r'#\s*TUYA_CLIENT_ID\s*=\s*"([^"]+)"', text)
    secret = re.search(r'#\s*TUYA_SECRET_KEY\s*=\s*"([^"]+)"', text)
    if not client_id or not secret:
        sys.exit("Couldn't find the Sylvania client id and secret in const.py.")
    return client_id.group(1), secret.group(1)


def write_config(path: pathlib.Path, bulbs: list[dict]) -> None:
    """One bulb per line, so the file stays easy to read; written to a temp file, then swapped in."""
    lines = ",\n".join("    " + json.dumps(b, ensure_ascii=False) for b in bulbs)
    path.parent.mkdir(parents=True, exist_ok=True)
    temp = path.with_suffix(".tmp")
    temp.write_text('{\n  "bulbs": [\n' + lines + "\n  ]\n}\n", encoding="utf-8")
    temp.replace(path)


def main() -> None:
    if len(sys.argv) < 4:
        sys.exit(__doc__)
    flagx = pathlib.Path(sys.argv[1]).resolve()
    config_path = pathlib.Path(sys.argv[2]).resolve()
    wanted = dict(arg.split("=", 1) for arg in sys.argv[3:])  # device id -> IP

    sys.path.insert(0, str(flagx))
    api_module = importlib.import_module("pyscript_modules.tuya.api")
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
    for group in api.groups():
        for device in api.devices(group["groupId"]):
            on_account[device.id] = (device.name, device.localKey)

    print("\nDevices on the account:")
    for device_id, (name, _) in on_account.items():
        print(f"  {name:<28} {device_id}{'   <- adding' if device_id in wanted else ''}")

    config = json.loads(config_path.read_text(encoding="utf-8")) if config_path.exists() else {"bulbs": []}
    bulbs: list[dict] = config["bulbs"]
    known = {b["id"] for b in bulbs}
    added = []
    for device_id, ip in wanted.items():
        if device_id in known:
            print(f"  {device_id} is already in the config; left alone.")
        elif device_id not in on_account:
            print(f"  {device_id} isn't on this account; skipped.")
        else:
            name, key = on_account[device_id]
            bulbs.append({"name": name, "id": device_id, "ip": ip, "key": key, "version": "3.3"})
            added.append(f"{name} ({ip})")

    if added:
        write_config(config_path, bulbs)
    print(f"\nAdded {len(added)}: {', '.join(added) or 'none'}. Keys went to {config_path.name} only.")
    input("Press Enter to close.")


if __name__ == "__main__":
    main()
