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
   sending anything, and never prints it.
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
python -I tools/firmware/lamp.py adopt "Desk lamp" 192.168.1.40
```

This adds the lamp to `config/bulbs.local.json` (the hub's bulb list) with its key. If a bulb of that
name is already in the list on the stock firmware, it's moved over to Loomyn's driver and keeps its
id, so its room and scenes stay.

Then give the hub the new list and restart it:

```bash
scp config/bulbs.local.json you@hub:/tmp/bulbs.json
ssh you@hub 'sudo install -o root -g loomyn -m 0640 /tmp/bulbs.json /etc/loomyn/bulbs.json && rm /tmp/bulbs.json && sudo systemctl restart loomyn'
```

The lamp appears in the dashboard under "Not in a room". Use **Edit** to put it in a room and **Blink**
to check which bulb it is.

## Resetting a lamp

Switch the lamp off and on **five times quickly** (each time on for under 4 seconds). It blinks three
times and returns to setup mode: its WiFi, key and name are forgotten (the light is kept), and it opens
`loomyn-xxxx` again. Set it up again from step 1; `adopt` then updates its key in the hub's list.

If a lamp loses your WiFi for 5 minutes (a new router, a changed password), it opens `loomyn-xxxx` as
well while it keeps trying. On that network it still accepts only signed requests.
