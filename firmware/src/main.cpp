// Loomyn bulb firmware.
//
// NOT FLASHED TO ANY BULB YET. Before the first bulb: the tests in test/ must pass on the PC, the
// image must have been updated over the air on a bench (an unpowered-mains test board or a bulb
// opened for serial), and the stock flash must be backed up.
//
// At power-up the lamp comes on with the light it had (a wall switch should give light), joins the
// home WiFi and answers the hub on port 80. A new lamp, or one reset by five quick power cycles,
// opens its own network for setup instead.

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
bool cyclesCleared = false;

}  // namespace

void setup() {
    Serial.begin(115200);
    Serial.println();
    Serial.println("Loomyn firmware v" HL_FW_VERSION);

    leds::begin();
    if (!store::begin()) Serial.println("Store: flash storage failed; nothing will be remembered");

    // A quick off-on at the wall switch counts; five in a row resets the lamp to setup mode. Restarts
    // that can't come from a wall switch (watchdog, crash, our own restart) don't count and start the
    // count again, so a crash loop can never wipe the lamp's setup.
    const lt_reboot_reason_t reason = lt_get_reboot_reason();
    const bool fromWall = reason != REBOOT_REASON_WATCHDOG && reason != REBOOT_REASON_CRASH &&
                          reason != REBOOT_REASON_SOFTWARE;
    const uint8_t cycles = fromWall ? hl::PowerCycles::onBoot(store::loadPowerCycles()) : 0;
    store::savePowerCycles(cycles);
    const bool reset = hl::PowerCycles::resetNow(cycles);
    Serial.printf("Start: %s, quick power-ups %u\r\n", lt_get_reboot_reason_name(reason), static_cast<unsigned>(cycles));

    hl::Light light;
    store::loadLight(light);
    light.power = true;  // power-up means on
    lamp::begin(light, millis());

    if (reset) {
        Serial.println("Reset: five quick power cycles; back to setup mode");
        store::forgetSetup();
        store::savePowerCycles(0);
        cyclesCleared = true;
        lamp::acknowledge();
    }

    uint8_t key[hl::kKeySize];
    const bool claimed = store::loadKey(key);
    String ssid;
    String password;
    const bool hasNetwork = store::loadWifi(ssid, password);
    if (!claimed || !hasNetwork) ssid = "";  // setup mode

    network::begin(ssid, password, HL_FW_VERSION);
    api::begin(claimed ? key : nullptr);
    for (size_t i = 0; i < sizeof key; i++) key[i] = 0;

    WDT.enable(kWatchdogMs);
}

void loop() {
    const uint32_t now = millis();
    WDT.feed();

    if (!cyclesCleared && hl::PowerCycles::settled(now)) {
        store::savePowerCycles(0);  // this power-up wasn't a quick flick
        cyclesCleared = true;
    }

    network::loop(now);
    api::loop(now);
    lamp::loop(now);
    delay(2);  // let the WiFi stack run
}
