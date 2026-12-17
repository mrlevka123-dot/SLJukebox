#include "../src/LinkKey.hpp"
#include "../src/LinkPacket.hpp"
#include "../obs-plugin/LinkClock.hpp"

#include <algorithm>
#include <cstddef>
#include <cstdint>

int main() {
    LinkKey key{};
    for (std::size_t i = 0; i < key.size(); ++i)
        key[i] = static_cast<std::uint8_t>(i * 7 + 3);

    SongLinkPacket song{};
    song.sessionID = 1;
    signPacket(key, song);
    if (!signedWith(key, song)) return 1;
    song.position = 1.0;
    if (signedWith(key, song)) return 2;

    EffectsPacketV3 effects{};
    effects.sessionID = song.sessionID;
    effects.frames = 1;
    effects.samples[0] = 0.25f;
    constexpr std::size_t effectsHeader = offsetof(EffectsPacketV3, samples);
    signPacket(key, effects, effectsHeader + 2 * sizeof(float));
    if (!signedWith(key, effects, effectsHeader + 2 * sizeof(float))) return 3;
    effects.samples[0] = 0.5f;
    if (signedWith(key, effects, effectsHeader + 2 * sizeof(float))) return 4;

    LinkClock clock;
    bool changed = false;
    ClockSyncPacket sync{};
    sync.t1 = 100;
    sync.t2 = 110;
    sync.t3 = 120;
    if (!clock.observe(sync, 130, changed) || !clock.valid()) return 5;

    return 0;
}
