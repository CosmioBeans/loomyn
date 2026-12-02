// Tests for the firmware's hardware-free logic (lib/core), run on the PC: pio test -e native
//
// Crypto against the published vectors (FIPS 180-4 examples, RFC 4231); request signing against a
// signature computed independently with Python's hmac module (the hub's driver checks the same one).

#include <unity.h>

#include <cmath>
#include <cstring>
#include <set>
#include <string>

#include "calibration.h"
#include "hl_auth.h"
#include "hl_command.h"
#include "hl_crypto.h"
#include "hl_fade.h"
#include "hl_light.h"
#include "hl_persist.h"

using namespace hl;

void setUp() {}
void tearDown() {}

namespace {

std::string sha256Of(const std::string &text) {
    char hex[65];
    sha256Hex(reinterpret_cast<const uint8_t *>(text.data()), text.size(), hex);
    return hex;
}

std::string hmacOf(const std::string &key, const std::string &message) {
    HmacSha256 mac;
    mac.begin(reinterpret_cast<const uint8_t *>(key.data()), key.size());
    mac.update(reinterpret_cast<const uint8_t *>(message.data()), message.size());
    uint8_t digest[kSha256Size];
    mac.finish(digest);
    char hex[65];
    toHex(digest, sizeof digest, hex);
    return hex;
}

void assertChannels(const Channels &expected, const Channels &actual, float tolerance = 0.001f) {
    TEST_ASSERT_FLOAT_WITHIN(tolerance, expected.r, actual.r);
    TEST_ASSERT_FLOAT_WITHIN(tolerance, expected.g, actual.g);
    TEST_ASSERT_FLOAT_WITHIN(tolerance, expected.b, actual.b);
    TEST_ASSERT_FLOAT_WITHIN(tolerance, expected.w, actual.w);
}

const uint8_t kKey[kKeySize] = {0,  1,  2,  3,  4,  5,  6,  7,  8,  9,  10, 11, 12, 13, 14, 15,
                                16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31};
const uint8_t kSessionRandom[kSessionBytes] = {0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77};

}  // namespace

// ---------------------------------------------------------------- crypto

void sha256_matches_the_published_vectors() {
    TEST_ASSERT_EQUAL_STRING("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", sha256Of("").c_str());
    TEST_ASSERT_EQUAL_STRING("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", sha256Of("abc").c_str());
    TEST_ASSERT_EQUAL_STRING("248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1",
                             sha256Of("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq").c_str());
}

void sha256_gives_the_same_digest_however_the_data_is_split() {
    // One million 'a' in uneven pieces, as an update image arrives.
    Sha256 hash;
    std::string chunk(997, 'a');
    size_t left = 1000000;
    while (left > 0) {
        const size_t take = left < chunk.size() ? left : chunk.size();
        hash.update(reinterpret_cast<const uint8_t *>(chunk.data()), take);
        left -= take;
    }
    uint8_t digest[kSha256Size];
    hash.finish(digest);
    char hex[65];
    toHex(digest, sizeof digest, hex);
    TEST_ASSERT_EQUAL_STRING("cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0", hex);
}

void hmac_matches_rfc_4231() {
    TEST_ASSERT_EQUAL_STRING("b0344c61d8db38535ca8afceaf0bf12b881dc200c9833da726e9376c2e32cff7",
                             hmacOf(std::string(20, '\x0b'), "Hi There").c_str());
    TEST_ASSERT_EQUAL_STRING("5bdcc146bf60754e6a042426089575c75a003f089d2739839dec58b964ec3843",
                             hmacOf("Jefe", "what do ya want for nothing?").c_str());
    TEST_ASSERT_EQUAL_STRING("60e431591ee0b67f0d8a26aacbf5b77f8e0bc6213728c5140546040f0ee37f54",
                             hmacOf(std::string(131, '\xaa'), "Test Using Larger Than Block-Size Key - Hash Key First").c_str());
}

