#pragma once
// Signed requests from the hub.
//
// Every request that changes something carries four headers:
//   X-Session         the lamp's session: 16 hex chars, new at every boot (GET /api/info shows it)
//   X-Counter         a number that goes up with every request in that session
//   X-Content-Sha256  SHA-256 of the body, hex in either case (of the image, for an update)
//   X-Signature       HMAC-SHA256 with the lamp's 32-byte key over
//                     "METHOD PATH\n<session>\n<counter>\n<content sha256>", hex
// The signature is checked before the body is used, so a request without the key can't even start
// an update. A request recorded before a restart is useless after it (new session), and within a
// session the counter stops replays. No Arduino here.

#include <cstddef>
#include <cstdint>

#include "hl_crypto.h"

namespace hl {

constexpr size_t kKeySize = 32;
constexpr size_t kSessionBytes = 8;
constexpr size_t kSeedSize = 32;

/// The next session seed: a hash of the previous one (kept in flash), the lamp's MAC and whatever
/// noise the chip offers. A lamp's sessions can't repeat however poor the noise (each boot hashes on
/// from the last), and two lamps' can't match (their MACs differ). The session is the seed's first
/// kSessionBytes. Needed because the BK7231T's random generator returned the same bytes on every
/// lamp tested.
void nextSessionSeed(const uint8_t previous[kSeedSize], const uint8_t mac[6], const uint8_t *noise,
                     size_t noiseLength, uint8_t next[kSeedSize]);

class Auth {
  public:
    enum class Result : uint8_t { Ok, NoKey, SeedNotSaved, Malformed, WrongSession, Replayed, BadSignature };

    void setKey(const uint8_t key[kKeySize]);
    bool hasKey() const { return hasKey_; }

    /// Starts a new session from random bytes (at boot); counters start again. `seedSaved` false:
    /// the seed it came from couldn't be saved, so a later boot could repeat this session and replay
    /// its requests; every signed request is refused until the next session.
    void newSession(const uint8_t random[kSessionBytes], bool seedSaved = true);
    const char *session() const { return session_; }

    /// Checks a request's headers. On Ok the counter is used up.
    Result check(const char *method, const char *path, const char *session, const char *counter,
                 const char *contentSha256, const char *signature);

  private:
    uint8_t key_[kKeySize] = {0};
    bool hasKey_ = false;
    bool seedSaved_ = true;
    char session_[2 * kSessionBytes + 1] = {0};
    uint64_t lastCounter_ = 0;
};

/// A short reason for a refusal, for the response and the log.
const char *describe(Auth::Result result);

/// The signature the hub sends (also used by the tests and tools).
void sign(const uint8_t key[kKeySize], const char *method, const char *path, const char *session,
          uint64_t counter, const char *contentSha256, char signatureHex[2 * kSha256Size + 1]);

/// SHA-256 of a whole body as hex.
void sha256Hex(const uint8_t *data, size_t length, char hex[2 * kSha256Size + 1]);

}  // namespace hl
