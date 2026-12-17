#include "AudioTap.hpp"
#include "Bridge.hpp"
#include "JukeboxLink.hpp"
#ifdef _WIN32
#include "StreamlabsOutput.hpp"
#endif
#include <Geode/loader/GameEvent.hpp>

$on_game(Exiting) {
    separate_song::audio_tap::shutdown();
#ifdef _WIN32
    separate_song::streamlabs_output::shutdown();
#endif
    separate_song::bridge().shutdown();
    separate_song::jukebox_link::shutdown();
}