void hex_round_trips_and_refuses_anything_else() {
    uint8_t bytes[3];
    TEST_ASSERT_TRUE(fromHex("0aFf10", bytes, 3));
    TEST_ASSERT_EQUAL_HEX8(0x0a, bytes[0]);
    TEST_ASSERT_EQUAL_HEX8(0xff, bytes[1]);
    TEST_ASSERT_EQUAL_HEX8(0x10, bytes[2]);
    TEST_ASSERT_FALSE(fromHex("0aff1", bytes, 3));    // too short
    TEST_ASSERT_FALSE(fromHex("0aff1000", bytes, 3));  // too long
    TEST_ASSERT_FALSE(fromHex("0aff1g", bytes, 3));    // not hex
    TEST_ASSERT_FALSE(fromHex(nullptr, bytes, 3));
    char hex[7];
    toHex(bytes, 0, hex);
    TEST_ASSERT_EQUAL_STRING("", hex);
}

void equal_in_constant_time_compares_every_byte() {
    const uint8_t a[4] = {1, 2, 3, 4};
    const uint8_t b[4] = {1, 2, 3, 5};
    TEST_ASSERT_TRUE(equalInConstantTime(a, a, 4));
    TEST_ASSERT_FALSE(equalInConstantTime(a, b, 4));
}

// ---------------------------------------------------------------- signed requests

void a_signature_from_python_is_accepted() {
    Auth auth;
    auth.setKey(kKey);
    auth.newSession(kSessionRandom);
    TEST_ASSERT_EQUAL_STRING("0011223344556677", auth.session());
    const char *bodyHash = "99c96399244c230037948f70bf7a93edb37f91e4460b25912b449f5548fdfbd3";
    TEST_ASSERT_EQUAL_STRING(bodyHash, sha256Of("power=1&brightness=60&kelvin=3000").c_str());
    // python: hmac.new(bytes(range(32)), b"POST /api/state\n0011223344556677\n42\n" + hash, sha256)
    const char *signature = "e02c5a4818ce2286cf8bcaf3c2e293a695b58f0d1facbf02417f48eecec62175";
    char ours[65];
    sign(kKey, "POST", "/api/state", "0011223344556677", 42, bodyHash, ours);
    TEST_ASSERT_EQUAL_STRING(signature, ours);
    TEST_ASSERT_EQUAL(Auth::Result::Ok, auth.check("POST", "/api/state", "0011223344556677", "42", bodyHash, signature));
}

// What the lamps showed on 0.2.1: the chip's random generator gave every lamp the same bytes.
const uint8_t kConstantNoise[36] = {0};

std::string sessionOf(const uint8_t seed[kSeedSize]) {
    Auth auth;
    auth.newSession(seed);
    return auth.session();
}

void a_lamps_sessions_never_repeat_even_when_the_rng_is_constant() {
    const uint8_t mac[6] = {0x02, 0x4c, 0x4d, 0x00, 0x00, 0x01};
    uint8_t seed[kSeedSize] = {0};  // a lamp's first boot: nothing saved yet
    std::set<std::string> seen;
    for (int boot = 0; boot < 2000; boot++) {
        uint8_t next[kSeedSize];
        nextSessionSeed(seed, mac, kConstantNoise, sizeof kConstantNoise, next);
        std::memcpy(seed, next, kSeedSize);
        TEST_ASSERT_TRUE_MESSAGE(seen.insert(sessionOf(seed)).second, "a session came round again");
    }
}

void two_lamps_never_share_a_session() {
    const uint8_t lampOne[6] = {0x02, 0x4c, 0x4d, 0x00, 0x00, 0x02};
    const uint8_t lampTwo[6] = {0x02, 0x4c, 0x4d, 0x00, 0x00, 0x03};
    uint8_t seedOne[kSeedSize] = {0}, seedTwo[kSeedSize] = {0};
    for (int boot = 0; boot < 50; boot++) {
        uint8_t next[kSeedSize];
        nextSessionSeed(seedOne, lampOne, kConstantNoise, sizeof kConstantNoise, next);
        std::memcpy(seedOne, next, kSeedSize);
        nextSessionSeed(seedTwo, lampTwo, kConstantNoise, sizeof kConstantNoise, next);
        std::memcpy(seedTwo, next, kSeedSize);
        TEST_ASSERT_TRUE(sessionOf(seedOne) != sessionOf(seedTwo));
    }
}

