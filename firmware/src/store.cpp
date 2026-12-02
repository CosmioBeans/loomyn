#include "store.h"

#include <flashdb.h>

namespace store {

namespace {

fdb_kvdb db;
bool ready = false;

// The saved light, with a version so a future layout can be told apart.
struct SavedLight {
    uint8_t version;
    uint8_t power;
    uint8_t mode;
    uint8_t brightness;
    uint16_t kelvin;
    uint16_t hue;
    uint8_t saturation;
    uint8_t reserved[3];
};
constexpr uint8_t kLightVersion = 1;

/// True when `key` already holds exactly these bytes. The copy read back may be a key, so it's wiped.
bool holds(const char *key, const void *data, size_t length) {
    uint8_t current[128];
    if (length == 0 || length > sizeof current) return false;
    fdb_blob blob;
    const size_t read = fdb_kv_get_blob(&db, key, fdb_blob_make(&blob, current, sizeof current));
    const bool same = read == length && blob.saved.len == length && memcmp(current, data, length) == 0;
    hl::wipe(current, sizeof current);
    return same;
}

bool setBlob(const char *key, const void *data, size_t length) {
    if (!ready) return false;
    if (holds(key, data, length)) return true;  // unchanged: spare the flash a write
    fdb_blob blob;
    return fdb_kv_set_blob(&db, key, fdb_blob_make(&blob, data, length)) == FDB_NO_ERR;
}

size_t getBlob(const char *key, void *data, size_t length) {
    if (!ready) return 0;
    fdb_blob blob;
    return fdb_kv_get_blob(&db, key, fdb_blob_make(&blob, data, length));
}

bool setString(const char *key, const String &value) { return setBlob(key, value.c_str(), value.length()); }

bool getString(const char *key, String &out, size_t maxLength) {
    char buffer[129];
    if (maxLength > sizeof buffer - 1) maxLength = sizeof buffer - 1;
    const size_t length = getBlob(key, buffer, maxLength);
    if (length == 0) return false;
    buffer[length] = '\0';
    out = buffer;
    return true;
}

}  // namespace

bool begin() {
    // Formats the partition on first use (e.g. after the stock firmware).
    ready = fdb_kvdb_init(&db, "lamp", "kvs", nullptr, nullptr) == FDB_NO_ERR;
    return ready;
}

bool loadKey(uint8_t key[hl::kKeySize]) { return getBlob("key", key, hl::kKeySize) == hl::kKeySize; }

bool saveKey(const uint8_t key[hl::kKeySize]) { return setBlob("key", key, hl::kKeySize); }

bool loadWifi(String &ssid, String &password) {
    if (!getString("ssid", ssid, 32)) return false;
    if (!getString("pass", password, 64)) password = "";
    return true;
}

bool saveWifi(const String &ssid, const String &password) {
    if (!setString("ssid", ssid)) return false;
    if (password.length() == 0) {
        fdb_kv_del(&db, "pass");
        return true;
    }
    return setString("pass", password);
}

String loadName() {
    String name;
    return getString("name", name, 40) ? name : String();
}

bool saveName(const String &name) { return setString("name", name); }

bool loadLight(hl::Light &light) {
    SavedLight saved{};
    if (getBlob("light", &saved, sizeof saved) != sizeof saved || saved.version != kLightVersion) return false;
    light.power = saved.power != 0;
    light.mode = saved.mode == 1 ? hl::Mode::Color : hl::Mode::White;
    light.brightness = saved.brightness < 1 ? 1 : (saved.brightness > 100 ? 100 : saved.brightness);
    light.kelvin = saved.kelvin < hl::kKelvinMin ? hl::kKelvinMin
                                                 : (saved.kelvin > hl::kKelvinMax ? hl::kKelvinMax : saved.kelvin);
    light.hue = saved.hue % 360;
    light.saturation = saved.saturation > 100 ? 100 : saved.saturation;
    return true;
}

bool saveLight(const hl::Light &light) {
    SavedLight saved{};
    saved.version = kLightVersion;
    saved.power = light.power ? 1 : 0;
    saved.mode = light.mode == hl::Mode::Color ? 1 : 0;
    saved.brightness = light.brightness;
    saved.kelvin = light.kelvin;
    saved.hue = light.hue;
    saved.saturation = light.saturation;
    return setBlob("light", &saved, sizeof saved);
}

uint8_t loadPowerCycles() {
    uint8_t count = 0;
    return getBlob("cycles", &count, 1) == 1 ? count : 0;
}

bool savePowerCycles(uint8_t count) { return setBlob("cycles", &count, 1); }

bool loadSeed(uint8_t seed[hl::kSeedSize]) { return getBlob("seed", seed, hl::kSeedSize) == hl::kSeedSize; }

bool saveSeed(const uint8_t seed[hl::kSeedSize]) { return setBlob("seed", seed, hl::kSeedSize); }

bool forgetSetup() {
    if (!ready) return false;
    fdb_kv_del(&db, "key");
    fdb_kv_del(&db, "ssid");
    fdb_kv_del(&db, "pass");
    fdb_kv_del(&db, "name");
    return true;
}

}  // namespace store
