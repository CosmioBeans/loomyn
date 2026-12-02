#pragma once
// What the lamp keeps across power cuts, in FlashDB on the "kvs" flash partition (32 KB, wear
// levelled). Never touches the RF "calibration" partition.

#include <Arduino.h>

#include "hl_auth.h"
#include "hl_light.h"

namespace store {

bool begin();

bool loadKey(uint8_t key[hl::kKeySize]);
bool saveKey(const uint8_t key[hl::kKeySize]);

/// WiFi network and password; false if none saved.
bool loadWifi(String &ssid, String &password);
bool saveWifi(const String &ssid, const String &password);

String loadName();
bool saveName(const String &name);

bool loadLight(hl::Light &light);
bool saveLight(const hl::Light &light);

uint8_t loadPowerCycles();
bool savePowerCycles(uint8_t count);

/// The session seed, moved on at every boot (hl::nextSessionSeed). Kept by forgetSetup.
bool loadSeed(uint8_t seed[hl::kSeedSize]);
bool saveSeed(const uint8_t seed[hl::kSeedSize]);

/// Back to setup mode: key, WiFi and name go; the light stays.
bool forgetSetup();

}  // namespace store
