#pragma once

#include <Geode/loader/Mod.hpp>
#include <algorithm>
#include <cmath>

namespace separate_song::streamlabs_volume {
inline float sanitize(float value) {
    return std::isfinite(value) ? std::clamp(value, 0.f, 1.f) : 1.f;
}

inline float load(char const* key, char const* legacyKey) {
    auto mod = geode::Mod::get();
    float value = mod->getSavedValue<float>(key, -1.f);
    if (!std::isfinite(value) || value < 0.f) {
        value = mod->getSavedValue<float>(legacyKey, 1.f);
        mod->setSavedValue(key, sanitize(value));
    }
    return sanitize(value);
}

inline float& musicCache() {
    static float value = load("streamlabs-music-volume", "obs-music-volume");
    return value;
}

inline float& effectsCache() {
    static float value = load("streamlabs-effects-volume", "obs-effects-volume");
    return value;
}

inline float music() {
    return musicCache();
}

inline float effects() {
    return effectsCache();
}

inline void setMusic(float value) {
    musicCache() = sanitize(value);
    geode::Mod::get()->setSavedValue("streamlabs-music-volume", musicCache());
}

inline void setEffects(float value) {
    effectsCache() = sanitize(value);
    geode::Mod::get()->setSavedValue("streamlabs-effects-volume", effectsCache());
}
} // namespace separate_song::streamlabs_volume
