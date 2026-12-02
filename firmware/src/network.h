#pragma once
// WiFi for the lamp.
//
//   Setup     no key or no network saved: the lamp opens its own network "loomyn-xxxx"
//             (open) so the setup tool can give it the home WiFi and its key.
//   Joining   connecting to the home WiFi.
//   Online    on the home WiFi; announced over mDNS as _loomyn._tcp.
//   Fallback  saved network unreachable for 5 minutes: the lamp also opens "loomyn-xxxx" so
//             it can be reached (signed requests only) while it keeps trying the home WiFi.

#include <Arduino.h>

namespace network {

enum class Mode : uint8_t { Setup, Joining, Online, Fallback };

/// `ssid` empty: setup mode.
void begin(const String &ssid, const String &password, const char *version);
void loop(uint32_t now);

Mode mode();
const char *modeName();
/// "loomyn-xxxx": the lamp's own network and its mDNS host name.
const String &hostName();
String address();
int signal();

}  // namespace network
