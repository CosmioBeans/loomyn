#include "hl_auth.h"

#include <cstdio>
#include <cstring>

namespace hl {

namespace {

bool readCounter(const char *text, uint64_t &out) {
    if (text == nullptr || *text == '\0') return false;
    const size_t length = std::strlen(text);
    if (length > 19) return false;  // fits in 64 bits
    uint64_t value = 0;
    for (const char *p = text; *p != '\0'; p++) {
        if (*p < '0' || *p > '9') return false;
        value = value * 10 + static_cast<uint64_t>(*p - '0');
    }
    out = value;
    return true;
}

void macFor(const uint8_t key[kKeySize], const char *method, const char *path, const char *session,
            const char *counter, const char *contentSha256, uint8_t mac[kSha256Size]) {
    HmacSha256 hmac;
    hmac.begin(key, kKeySize);
    const uint8_t space = ' ';
    const uint8_t newline = '\n';
    hmac.update(reinterpret_cast<const uint8_t *>(method), std::strlen(method));
    hmac.update(&space, 1);
    hmac.update(reinterpret_cast<const uint8_t *>(path), std::strlen(path));
    hmac.update(&newline, 1);
    hmac.update(reinterpret_cast<const uint8_t *>(session), std::strlen(session));
    hmac.update(&newline, 1);
    hmac.update(reinterpret_cast<const uint8_t *>(counter), std::strlen(counter));
    hmac.update(&newline, 1);
    hmac.update(reinterpret_cast<const uint8_t *>(contentSha256), std::strlen(contentSha256));
    hmac.finish(mac);
}

bool isHex(const char *text, size_t length) {
    if (text == nullptr || std::strlen(text) != length) return false;
    for (size_t i = 0; i < length; i++) {
        const char c = text[i];
        if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
    }
    return true;
}

}  // namespace

void Auth::setKey(const uint8_t key[kKeySize]) {
    std::memcpy(key_, key, kKeySize);
    hasKey_ = true;
}

void nextSessionSeed(const uint8_t previous[kSeedSize], const uint8_t mac[6], const uint8_t *noise,
                     size_t noiseLength, uint8_t next[kSeedSize]) {
    static const char kLabel[] = "loomyn session seed v1";
    Sha256 sha;
    sha.update(reinterpret_cast<const uint8_t *>(kLabel), sizeof kLabel - 1);
    sha.update(previous, kSeedSize);
    sha.update(mac, 6);
    if (noise != nullptr && noiseLength > 0) sha.update(noise, noiseLength);
    static_assert(kSha256Size == kSeedSize, "the seed is one digest");
    sha.finish(next);
}

void Auth::newSession(const uint8_t random[kSessionBytes], bool seedSaved) {
    toHex(random, kSessionBytes, session_);
    lastCounter_ = 0;
    seedSaved_ = seedSaved;
}

Auth::Result Auth::check(const char *method, const char *path, const char *session, const char *counter,
                         const char *contentSha256, const char *signature) {
    if (!hasKey_) return Result::NoKey;
    if (!seedSaved_) return Result::SeedNotSaved;
    uint64_t number = 0;
    uint8_t given[kSha256Size];
    if (method == nullptr || path == nullptr || !readCounter(counter, number) ||
        !isHex(contentSha256, 2 * kSha256Size) || !fromHex(signature, given, sizeof given))
        return Result::Malformed;
    if (session == nullptr || std::strcmp(session, session_) != 0) return Result::WrongSession;
    if (number <= lastCounter_) return Result::Replayed;

    uint8_t expected[kSha256Size];
    macFor(key_, method, path, session_, counter, contentSha256, expected);
    if (!equalInConstantTime(expected, given, sizeof expected)) return Result::BadSignature;

    lastCounter_ = number;
    return Result::Ok;
}

const char *describe(Auth::Result result) {
    switch (result) {
        case Auth::Result::Ok: return "ok";
        case Auth::Result::NoKey: return "this lamp has no key yet (setup mode)";
        case Auth::Result::SeedNotSaved:
            return "the lamp couldn't save its session seed, so this session could repeat; signed requests are "
                   "refused until it restarts";
        case Auth::Result::Malformed: return "missing or malformed X-Counter, X-Content-Sha256 or X-Signature";
        case Auth::Result::WrongSession: return "wrong session (the lamp restarted; read /api/info)";
        case Auth::Result::Replayed: return "counter already used";
        case Auth::Result::BadSignature: return "bad signature";
    }
    return "refused";
}

void sign(const uint8_t key[kKeySize], const char *method, const char *path, const char *session,
          uint64_t counter, const char *contentSha256, char signatureHex[2 * kSha256Size + 1]) {
    char counterText[24];
    std::snprintf(counterText, sizeof counterText, "%llu", static_cast<unsigned long long>(counter));
    uint8_t mac[kSha256Size];
    macFor(key, method, path, session, counterText, contentSha256, mac);
    toHex(mac, sizeof mac, signatureHex);
}

void sha256Hex(const uint8_t *data, size_t length, char hex[2 * kSha256Size + 1]) {
    Sha256 hash;
    hash.update(data, length);
    uint8_t digest[kSha256Size];
    hash.finish(digest);
    toHex(digest, sizeof digest, hex);
}

}  // namespace hl
