#include "api.h"

#include <OTA.h>
#include <Update.h>
#include <WDT.h>
#include <WebServer.h>
#include <WiFi.h>

#include "hl_command.h"
#include "hl_crypto.h"
#include "lamp.h"
#include "network.h"
#include "store.h"

#ifndef HL_FW_VERSION
#define HL_FW_VERSION "0.0.0"
#endif

// The chip's random number generator (Beken SDK, user_driver/BkDriverRng.c: on BK7231T, which the
// SDK calls BK7231U, it reads the TRNG register). Up to 4 bytes per call. Only extra noise for the
// session now: on the bulbs tested it read back the same bytes every time (on 0.2.1, two bulbs showed
// the same session). LibreTiny's lt_rand_bytes() is worse still: unseeded rand().
extern "C" int BkRandomNumberRead(void *inBuffer, int inByteCount);

namespace api {

namespace {

constexpr const char *kFirmwareName = "loomyn";
// An update may carry either name: the first Loomyn releases still name their images
// "home-lighting", because lamps before 0.4.0 accept only that.
bool ourFirmware(const char *name) {
    return name != nullptr && (strcmp(name, kFirmwareName) == 0 || strcmp(name, "home-lighting") == 0);
}
constexpr uint32_t kRestartDelayMs = 600;

WebServer server(80);
hl::Auth auth;
uint32_t restartAt = 0;

const char *kSignedHeaders[] = {"X-Session", "X-Counter", "X-Content-Sha256", "X-Signature"};

// ---- Responses ----

/// JSON string contents: quotes, backslashes and control characters escaped.
String escaped(const String &text) {
    String out;
    out.reserve(text.length() + 8);
    for (size_t i = 0; i < text.length(); i++) {
        const char c = text[i];
        if (c == '"' || c == '\\') {
            out += '\\';
            out += c;
        } else if (static_cast<unsigned char>(c) < 0x20) {
            char code[7];
            snprintf(code, sizeof code, "\\u%04x", static_cast<unsigned>(c));
            out += code;
        } else {
            out += c;
        }
    }
    return out;
}

void sendJson(int status, const String &body) { server.send(status, "application/json", body); }

void sendError(int status, const char *message) {
    sendJson(status, String("{\"error\":\"") + escaped(message) + "\"}");
}

void sendState() {
    char json[160];
    hl::stateJson(lamp::light(), json, sizeof json);
    sendJson(200, json);
}

void restartSoon() { restartAt = millis() + kRestartDelayMs; }

// ---- Signed requests ----

/// Checks the signature headers for `path`; on failure the refusal is already sent.
bool signedRequest(const char *path) {
    const hl::Auth::Result result =
        auth.check("POST", path, server.header("X-Session").c_str(), server.header("X-Counter").c_str(),
                   server.header("X-Content-Sha256").c_str(), server.header("X-Signature").c_str());
    if (result == hl::Auth::Result::Ok) return true;
    Serial.printf("API: refused %s: %s\r\n", path, hl::describe(result));
    sendError(result == hl::Auth::Result::NoKey ? 409 : 401, hl::describe(result));
    return false;
}

/// A signed request with a small text body: the signature, then the body against its hash.
bool signedBody(const char *path, String &body) {
    if (!signedRequest(path)) return false;
    body = server.arg("plain");
    char hash[2 * hl::kSha256Size + 1];
    hl::sha256Hex(reinterpret_cast<const uint8_t *>(body.c_str()), body.length(), hash);
    if (server.header("X-Content-Sha256") != hash) {
        sendError(400, "X-Content-Sha256 doesn't match the body (send it as text/plain)");
        return false;
    }
    return true;
}

// ---- Handlers ----

void handleInfo() {
    uint8_t mac[6];
    WiFi.macAddress(mac);
    char macText[18];
    snprintf(macText, sizeof macText, "%02x:%02x:%02x:%02x:%02x:%02x", mac[0], mac[1], mac[2], mac[3], mac[4], mac[5]);
    String json = "{";
    json += "\"firmware\":\"" + String(kFirmwareName) + "\"";
    json += ",\"version\":\"" HL_FW_VERSION "\"";
    json += ",\"name\":\"" + escaped(store::loadName()) + "\"";
    json += ",\"mac\":\"" + String(macText) + "\"";
    json += ",\"host\":\"" + network::hostName() + "\"";
    json += ",\"network\":\"" + String(network::modeName()) + "\"";
    json += ",\"address\":\"" + network::address() + "\"";
    json += ",\"signal\":" + String(network::signal());
    json += ",\"claimed\":" + String(auth.hasKey() ? "true" : "false");
    json += ",\"session\":\"" + String(auth.session()) + "\"";
    json += ",\"uptime\":" + String(millis() / 1000);
    json += ",\"restartReason\":\"" + String(lt_get_reboot_reason_name(lt_get_reboot_reason())) + "\"";
    json += "}";
    sendJson(200, json);
}

void handleStatePost() {
    String body;
    if (!signedBody("/api/state", body)) return;
    hl::Change change;
    if (const char *problem = hl::parseChange(body.c_str(), change)) {
        sendError(400, problem);
        return;
    }
    lamp::change(change, millis());
    sendState();
}

// Calibration: the four channels directly, in percent (red=50&green=9&blue=0&warm=100), until the
// next change. For tuning whites by eye; nothing is saved.
void handleChannels() {
    String body;
    if (!signedBody("/api/channels", body)) return;
    static const char *const kNames[4] = {"red", "green", "blue", "warm"};
    float values[4] = {0, 0, 0, 0};
    for (int i = 0; i < 4; i++) {
        char text[8];
        if (!hl::formField(body.c_str(), kNames[i], text, sizeof text)) continue;
        char *end = nullptr;
        const long percent = strtol(text, &end, 10);
        if (end == text || *end != '\0' || percent < 0 || percent > 100) {
            sendError(400, "red, green, blue and warm are 0 to 100");
            return;
        }
        values[i] = percent / 100.0f;
    }
    lamp::showChannels(hl::Channels{values[0], values[1], values[2], values[3]});
    sendJson(200, "{\"channels\":true}");
}

void handleWifi() {
    String body;
    if (!signedBody("/api/wifi", body)) return;
    char ssid[33];
    char password[65];
    if (!hl::formField(body.c_str(), "ssid", ssid, sizeof ssid) || ssid[0] == '\0') {
        sendError(400, "ssid is 1 to 32 characters");
        return;
    }
    if (!hl::formField(body.c_str(), "password", password, sizeof password)) password[0] = '\0';
    const size_t length = strlen(password);
    if (length != 0 && (length < 8 || length > 63)) {
        sendError(400, "password is empty (open network) or 8 to 63 characters");
        return;
    }
    if (!store::saveWifi(ssid, password)) {
        sendError(500, "couldn't save the network");
        return;
    }
    sendJson(200, "{\"restarting\":true}");
    restartSoon();
}

void handleRestart() {
    String body;
    if (!signedBody("/api/restart", body)) return;
    sendJson(200, "{\"restarting\":true}");
    restartSoon();
}

// First setup over the lamp's own network: trust on first use. Refused once the lamp has a key;
// five quick power cycles return it to setup mode.
void handleSetup() {
    if (auth.hasKey()) {
        sendError(409, "already set up (reset with five quick power cycles)");
        return;
    }
    const String ssid = server.arg("ssid");
    const String password = server.arg("password");
    const String keyHex = server.arg("key");
    const String name = server.arg("name");
    uint8_t key[hl::kKeySize];
    if (ssid.length() == 0 || ssid.length() > 32) return sendError(400, "ssid is 1 to 32 characters");
    if (password.length() != 0 && (password.length() < 8 || password.length() > 63))
        return sendError(400, "password is empty (open network) or 8 to 63 characters");
    if (!hl::fromHex(keyHex.c_str(), key, sizeof key)) return sendError(400, "key is 64 hex digits");
    if (name.length() > 40) return sendError(400, "name is at most 40 characters");

    if (!store::saveWifi(ssid, password) || !store::saveName(name) || !store::saveKey(key)) {
        store::forgetSetup();
        return sendError(500, "couldn't save the setup");
    }
    volatile uint8_t *wipe = key;
    for (size_t i = 0; i < sizeof key; i++) wipe[i] = 0;
    Serial.printf("API: set up as \"%s\" for %s; restarting\r\n", name.c_str(), ssid.c_str());
    sendJson(200, "{\"restarting\":true}");
    restartSoon();
}

// ---- Updates ----
// The image streams into the "download" partition as it arrives; the bootloader installs it at the
// next restart. The headers are checked before anything is written; at the end the image must match
// the signed hash and name our firmware, or the download partition's header is erased so the
// bootloader ignores it.

// The image's last byte is held back until the whole image has been checked: the BK72xx bootloader
// installs any complete image it finds in the download partition, so a complete but unverified one
// must never be there, even for the moment before it would be erased (the same as ESPHome's backend).
struct Upload {
    bool active = false;   // writing into the download partition
    bool done = false;     // a verified image is waiting for the restart
    int status = 0;        // the refusal's HTTP status, 0 while fine
    String message;        // why it was refused
    String version;        // the new firmware's version
    hl::Sha256 hash;
    bool holding = false;  // `held` is the latest byte, not written yet
    uint8_t held = 0;
};
Upload upload;

void failUpload(int status, const String &why) {
    if (upload.status != 0) return;
    upload.status = status;
    upload.message = why;
    if (upload.active) {
        if (Update.isRunning()) Update.end(true);
        OTA.switchImage(true);  // erase the partial or refused image's header
        upload.active = false;
    }
    Serial.printf("Update: failed: %s\r\n", why.c_str());
}

void receiveUpdate() {
    HTTPUpload &part = server.upload();
    WDT.feed();
    switch (part.status) {
        case UPLOAD_FILE_START: {
            upload = Upload{};
            const hl::Auth::Result result = auth.check(
                "POST", "/api/update", server.header("X-Session").c_str(), server.header("X-Counter").c_str(),
                server.header("X-Content-Sha256").c_str(), server.header("X-Signature").c_str());
            if (result != hl::Auth::Result::Ok) {
                // Nothing written yet, so nothing to erase.
                failUpload(result == hl::Auth::Result::NoKey ? 409 : 401, hl::describe(result));
                return;
            }
            if (!Update.begin(UPDATE_SIZE_UNKNOWN)) {
                failUpload(500, String("couldn't start: ") + Update.errorString());
                return;
            }
            upload.active = true;
            Serial.println("Update: receiving");
            return;
        }
        case UPLOAD_FILE_WRITE: {
            if (!upload.active || part.currentSize == 0) return;
            const size_t length = part.currentSize;
            upload.hash.update(part.buf, length);
            // Write the byte held from before and all of this piece but its last byte.
            if (upload.holding && Update.write(&upload.held, 1) != 1)
                return failUpload(400, String("not a valid image: ") + Update.errorString());
            if (length > 1 && Update.write(part.buf, length - 1) != length - 1)
                return failUpload(400, String("not a valid image: ") + Update.errorString());
            upload.held = part.buf[length - 1];
            upload.holding = true;
            return;
        }
        case UPLOAD_FILE_END: {
            if (!upload.active) return;
            uint8_t digest[hl::kSha256Size];
            upload.hash.finish(digest);
            char hex[2 * hl::kSha256Size + 1];
            hl::toHex(digest, sizeof digest, hex);
            if (server.header("X-Content-Sha256") != hex)
                return failUpload(400, "image doesn't match X-Content-Sha256");
            const char *name = Update.getFirmwareName();
            if (!ourFirmware(name))
                return failUpload(400, String("not our firmware: ") + (name ? name : "unnamed"));
            const char *version = Update.getFirmwareVersion();
            upload.version = version ? version : "";
            // Verified: now the last byte completes the image.
            if (!upload.holding || Update.write(&upload.held, 1) != 1)
                return failUpload(400, String("not a valid image: ") + Update.errorString());
            upload.holding = false;
            if (!Update.end()) return failUpload(500, String("couldn't finish: ") + Update.errorString());
            upload.active = false;
            upload.done = true;
            Serial.printf("Update: version %s ready\r\n", upload.version.c_str());
            return;
        }
        case UPLOAD_FILE_ABORTED:
            failUpload(400, "upload aborted");
            return;
    }
}

void finishUpdate() {
    if (upload.status == 0 && !upload.done) failUpload(400, "no image received (send it as multipart form data)");
    if (upload.status != 0) {
        sendError(upload.status, upload.message.c_str());
        return;
    }
    sendJson(200, String("{\"installed\":\"") + escaped(upload.version) + "\",\"restarting\":true}");
    restartSoon();
}

// A session this lamp has never used: the seed kept in flash, hashed on with the MAC and the chip's
// noise (hl::nextSessionSeed), and saved before it's used.
void newSession() {
    uint8_t seed[hl::kSeedSize] = {0};
    store::loadSeed(seed);  // all zeros on the first boot of this firmware
    uint8_t mac[6];
    WiFi.macAddress(mac);
    uint8_t noise[36];
    for (size_t i = 0; i < 32; i += 4) BkRandomNumberRead(noise + i, 4);
    const uint32_t now = micros();
    memcpy(noise + 32, &now, sizeof now);
    uint8_t next[hl::kSeedSize];
    hl::nextSessionSeed(seed, mac, noise, sizeof noise, next);
    if (!store::saveSeed(next)) Serial.println("API: couldn't save the session seed; the next boot may repeat this session");
    static_assert(hl::kSeedSize >= hl::kSessionBytes, "the session is the start of the seed");
    auth.newSession(next);
}

}  // namespace

void begin(const uint8_t *key) {
    newSession();
    if (key != nullptr) auth.setKey(key);

    server.collectHeaders(kSignedHeaders, sizeof kSignedHeaders / sizeof kSignedHeaders[0]);
    server.on("/api/info", HTTP_GET, handleInfo);
    server.on("/api/state", HTTP_GET, sendState);
    server.on("/api/state", HTTP_POST, handleStatePost);
    server.on("/api/channels", HTTP_POST, handleChannels);
    server.on("/api/wifi", HTTP_POST, handleWifi);
    server.on("/api/restart", HTTP_POST, handleRestart);
    server.on("/api/setup", HTTP_POST, handleSetup);
    server.on("/api/update", HTTP_POST, finishUpdate, receiveUpdate);
    server.onNotFound([]() { sendError(404, "no such endpoint"); });
    server.begin();
    Serial.printf("API: listening on port 80, session %s, %s\r\n", auth.session(),
                  auth.hasKey() ? "signed requests only" : "setup mode");
}

void loop(uint32_t now) {
    server.handleClient();
    if (restartAt != 0 && static_cast<int32_t>(now - restartAt) >= 0) {
        lamp::saveNow(now);
        Serial.println("Restarting");
        delay(50);
        lt_reboot();
    }
}

bool updating() { return upload.active; }

}  // namespace api
