#pragma once

#ifdef _WIN32

#include <cstddef>
#include <cstdint>
#include <memory>
#include <string>

namespace sljukebox {

// Windows shared-mode WASAPI output for interleaved 48 kHz stereo float PCM.
// Windows shared-mode audio engine converts this to the selected endpoint's mix format.
// Calls to write() are made by the playback worker; WASAPI owns its separate render thread.
class WasapiOutput {
public:
    WasapiOutput();
    ~WasapiOutput();

    WasapiOutput(WasapiOutput const&) = delete;
    WasapiOutput& operator=(WasapiOutput const&) = delete;

    // endpointId is the Windows MMDevice endpoint ID. Empty selects the default
    // multimedia render endpoint (e.g. the playback side of a virtual audio cable).
    bool start(std::wstring const& endpointId = {});
    void stop();

    // Enqueues frames from one playback-producer thread. Returns false if output is stopped or the bounded queue is full.
    // The SPSC queue keeps the WASAPI render thread free of mutex waits.
    // Samples are copied; the caller retains ownership of its buffer.
    bool write(float const* interleavedStereo, std::size_t frames);

    bool running() const noexcept;
    std::wstring const& error() const noexcept;

private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
};

} // namespace sljukebox

#endif