void counters_must_go_up_within_a_session() {
    Auth auth;
    auth.setKey(kKey);
    auth.newSession(kSessionRandom);
    const std::string hash = sha256Of("power=0");
    char signature[65];
    sign(kKey, "POST", "/api/state", auth.session(), 5, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::Ok, auth.check("POST", "/api/state", auth.session(), "5", hash.c_str(), signature));
    TEST_ASSERT_EQUAL(Auth::Result::Replayed,
                      auth.check("POST", "/api/state", auth.session(), "5", hash.c_str(), signature));
    sign(kKey, "POST", "/api/state", auth.session(), 4, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::Replayed,
                      auth.check("POST", "/api/state", auth.session(), "4", hash.c_str(), signature));
    sign(kKey, "POST", "/api/state", auth.session(), 6, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::Ok, auth.check("POST", "/api/state", auth.session(), "6", hash.c_str(), signature));
}

void a_new_session_refuses_requests_from_the_old_one() {
    Auth auth;
    auth.setKey(kKey);
    auth.newSession(kSessionRandom);
    const std::string old = auth.session();
    const std::string hash = sha256Of("power=1");
    char signature[65];
    sign(kKey, "POST", "/api/state", old.c_str(), 1, hash.c_str(), signature);
    const uint8_t next[kSessionBytes] = {9, 9, 9, 9, 9, 9, 9, 9};
    auth.newSession(next);
    TEST_ASSERT_EQUAL(Auth::Result::WrongSession,
                      auth.check("POST", "/api/state", old.c_str(), "1", hash.c_str(), signature));
    // Counters start again in the new session.
    sign(kKey, "POST", "/api/state", auth.session(), 1, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::Ok, auth.check("POST", "/api/state", auth.session(), "1", hash.c_str(), signature));
}

void anything_changed_breaks_the_signature() {
    Auth auth;
    auth.setKey(kKey);
    auth.newSession(kSessionRandom);
    const std::string hash = sha256Of("power=1");
    char signature[65];
    sign(kKey, "POST", "/api/state", auth.session(), 1, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::BadSignature,
                      auth.check("POST", "/api/wifi", auth.session(), "1", hash.c_str(), signature));
    TEST_ASSERT_EQUAL(Auth::Result::BadSignature,
                      auth.check("POST", "/api/state", auth.session(), "1", sha256Of("power=0").c_str(), signature));
    uint8_t otherKey[kKeySize];
    std::memcpy(otherKey, kKey, kKeySize);
    otherKey[0] ^= 1;
    sign(otherKey, "POST", "/api/state", auth.session(), 2, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::BadSignature,
                      auth.check("POST", "/api/state", auth.session(), "2", hash.c_str(), signature));
    // A refused request doesn't use up its counter.
    sign(kKey, "POST", "/api/state", auth.session(), 2, hash.c_str(), signature);
    TEST_ASSERT_EQUAL(Auth::Result::Ok, auth.check("POST", "/api/state", auth.session(), "2", hash.c_str(), signature));
}

void malformed_headers_and_a_missing_key_are_refused() {
    Auth auth;
    auth.newSession(kSessionRandom);
    const std::string hash = sha256Of("x");
    const std::string signature(64, 'a');
    TEST_ASSERT_EQUAL(Auth::Result::NoKey,
                      auth.check("POST", "/api/state", auth.session(), "1", hash.c_str(), signature.c_str()));
    auth.setKey(kKey);
    TEST_ASSERT_EQUAL(Auth::Result::Malformed,
                      auth.check("POST", "/api/state", auth.session(), "one", hash.c_str(), signature.c_str()));
    TEST_ASSERT_EQUAL(Auth::Result::Malformed,
                      auth.check("POST", "/api/state", auth.session(), "", hash.c_str(), signature.c_str()));
    TEST_ASSERT_EQUAL(Auth::Result::Malformed,
                      auth.check("POST", "/api/state", auth.session(), "1", "ABC", signature.c_str()));
    TEST_ASSERT_EQUAL(Auth::Result::Malformed,
                      auth.check("POST", "/api/state", auth.session(), "1", hash.c_str(), "abc"));
    TEST_ASSERT_EQUAL(Auth::Result::WrongSession,
                      auth.check("POST", "/api/state", nullptr, "1", hash.c_str(), signature.c_str()));
}

// ---------------------------------------------------------------- light

