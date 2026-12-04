# Adding lamps

A freshly flashed lamp waits on its own open network, `loomyn-xxxx`, until it's given your WiFi and a
key. Then the hub needs to know about it. Both steps use `tools/firmware/lamp.py` (Python 3.10 or
later, standard library only) from a computer with WiFi and a copy of this repository.

## 1. Set the lamp up

1. Join the lamp's network, `loomyn-xxxx`, from your computer. If the computer is also on a wired
   connection, it stays online.
2. Run setup, giving the lamp a name:

   ```bash
   python -I tools/firmware/lamp.py setup "Desk lamp"
   ```

   It asks for your WiFi's name and password (the password isn't shown). The bulbs use **2.4 GHz**
   WiFi only. It makes the lamp a random 32-byte key, saves it in `config/lamps.local.json` before
   sending it to the lamp, and never prints it.
3. The lamp restarts onto your WiFi (about 20 seconds); its own network disappears. Switch your
   computer back to your usual network.

Keep `config/lamps.local.json` safe: it holds the keys that every change to your lamps is signed
with. To keep it outside the repository, set `LOOMYN_CONFIG_DIR` to another folder.

## 2. Find its address

Look the lamp up in your router's client list (it calls itself `loomyn-xxxx`) and **reserve that
address** for it, so it never changes. Check it answers:

```bash
python -I tools/firmware/lamp.py info 192.168.1.40
```

## 3. Add it to the hub

```bash
python -I tools/firmware/lamp.py adopt "Desk lamp" 192.168.1.40 --hub http://<the hub's address>
```

This sends the hub the lamp's address and key (from `config/lamps.local.json`). The hub checks that
the lamp answers and takes the key, keeps both in its state folder, and adds the lamp straight away:
no restart. (Set `LOOMYN_HUB` to the hub's address to leave out `--hub`.) Adding a lamp needs your hub
account: `adopt` asks for its name and password (not shown or stored) and signs out when it's done.

If the hub already knows the lamp (the same MAC address: say, you reset it and set it up again), it
gets the new key and keeps its name, room and scenes. So does a bulb the hub had on its stock firmware
at the same address.

The lamp appears in the dashboard under "Not in a room". Use **Edit** to put it in a room and **Blink**
to check which bulb it is.

## Resetting a lamp

Switch the lamp off and on at the wall **five times in a row**, leaving it on each time for between
half a second and 4 seconds. On the fifth, it blinks three times and returns to setup mode: its WiFi,
key and name are forgotten (the light is kept), and it opens `loomyn-xxxx` again. Set it up again from
step 1; `adopt` then gives the hub its new key.

A power-up shorter than half a second doesn't count, so a flickering supply can't reset the lamp.
Leaving it on for 4 seconds, or any restart that isn't from the wall (an update, a restart from the
hub, a crash), starts the count over.

## Changing a lamp's address, or removing it

The hub's device API does both, for someone signed in. Sign in with curl, which keeps the session in a
cookie file: type the line with your name and password, then press Ctrl+D (Ctrl+Z and Enter on
Windows), so the password stays out of your shell's history.

```bash
curl -c hub.cookie -H 'Content-Type: application/json' -d @- http://<hub>/api/session
{"name": "Alex", "password": "your password"}
```

```bash
curl -b hub.cookie http://<hub>/api/devices
curl -b hub.cookie -X PATCH http://<hub>/api/devices/<id> -H 'Content-Type: application/json' -d '{"address": "192.168.1.41"}'
curl -b hub.cookie -X DELETE http://<hub>/api/devices/<id>
curl -b hub.cookie -X DELETE http://<hub>/api/session && rm hub.cookie
```

The first lists the ids, addresses and MAC addresses (never the keys); the last signs out. An address
must be on your home network: a private IP address, or a name ending in `.local`, `.lan`,
`.home.arpa` or `.internal`. Removing a lamp also takes it out of its room, zones and scenes. It keeps
its key until you reset it.

If a lamp loses your WiFi for 5 minutes (a new router, a changed password), it opens `loomyn-xxxx` as
well while it keeps trying. On that network it still accepts only signed requests. To move it to a
new network, reset it and set it up again.
