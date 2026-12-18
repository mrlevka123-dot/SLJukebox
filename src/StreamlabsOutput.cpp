#include "StreamlabsOutput.hpp"
#include "MonotonicClock.hpp"
#ifdef _WIN32
#include "WasapiOutput.hpp"
#include "../obs-plugin/Decoder.hpp"
#include <Geode/Geode.hpp>
#include <windows.h>
#include <algorithm>
#include <atomic>
#include <chrono>
#include <cmath>
#include <mutex>
#include <thread>
#include <vector>
#include <string>

namespace separate_song::streamlabs_output {
namespace {
std::mutex snapshotMutex;
std::mutex deviceMutex;
std::string selectedDevice;
Snapshot latest;
std::atomic<bool> enabled{false};
std::atomic<bool> stopping{false};
std::thread worker;

float fadeAt(Snapshot const& s, uint64_t elapsedNs) {
    float gain = s.triggerGain;
    uint64_t previousTime = 0;
    float previousGain = gain;
    for (unsigned i = 0; i < std::min(s.fadeCount, 8u); ++i) {
        auto const& point = s.fades[i];
        if (elapsedNs < point.offsetNs) {
            if (point.offsetNs <= previousTime) return point.gain;
            float const t = float(double(elapsedNs - previousTime) /
                                  double(point.offsetNs - previousTime));
            return previousGain + (point.gain - previousGain) * t;
        }
        previousTime = point.offsetNs;
        previousGain = point.gain;
        gain = point.gain;
    }
    return gain;
}

std::wstring widen(std::string const& value) {
    if (value.empty()) return {};
    int const size = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, value.data(),
        static_cast<int>(value.size()), nullptr, 0);
    if (!size) return {};
    std::wstring result(static_cast<size_t>(size), wchar_t{});
    MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, value.data(),
        static_cast<int>(value.size()), result.data(), size);
    return result;
}

std::string narrow(std::wstring const& value) {
    if (value.empty()) return {};
    int const size = WideCharToMultiByte(CP_UTF8, 0, value.data(),
        static_cast<int>(value.size()), nullptr, 0, nullptr, nullptr);
    if (!size) return {};
    std::string result(static_cast<size_t>(size), '\\0');
    WideCharToMultiByte(CP_UTF8, 0, value.data(), static_cast<int>(value.size()),
        result.data(), size, nullptr, nullptr);
    return result;
}