const Channels &rowAt(uint16_t kelvin) {
    for (size_t i = 0; i < CALIBRATION.whiteCount; i++)
        if (WHITE_POINTS[i].kelvin == kelvin) return WHITE_POINTS[i].mix;
    TEST_FAIL_MESSAGE("no calibration row at that temperature");
    return WHITE_POINTS[0].mix;
}

void the_calibration_table_is_in_order_and_in_range() {
    TEST_ASSERT_EQUAL_UINT16(kKelvinMin, WHITE_POINTS[0].kelvin);
    TEST_ASSERT_EQUAL_UINT16(kKelvinMax, WHITE_POINTS[CALIBRATION.whiteCount - 1].kelvin);
    for (size_t i = 0; i < CALIBRATION.whiteCount; i++) {
        const Channels &m = WHITE_POINTS[i].mix;
        const float values[4] = {m.r, m.g, m.b, m.w};
        for (float v : values) {
            TEST_ASSERT_TRUE(v >= 0 && v <= 1);
        }
        if (i > 0) TEST_ASSERT_TRUE(WHITE_POINTS[i].kelvin > WHITE_POINTS[i - 1].kelvin);
    }
    // 2700 K is the warm LED alone. Warmer rows add red with a little green and no blue, and turn
    // the warm LED down (it outshines the red): more red and less warm the warmer they are.
    assertChannels({0, 0, 0, 1}, rowAt(2700));
    for (size_t i = 0; WHITE_POINTS[i].kelvin < 2700; i++) {
        const Channels &m = WHITE_POINTS[i].mix;
        const Channels &cooler = WHITE_POINTS[i + 1].mix;
        TEST_ASSERT_EQUAL_FLOAT(0, m.b);
        TEST_ASSERT_TRUE(m.g < m.r);
        TEST_ASSERT_TRUE(m.r > cooler.r);
        TEST_ASSERT_TRUE(m.w < cooler.w);
    }
}

void white_mixes_are_table_rows_and_interpolated_in_mireds_between() {
    const Channels &coolest = WHITE_POINTS[CALIBRATION.whiteCount - 1].mix;
    assertChannels(WHITE_POINTS[0].mix, whiteMix(1800, CALIBRATION));
    assertChannels(rowAt(2700), whiteMix(2700, CALIBRATION));
    assertChannels(coolest, whiteMix(6500, CALIBRATION));
    assertChannels(WHITE_POINTS[0].mix, whiteMix(1500, CALIBRATION));  // clamped
    assertChannels(coolest, whiteMix(9000, CALIBRATION));
    // Halfway in mireds between 3500 K (285.7) and 4500 K (222.2) is 254.0 mireds, 3937 K.
    const Channels &a = rowAt(3500);
    const Channels &b = rowAt(4500);
    assertChannels({(a.r + b.r) / 2, (a.g + b.g) / 2, (a.b + b.b) / 2, (a.w + b.w) / 2}, whiteMix(3937, CALIBRATION),
                   0.002f);
}

void colors_are_hsv_at_full_value() {
    assertChannels({1, 0, 0, 0}, colorMix(0, 100));
    assertChannels({1, 1, 0, 0}, colorMix(60, 100));
    assertChannels({0, 1, 0, 0}, colorMix(120, 100));
    assertChannels({0, 0, 1, 0}, colorMix(240, 100));
    assertChannels({1, 0, 1, 0}, colorMix(300, 100));
    assertChannels({1, 1, 1, 0}, colorMix(200, 0));  // no saturation: all three
    assertChannels({1, 0.5f, 0.5f, 0}, colorMix(0, 50));
}

void brightness_follows_the_lightness_curve() {
    TEST_ASSERT_EQUAL_FLOAT(0, levelFor(0, CALIBRATION));
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 1, levelFor(1, CALIBRATION));
    // L* 50 is 18.4 % luminance: half as bright to the eye.
    TEST_ASSERT_FLOAT_WITHIN(0.001f, 0.004f + 0.996f * 0.18419f, levelFor(0.5f, CALIBRATION));
    // 1 % still glows: never below the minimum level.
    TEST_ASSERT_TRUE(levelFor(0.01f, CALIBRATION) >= CALIBRATION.minimumLevel);
    TEST_ASSERT_TRUE(levelFor(0.02f, CALIBRATION) > levelFor(0.01f, CALIBRATION));
}

