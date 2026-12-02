#pragma once
// SHA-256 and HMAC-SHA256 for signed requests from the hub.
//
// A small implementation here rather than the chip SDK's: the same code runs on the bulb and in
// the PC tests, which check it against the FIPS 180-4 and RFC 4231 test vectors. No Arduino here.

#include <cstddef>
#include <cstdint>

namespace hl {

constexpr size_t kSha256Size = 32;

/// SHA-256 (FIPS 180-4), fed in pieces: an update image is hashed as it arrives.
class Sha256 {
  public:
    Sha256() { reset(); }
    void reset();
    void update(const uint8_t *data, size_t length);
    /// Writes the digest and starts over.
    void finish(uint8_t digest[kSha256Size]);

  private:
    void compress(const uint8_t block[64]);

    uint32_t state_[8];
    uint8_t buffer_[64];
    size_t buffered_;
    uint64_t length_;
};

/// HMAC-SHA256 (RFC 2104), fed in pieces. Its state is derived from the key, so finish() and the
/// destructor wipe it; begin() again before reuse.
class HmacSha256 {
  public:
    HmacSha256() = default;
    ~HmacSha256();
    HmacSha256(const HmacSha256 &) = delete;
    HmacSha256 &operator=(const HmacSha256 &) = delete;

    void begin(const uint8_t *key, size_t keyLength);
    void update(const uint8_t *data, size_t length);
    void finish(uint8_t mac[kSha256Size]);

  private:
    Sha256 inner_;
    Sha256 outer_;
};

/// Overwrites memory with zeros through a volatile pointer, so the compiler can't drop it as a dead
/// store. For keys and anything derived from them.
void wipe(void *data, size_t length);

/// Wipes a buffer when it goes out of scope, whichever way the scope is left.
class WipeOnExit {
  public:
    WipeOnExit(void *data, size_t length) : data_(data), length_(length) {}
    ~WipeOnExit() { wipe(data_, length_); }
    WipeOnExit(const WipeOnExit &) = delete;
    WipeOnExit &operator=(const WipeOnExit &) = delete;

  private:
    void *data_;
    size_t length_;
};

/// Compares without stopping at the first difference, so timing reveals nothing about a MAC.
bool equalInConstantTime(const uint8_t *a, const uint8_t *b, size_t length);

/// Lower-case hex; `out` needs 2 * length + 1 chars.
void toHex(const uint8_t *bytes, size_t length, char *out);

/// Exactly 2 * length hex digits (either case) into bytes; false if anything else.
bool fromHex(const char *hex, uint8_t *out, size_t length);

}  // namespace hl
