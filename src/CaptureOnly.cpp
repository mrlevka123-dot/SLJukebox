#include <Geode/Geode.hpp>
#include <Geode/loader/GameEvent.hpp>
#include "AudioTap.hpp"
#include "Bridge.hpp"
#include "MonotonicClock.hpp"

using namespace geode::prelude;
using namespace separate_song;

namespace {
class CaptureService : public CCObject {
    uint64_t lastPublish = 0;

public:
    void poll(float) {
        audio_tap::install();

        auto const now = monotonicNowNs();
        if (now - lastPublish < 100000000ULL) return;
        lastPublish = now;

        // A global packet is enough to identify this Geometry Dash session and synchronize
        // the receiver's clock. Music and effects themselves arrive through the two FMOD taps.
        Snapshot state;
        state.enabled = Mod::get()->getSettingValue<bool>("enabled");
        state.musicVolume = 1.f;
        state.effectsVolume = 1.f;
        state.channelID = -1;
        state.status = "Capturing Geometry Dash audio";
        state.timestamp = now;
        bridge().publish(state);
    }
};
} // namespace

$on_mod(Loaded) {
    audio_tap::enable(Mod::get()->getSettingValue<bool>("enabled"));
    listenForSettingChanges<bool>("enabled", [](bool value) {
        audio_tap::enable(value);
    });

    if (!bridge().start())
        log::error("Streamlabs Jukebox could not open its local audio link.");

    auto service = new CaptureService();
    CCDirector::get()->getScheduler()->scheduleSelector(
        schedule_selector(CaptureService::poll), service, .1f, false
    );
}

$on_game(Exiting) {
    audio_tap::shutdown();
    bridge().shutdown();
}