void output_applies_level_and_the_stock_caps() {
    Light white;
    white.kelvin = 2700;
    assertChannels({0, 0, 0, 1}, output(driveFor(white, CALIBRATION), CALIBRATION));
    Light green;
    green.mode = Mode::Color;
    green.hue = 120;
    assertChannels({0, 0.70f, 0, 0}, output(driveFor(green, CALIBRATION), CALIBRATION));
    Light off = white;
    off.power = false;
    assertChannels({0, 0, 0, 0}, output(driveFor(off, CALIBRATION), CALIBRATION));
    // Off keeps its color, so fading out doesn't change it.
    assertChannels(driveFor(white, CALIBRATION).mix, driveFor(off, CALIBRATION).mix);
}

// ---------------------------------------------------------------- fades

void a_fade_runs_from_start_to_target() {
    Drive dark;
    dark.mix = {0, 0, 0, 1};
    Drive bright = dark;
    bright.brightness = 1;
    Fader fader;
    fader.jump(dark);
    fader.start(bright, 1000, 0);
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 0, fader.at(0).brightness);
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 0.5f, fader.at(500).brightness);  // smoothstep is symmetric
    TEST_ASSERT_TRUE(fader.at(250).brightness < 0.25f);                 // eases in
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 1, fader.at(1000).brightness);
    TEST_ASSERT_TRUE(fader.moving(999));
    TEST_ASSERT_FALSE(fader.moving(1000));
}

void a_new_target_mid_fade_starts_from_where_the_light_is() {
    Drive a, b, c;
    a.mix = b.mix = c.mix = {0, 0, 0, 1};
    a.brightness = 0.2f;
    b.brightness = 1.0f;
    c.brightness = 0.0f;
    Fader fader;
    fader.jump(a);
    fader.start(b, 1000, 0);
    const float midway = fader.at(500).brightness;
    fader.start(c, 1000, 500);
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, midway, fader.at(500).brightness);  // no jump
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 0, fader.at(1500).brightness);
}

void coming_on_takes_the_new_color_at_once() {
    Drive off;
    off.mix = {1, 0, 0, 0};
    Drive blue;
    blue.mix = {0, 0, 1, 0};
    blue.brightness = 1;
    Fader fader;
    fader.jump(off);
    fader.start(blue, 1000, 0);
    assertChannels(blue.mix, fader.at(1).mix);
}

void fades_survive_the_millis_wrap() {
    Drive a, b;
    b.brightness = 1;
    Fader fader;
    fader.jump(a);
    const uint32_t start = 0xFFFFFF00u;
    fader.start(b, 1000, start);
    TEST_ASSERT_TRUE(fader.moving(start + 500u));  // wraps past zero
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 0.5f, fader.at(start + 500u).brightness);
    TEST_ASSERT_FLOAT_WITHIN(0.0001f, 1, fader.at(start + 1000u).brightness);
}

// ---------------------------------------------------------------- commands

void a_full_command_parses() {
    Change change;
    TEST_ASSERT_NULL(parseChange("power=1&brightness=60&kelvin=3000&fade=400", change));
    TEST_ASSERT_TRUE(change.hasPower && change.power);
    TEST_ASSERT_TRUE(change.hasBrightness);
    TEST_ASSERT_EQUAL_UINT8(60, change.brightness);
    TEST_ASSERT_TRUE(change.hasKelvin);
    TEST_ASSERT_EQUAL_UINT16(3000, change.kelvin);
    TEST_ASSERT_TRUE(change.hasFade);
    TEST_ASSERT_EQUAL_UINT16(400, change.fadeMs);
    TEST_ASSERT_FALSE(change.hasHue);
    TEST_ASSERT_NULL(parseChange("power=false", change));
    TEST_ASSERT_TRUE(change.hasPower && !change.power);
    TEST_ASSERT_NULL(parseChange("hue=359&saturation=0", change));
}

