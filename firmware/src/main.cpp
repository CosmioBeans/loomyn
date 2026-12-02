// Loomyn bulb firmware.
//
// At power-up from the wall switch the lamp comes on with the light it had (a wall switch should
// give light); after any other restart it comes back as it was, on or off. It joins the home WiFi
// and answers the hub on port 80. A new lamp, or one reset by five quick power cycles, opens its
// own network for setup instead.

#include <Arduino.h>
#include <WDT.h>

#include "api.h"
#include "hl_persist.h"
#include "lamp.h"
#include "leds.h"
#include "network.h"
#include "store.h"

#ifndef HL_FW_VERSION
#define HL_FW_VERSION "0.0.0"
#endif

namespace {

constexpr uint32_t kWatchdogMs = 10000;
hl::PowerCycles cycles(0, false);

/// Moves the five-flick count on and stores it when it changes. True when it resets the lamp.
bool checkPowerCycles(uint32_t now) {
    const bool reset = cycles.update(now);
    if (reset) {
        Serial.println("Reset: five quick power cycles; back to setup mode");
        store::forgetSetup();
    }
    if (cycles.unsaved()) {
        store::savePowerCycles(cycles.count());
        cycles.saved();  // also when the write failed: don't retry every loop
    }
    return reset;
}

}  // namespace

void setup() {
    Serial.begin(115200);
    Serial.println();
    Serial.println("Loomyn firmware v" HL_FW_VERSION);

    leds::begin();
    if (!store::begin()) Serial.println("Store: flash storage failed; nothing will be remembered");

    // Restarts that can't come from a wall switch (watchdog, crash, a firmware restart) keep the
    // light's power as it was and clear the five-flick count, so a crash loop can never wipe the
    // lamp's setup.
    const lt_reboot_reason_t reason = lt_get_reboot_reason();
    const bool fromWall = reason != REBOOT_REASON_WATCHDOG && reason != REBOOT_REASON_CRASH &&
                          reason != REBOOT_REASON_SOFTWARE;

    hl::Light saved;
    store::loadLight(saved);
    lamp::begin(hl::lightAtBoot(saved, fromWall), saved, millis());

    // A power-up counts once the lamp has been on for 0.5 s: wait for that before the setup is used,
    // so the fifth one resets the lamp before it joins the network.
    cycles = hl::PowerCycles(store::loadPowerCycles(), fromWall);
    if (fromWall) {
        while (millis() < hl::PowerCycles::kCountAfterMs) {
            lamp::loop(millis());
            delay(5);
        }
    }
    const bool reset = checkPowerCycles(millis());
    Serial.printf("Start: %s, quick power-ups %u\r\n", lt_get_reboot_reason_name(reason),
                  static_cast<unsigned>(cycles.count()));
    if (reset) lamp::acknowledge();

    uint8_t key[hl::kKeySize];
    const hl::WipeOnExit wipeKey(key, sizeof key);
    const bool claimed = store::loadKey(key);
    String ssid;
    String password;
    const bool hasNetwork = store::loadWifi(ssid, password);
    if (!claimed || !hasNetwork) ssid = "";  // setup mode

    network::begin(ssid, password, HL_FW_VERSION);
    api::begin(claimed ? key : nullptr);

    WDT.enable(kWatchdogMs);
}

void loop() {
    const uint32_t now = millis();
    WDT.feed();

    checkPowerCycles(now);  // clears the count once this power-up has lasted 4 s
    network::loop(now);
    api::loop(now);
    lamp::loop(now);
    delay(2);  // let the WiFi stack run
}
