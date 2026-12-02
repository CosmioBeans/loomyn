#include "lamp.h"

#include "calibration.h"
#include "hl_fade.h"
#include "hl_persist.h"
#include "leds.h"
#include "store.h"

namespace lamp {

namespace {

constexpr uint32_t kBootFadeMs = 300;
constexpr uint32_t kPowerFadeMs = 400;
constexpr uint32_t kChangeFadeMs = 250;

hl::Light current;
hl::Light stored;  // what's in flash, so an unchanged light isn't written again
hl::Fader fader;
hl::SaveSchedule saves;
bool direct = false;   // showChannels: calibration mixes, until the next change
hl::Channels directDuty;

void show(uint32_t now) { leds::write(direct ? directDuty : hl::output(fader.at(now), CALIBRATION)); }

}  // namespace

void begin(const hl::Light &light, const hl::Light &saved, uint32_t now) {
    current = light;
    stored = saved;
    if (current != stored) saves.changed(now);
    hl::Drive dark = hl::driveFor(light, CALIBRATION);
    dark.brightness = 0;
    fader.jump(dark);
    fader.start(hl::driveFor(light, CALIBRATION), kBootFadeMs, now);
    show(now);
}

void loop(uint32_t now) {
    fader.settle(now);
    show(now);
    if (saves.due(now)) saveNow(now);
}

const hl::Light &light() { return current; }

void change(const hl::Change &change, uint32_t now) {
    const hl::Light next = hl::applied(current, change);
    uint32_t fade = change.hasFade ? change.fadeMs : (next.power != current.power ? kPowerFadeMs : kChangeFadeMs);
    current = next;
    direct = false;
    fader.start(hl::driveFor(current, CALIBRATION), fade, now);
    saves.changed(now);
    show(now);
}

void showChannels(const hl::Channels &mix) {
    hl::Drive full;
    full.mix = mix;
    full.brightness = 1;
    directDuty = hl::output(full, CALIBRATION);  // clamps each channel and applies the stock caps
    direct = true;
    leds::write(directDuty);
}

void acknowledge() {
    const hl::Channels off{};
    const hl::Channels on = hl::output(hl::driveFor(current, CALIBRATION), CALIBRATION);
    for (int i = 0; i < 3; i++) {
        leds::write(off);
        delay(250);
        leds::write(on);
        delay(250);
    }
}

void saveNow(uint32_t now) {
    if (!saves.pending()) return;
    if (current == stored) {
        saves.saved(now);  // changed and changed back: nothing to write
        return;
    }
    if (store::saveLight(current)) {
        stored = current;
        saves.saved(now);
    } else {
        Serial.println("Store: couldn't save the light");
        saves.saved(now);  // don't retry every loop; the next change tries again
    }
}

}  // namespace lamp