void bad_commands_say_what_is_wrong() {
    Change change;
    TEST_ASSERT_EQUAL_STRING("nothing to change", parseChange("", change));
    TEST_ASSERT_EQUAL_STRING("nothing to change", parseChange("fade=100", change));
    TEST_ASSERT_EQUAL_STRING("brightness is 1 to 100", parseChange("brightness=0", change));
    TEST_ASSERT_EQUAL_STRING("brightness is 1 to 100", parseChange("brightness=101", change));
    TEST_ASSERT_EQUAL_STRING("brightness is 1 to 100", parseChange("brightness=-5", change));
    TEST_ASSERT_EQUAL_STRING("brightness is 1 to 100", parseChange("brightness=5.0", change));
    TEST_ASSERT_EQUAL_STRING("brightness is 1 to 100", parseChange("brightness=", change));
    TEST_ASSERT_EQUAL_STRING("kelvin is 1800 to 6500", parseChange("kelvin=1700", change));
    TEST_ASSERT_EQUAL_STRING("kelvin is 1800 to 6500", parseChange("kelvin=6600", change));
    TEST_ASSERT_NULL(parseChange("kelvin=1800", change));  // the warmest
    TEST_ASSERT_EQUAL_STRING("hue is 0 to 359", parseChange("hue=360", change));
    TEST_ASSERT_EQUAL_STRING("saturation is 0 to 100", parseChange("saturation=101", change));
    TEST_ASSERT_EQUAL_STRING("fade is 0 to 10000 ms", parseChange("power=1&fade=10001", change));
    TEST_ASSERT_EQUAL_STRING("power is 1 or 0", parseChange("power=on", change));
    TEST_ASSERT_EQUAL_STRING("power is given twice", parseChange("power=1&power=0", change));
    TEST_ASSERT_EQUAL_STRING("every field needs a value (name=value)", parseChange("power", change));
    TEST_ASSERT_EQUAL_STRING("every field needs a value (name=value)", parseChange("power=1&", change));
    TEST_ASSERT_EQUAL_STRING("every field needs a value (name=value)", parseChange("power=1&&brightness=2", change));
    TEST_ASSERT_EQUAL_STRING("kelvin is for white, hue and saturation for color",
                             parseChange("kelvin=3000&hue=10", change));
    TEST_ASSERT_NOT_NULL(parseChange("color=1", change));
    TEST_ASSERT_EQUAL_STRING("command is too long", parseChange(std::string(300, 'a').c_str(), change));
}

void color_and_white_switch_the_mode_like_the_hub() {
    Light light;
    Change change;
    parseChange("hue=200", change);
    Light color = applied(light, change);
    TEST_ASSERT_EQUAL(Mode::Color, color.mode);
    TEST_ASSERT_EQUAL_UINT16(200, color.hue);
    TEST_ASSERT_EQUAL_UINT8(100, color.saturation);  // unchanged
    parseChange("kelvin=4000", change);
    Light white = applied(color, change);
    TEST_ASSERT_EQUAL(Mode::White, white.mode);
    TEST_ASSERT_EQUAL_UINT16(4000, white.kelvin);
    TEST_ASSERT_EQUAL_UINT16(200, white.hue);  // kept for later
    parseChange("brightness=30", change);
    TEST_ASSERT_EQUAL(Mode::White, applied(white, change).mode);
}

void state_reads_back_as_json() {
    Light light;
    light.brightness = 60;
    light.kelvin = 3000;
    char json[160];
    TEST_ASSERT_TRUE(stateJson(light, json, sizeof json) > 0);
    TEST_ASSERT_EQUAL_STRING(
        "{\"power\":true,\"mode\":\"white\",\"brightness\":60,\"kelvin\":3000,\"hue\":0,\"saturation\":100}", json);
    char tiny[10];
    TEST_ASSERT_EQUAL(0, stateJson(light, tiny, sizeof tiny));
}