void run() {
    sljukebox::WasapiOutput output;
    Decoder decoder;
    std::string openedPath;
    std::string activeDevice;
    unsigned openedEpoch = 0;
    bool decoderStatusLogged = false;
    bool pcmStatusLogged = false;
    std::string lastDecoderIssue;
    auto retryAt = std::chrono::steady_clock::time_point{};
    std::vector<float> pcm(480 * 2);

    while (!stopping.load(std::memory_order_acquire)) {
        std::string requestedDevice;
        {
            std::lock_guard lock(deviceMutex);
            requestedDevice = selectedDevice;
        }
        if (requestedDevice != activeDevice) {
            if (output.running()) output.stop();
            activeDevice = requestedDevice;
            retryAt = {};
        }

        if (!enabled.load(std::memory_order_acquire)) {
            if (output.running()) output.stop();
            decoder.close();
            openedPath.clear();
            decoderStatusLogged = false;
            pcmStatusLogged = false;
            lastDecoderIssue.clear();
            std::this_thread::sleep_for(std::chrono::milliseconds(50));
            continue;
        }

        if (!output.running()) {
            auto now = std::chrono::steady_clock::now();
            if (now < retryAt) {
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
                continue;
            }
            if (!output.start(widen(activeDevice))) {
                auto const reason = narrow(output.error());
                geode::log::error("Streamlabs audio output could not start on '{}': {}",
                    activeDevice.empty() ? "Windows default device" : activeDevice,
                    reason.empty() ? "WASAPI returned no error details" : reason);
                retryAt = now + std::chrono::seconds(3);
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
                continue;
            }
            geode::log::info("Streamlabs audio output connected to Windows playback device: {}", activeDevice.empty() ? "default Multimedia device" : activeDevice);
        }

        Snapshot s;
        {
            std::lock_guard lock(snapshotMutex);
            s = latest;
        }

        // Stream the currently published replacement voice regardless of its FMOD music
        // channel. Geometry Dash can place level music on channels other than channel 0.
        // Effects remain separate and are not mixed into this replacement-music output.
        static std::string lastSourceState;
        std::string sourceState = !s.enabled ? "mod disabled" :
            !s.playing ? "music not playing" :
            s.path.empty() ? "replacement audio path is empty" : "streaming replacement music";
        if (sourceState != lastSourceState) {
            geode::log::info("Streamlabs audio source: {}{}", sourceState,
                sourceState == "streaming replacement music" ?
                    " (channel " + std::to_string(s.channelID) + ": " + s.path + ")" : "");
            lastSourceState = sourceState;
        }
        if (!s.enabled || !s.playing || s.path.empty()) {
            decoder.close();
            openedPath.clear();
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
            continue;
        }

        if (s.path != openedPath) {
            decoder.close();
            openedPath = s.path;
            openedEpoch = 0;
            decoderStatusLogged = false;
            pcmStatusLogged = false;
            lastDecoderIssue.clear();
            if (!decoder.open(openedPath)) {
                geode::log::error("Streamlabs could not open replacement song: {}", decoder.error);
                std::this_thread::sleep_for(std::chrono::milliseconds(100));
                continue;
            }
        }

        auto const nowNs = monotonicNowNs();
        double elapsed = s.timestamp && nowNs >= s.timestamp ?
            double(nowNs - s.timestamp) / 1e9 : 0.;
        double const rate = std::clamp(std::isfinite(s.rate) ? s.rate : 1., .25, 16.);
        double sourcePosition = s.position + elapsed * rate;
        if (s.looping && s.loopEnd > s.loopStart && sourcePosition >= s.loopEnd)
            sourcePosition = s.loopStart + std::fmod(sourcePosition - s.loopStart, s.loopEnd - s.loopStart);
        double target = std::max(0., sourcePosition + s.offset);
        if (openedEpoch != s.epoch || !std::isfinite(decoder.position) ||
            std::abs(decoder.position - target) > .12) {
            if (!decoder.seek(target)) {
                auto issue = std::string("seek failed at ") + std::to_string(target) + "s: " + decoder.error;
                if (issue != lastDecoderIssue) {
                    geode::log::error("Streamlabs decoder {} for {}", issue, openedPath);
                    lastDecoderIssue = std::move(issue);
                }
                std::this_thread::sleep_for(std::chrono::milliseconds(10));
                continue;
            }
            lastDecoderIssue.clear();
            openedEpoch = s.epoch;
        }

        if (!decoder.hasAudioAt(target)) {
            auto issue = std::string("no audio at ") + std::to_string(target) + "s (decoder position " +
                std::to_string(decoder.position) + "s)";
            if (issue != lastDecoderIssue) {
                geode::log::warn("Streamlabs decoder {} for {}", issue, openedPath);
                lastDecoderIssue = std::move(issue);
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(10));
            continue;
        }

        double const correctedRate = rate * (1. + std::clamp((target - decoder.position) * .5, -.005, .005));
        decoder.render(pcm.data(), 480, correctedRate);
        float peak = 0.f;
        for (float sample : pcm) peak = std::max(peak, std::abs(sample));
        if (!pcmStatusLogged) {
            geode::log::info("Streamlabs decoded first audio block: peak {:.6f}, source {}", peak, openedPath);
            pcmStatusLogged = true;
        }
        for (size_t i = 0; i < 480; ++i) {
            uint64_t const frameNs = uint64_t(elapsed * 1e9) + uint64_t(i) * 1000000000ull / 48000;
            float const gain = std::clamp(s.musicVolume * fadeAt(s, frameNs), 0.f, 4.f);
            pcm[i * 2] *= gain;
            pcm[i * 2 + 1] *= gain;
        }
        if (!output.write(pcm.data(), 480)) {
            if (output.running()) {
                if (lastDecoderIssue != "WASAPI queue rejected audio frames") {
                    geode::log::warn("Streamlabs WASAPI queue rejected audio frames (queue full)");
                    lastDecoderIssue = "WASAPI queue rejected audio frames";
                }
            } else if (lastDecoderIssue != "WASAPI output stopped while streaming") {
                geode::log::error("Streamlabs WASAPI output stopped while streaming: {}", narrow(output.error()));
                lastDecoderIssue = "WASAPI output stopped while streaming";
            }
            std::this_thread::sleep_for(std::chrono::milliseconds(2));
        }
    }

    output.stop();
    decoder.close();
}
} // namespace

void start() {
    if (worker.joinable()) return;
    stopping.store(false, std::memory_order_release);
    worker = std::thread(run);
}

void shutdown() {
    stopping.store(true, std::memory_order_release);
    if (worker.joinable()) worker.join();
}

void setEnabled(bool value) {
    enabled.store(value, std::memory_order_release);
}

void setOutputDevice(std::string deviceName) {
    std::lock_guard lock(deviceMutex);
    selectedDevice = std::move(deviceName);
}

void publish(Snapshot const& snapshot) {
    std::lock_guard lock(snapshotMutex);
    latest = snapshot;
}
} // namespace separate_song::streamlabs_output
#endif
