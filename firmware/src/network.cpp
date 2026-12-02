#include "network.h"

#include <WiFi.h>
#include <mDNS.h>

namespace network {

namespace {

enum class Mode : uint8_t { Setup, Joining, Online, Fallback };

constexpr uint32_t kFallbackAfterMs = 5UL * 60UL * 1000UL;  // offline this long: open its own network
constexpr uint32_t kCloseFallbackAfterMs = 60UL * 1000UL;   // back online this long: close it

Mode current = Mode::Setup;
String host;
const char *firmwareVersion = "";
bool announced = false;
uint32_t offlineSince = 0;
uint32_t onlineSince = 0;
bool fallbackOpen = false;

void openOwnNetwork() {
    WiFi.softAP(host.c_str());  // open: every change still needs the lamp's key
    Serial.printf("WiFi: own network %s open at ", host.c_str());
    Serial.println(WiFi.softAPIP());
}

void announce() {
    if (announced) return;
    if (!MDNS.begin(host.c_str())) {
        Serial.println("mDNS: failed to start");
        return;
    }
    MDNS.addService("loomyn", "tcp", 80);
    MDNS.addServiceTxt("loomyn", "tcp", "version", firmwareVersion);
    announced = true;
}

}  // namespace

void begin(const String &ssid, const String &password, const char *version) {
    firmwareVersion = version;
    uint8_t mac[6];
    WiFi.macAddress(mac);
    char suffix[5];
    snprintf(suffix, sizeof suffix, "%02x%02x", mac[4], mac[5]);
    host = String("loomyn-") + suffix;

    if (ssid.length() == 0) {
        current = Mode::Setup;
        WiFi.mode(WIFI_AP);
        openOwnNetwork();
        return;
    }

    current = Mode::Joining;
    WiFi.mode(WIFI_STA);
    WiFi.setHostname(host.c_str());
    WiFi.setAutoReconnect(true);
    WiFi.begin(ssid.c_str(), password.length() > 0 ? password.c_str() : nullptr);
    offlineSince = millis();
    Serial.printf("WiFi: joining %s\r\n", ssid.c_str());
}

void loop(uint32_t now) {
    if (current == Mode::Setup) return;

    const bool connected = WiFi.status() == WL_CONNECTED;
    if (connected) {
        if (current == Mode::Joining || current == Mode::Fallback) {
            if (onlineSince == 0) {
                onlineSince = now == 0 ? 1 : now;
                Serial.print("WiFi: online at ");
                Serial.println(WiFi.localIP());
                announce();
            }
            if (!fallbackOpen) {
                current = Mode::Online;
            } else if (now - onlineSince >= kCloseFallbackAfterMs) {
                WiFi.softAPdisconnect(false);
                WiFi.mode(WIFI_STA);
                fallbackOpen = false;
                current = Mode::Online;
                Serial.println("WiFi: own network closed");
            }
        }
        offlineSince = 0;
        return;
    }

    // Not connected.
    onlineSince = 0;
    if (current == Mode::Online) {
        current = Mode::Joining;
        Serial.println("WiFi: lost the network, retrying");
    }
    if (offlineSince == 0) offlineSince = now == 0 ? 1 : now;
    if (!fallbackOpen && now - offlineSince >= kFallbackAfterMs) {
        WiFi.mode(WIFI_AP_STA);
        openOwnNetwork();
        fallbackOpen = true;
        current = Mode::Fallback;
    }
}

const char *modeName() {
    switch (current) {
        case Mode::Setup: return "setup";
        case Mode::Joining: return "joining";
        case Mode::Online: return "online";
        case Mode::Fallback: return "fallback";
    }
    return "unknown";
}

const String &hostName() { return host; }

String address() {
    // LibreTiny's IPAddress has no toString().
    const IPAddress ip = WiFi.status() == WL_CONNECTED ? WiFi.localIP() : WiFi.softAPIP();
    char text[16];
    snprintf(text, sizeof text, "%u.%u.%u.%u", ip[0], ip[1], ip[2], ip[3]);
    return String(text);
}

int signal() { return WiFi.status() == WL_CONNECTED ? WiFi.RSSI() : 0; }

}  // namespace network