void form_fields_are_percent_decoded() {
    const char *body = "ssid=Home+Net&password=a%26b%3Dc&empty=&name=Desk";
    char value[33];
    TEST_ASSERT_TRUE(formField(body, "ssid", value, sizeof value));
    TEST_ASSERT_EQUAL_STRING("Home Net", value);
    TEST_ASSERT_TRUE(formField(body, "password", value, sizeof value));
    TEST_ASSERT_EQUAL_STRING("a&b=c", value);
    TEST_ASSERT_TRUE(formField(body, "empty", value, sizeof value));
    TEST_ASSERT_EQUAL_STRING("", value);
    TEST_ASSERT_FALSE(formField(body, "missing", value, sizeof value));
    TEST_ASSERT_FALSE(formField(body, "nam", value, sizeof value));  // whole names only
    TEST_ASSERT_FALSE(formField("x=%4", "x", value, sizeof value));
    TEST_ASSERT_FALSE(formField("x=%zz", "x", value, sizeof value));
    TEST_ASSERT_FALSE(formField("x=%00", "x", value, sizeof value));
    TEST_ASSERT_FALSE(formField("x=abcdef", "x", value, 4));  // too long for the buffer
}

// ---------------------------------------------------------------- saving

void saves_wait_for_the_light_to_settle_and_are_spaced_out() {
    SaveSchedule saves(5000, 60000);
    TEST_ASSERT_FALSE(saves.due(0));
    saves.changed(0);
    TEST_ASSERT_FALSE(saves.due(4999));
    TEST_ASSERT_TRUE(saves.due(5000));
    saves.saved(5000);
    TEST_ASSERT_FALSE(saves.pending());
    saves.changed(6000);
    TEST_ASSERT_FALSE(saves.due(30000));  // settled, but saved too recently
    TEST_ASSERT_TRUE(saves.due(65000));
    saves.changed(64000);                 // still moving
    TEST_ASSERT_FALSE(saves.due(65000));
    TEST_ASSERT_TRUE(saves.due(69000));
}

void five_quick_power_cycles_reset() {
    uint8_t count = 0;
    for (int i = 0; i < 4; i++) {
        count = PowerCycles::onBoot(count);
        TEST_ASSERT_FALSE(PowerCycles::resetNow(count));
    }
    count = PowerCycles::onBoot(count);
    TEST_ASSERT_TRUE(PowerCycles::resetNow(count));
    TEST_ASSERT_EQUAL_UINT8(1, PowerCycles::onBoot(PowerCycles::kResetAfter));  // starts over
    TEST_ASSERT_FALSE(PowerCycles::settled(3999));
    TEST_ASSERT_TRUE(PowerCycles::settled(4000));
}

int main() {
    UNITY_BEGIN();
    RUN_TEST(sha256_matches_the_published_vectors);
    RUN_TEST(sha256_gives_the_same_digest_however_the_data_is_split);
    RUN_TEST(hmac_matches_rfc_4231);
    RUN_TEST(hex_round_trips_and_refuses_anything_else);
    RUN_TEST(equal_in_constant_time_compares_every_byte);
    RUN_TEST(a_signature_from_python_is_accepted);
    RUN_TEST(a_lamps_sessions_never_repeat_even_when_the_rng_is_constant);
    RUN_TEST(two_lamps_never_share_a_session);
    RUN_TEST(counters_must_go_up_within_a_session);
    RUN_TEST(a_new_session_refuses_requests_from_the_old_one);
    RUN_TEST(anything_changed_breaks_the_signature);
    RUN_TEST(malformed_headers_and_a_missing_key_are_refused);
    RUN_TEST(the_calibration_table_is_in_order_and_in_range);
    RUN_TEST(white_mixes_are_table_rows_and_interpolated_in_mireds_between);
    RUN_TEST(colors_are_hsv_at_full_value);
    RUN_TEST(brightness_follows_the_lightness_curve);
    RUN_TEST(output_applies_level_and_the_stock_caps);
    RUN_TEST(a_fade_runs_from_start_to_target);
    RUN_TEST(a_new_target_mid_fade_starts_from_where_the_light_is);
    RUN_TEST(coming_on_takes_the_new_color_at_once);
    RUN_TEST(fades_survive_the_millis_wrap);
    RUN_TEST(a_full_command_parses);
    RUN_TEST(bad_commands_say_what_is_wrong);
    RUN_TEST(color_and_white_switch_the_mode_like_the_hub);
    RUN_TEST(state_reads_back_as_json);
    RUN_TEST(form_fields_are_percent_decoded);
    RUN_TEST(saves_wait_for_the_light_to_settle_and_are_spaced_out);
    RUN_TEST(five_quick_power_cycles_reset);
    return UNITY_END();
}
