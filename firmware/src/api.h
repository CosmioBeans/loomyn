#pragma once
// The lamp's HTTP API on port 80.
//
//   GET  /api/info     who and what it is, its session, its network        open
//   GET  /api/state    the light                                           open
//   POST /api/state    change the light (form body sent as text/plain)     signed
//   POST /api/wifi     a new home network (ssid, password)                 signed
//   POST /api/restart                                                      signed
//   POST /api/update   a new firmware image (multipart, UF2)               signed
//   POST /api/setup    first setup: ssid, password, key, name              only before it has a key

#include <Arduino.h>

#include "hl_auth.h"

namespace api {

/// `key` null: setup mode (no key yet).
void begin(const uint8_t *key);
void loop(uint32_t now);

/// True while an update is being received (the light keeps still meanwhile).
bool updating();

}  // namespace api
