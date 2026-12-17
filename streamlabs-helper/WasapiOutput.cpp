#include "WasapiOutput.hpp"

#ifdef _WIN32

#include <windows.h>
#include <audioclient.h>
#include <avrt.h>
#include <mmdeviceapi.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ksmedia.h>
#include <wrl/client.h>

#include <algorithm>
#include <atomic>
#include <condition_variable>
#include <cstring>
#include <mutex>
#include <thread>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace sljukebox {
namespace {
constexpr UINT32 sampleRate = 48000;
constexpr UINT32 channels = 2;
constexpr std::size_t queueFrames = sampleRate * 2;

bool isFloatStereo48k(WAVEFORMATEX const* format) {
    if (!format || format->nSamplesPerSec != sampleRate || format->nChannels != channels ||
        format->wBitsPerSample != 32 || format->nBlockAlign != channels * sizeof(float))
        return false;
    if (format->wFormatTag == WAVE_FORMAT_IEEE_FLOAT) return true;
    if (format->wFormatTag != WAVE_FORMAT_EXTENSIBLE ||
        format->cbSize < sizeof(WAVEFORMATEXTENSIBLE) - sizeof(WAVEFORMATEX))
        return false;
    auto const* extended = reinterpret_cast<WAVEFORMATEXTENSIBLE const*>(format);
    return extended->SubFormat == KSDATAFORMAT_SUBTYPE_IEEE_FLOAT &&
        extended->Samples.wValidBitsPerSample == 32;
}

std::wstring hrMessage(wchar_t const* action, HRESULT hr) {
    wchar_t buffer[160]{};
    swprintf_s(buffer, L"%s failed (HRESULT 0x%08X)", action, static_cast<unsigned>(hr));
    return buffer;
}
} // namespace

struct WasapiOutput::Impl {
    ComPtr<IAudioClient> client;
    ComPtr<IAudioRenderClient> render;
    HANDLE event = nullptr;
    std::thread worker;
    std::atomic<bool> active{false};
    mutable std::mutex queueMutex;
    std::vector<float> queue = std::vector<float>(queueFrames * channels);
    std::size_t readFrame = 0;
    std::size_t queuedFrames = 0;
    std::wstring lastError;

    ~Impl() {
        shutdown();
    }

    void fail(std::wstring message) {
        lastError = std::move(message);
        active.store(false, std::memory_order_release);
        if (event) SetEvent(event);
    }

    void shutdown() {
        active.store(false, std::memory_order_release);
        if (event) SetEvent(event);
        if (worker.joinable()) worker.join();
        if (client) client->Stop();
        render.Reset();
        client.Reset();
        if (event) CloseHandle(event);
        event = nullptr;
        std::lock_guard lock(queueMutex);
        readFrame = queuedFrames = 0;
    }

    void run() {
        DWORD taskIndex = 0;
        HANDLE mmcss = AvSetMmThreadCharacteristicsW(L"Pro Audio", &taskIndex);
        while (active.load(std::memory_order_acquire)) {
            DWORD wait = WaitForSingleObject(event, 1000);
            if (wait != WAIT_OBJECT_0) {
                if (wait == WAIT_FAILED) fail(L"WASAPI render event wait failed.");
                continue;
            }
            if (!active.load(std::memory_order_acquire)) break;

            UINT32 padding = 0;
            HRESULT hr = client->GetCurrentPadding(&padding);
            if (FAILED(hr)) {
                fail(hrMessage(L"GetCurrentPadding", hr));
                break;
            }
            UINT32 available = 0;
            // GetBuffer must be paired with ReleaseBuffer, including silent underruns.
            WAVEFORMATEX* mix = nullptr;
            hr = client->GetMixFormat(&mix);
            if (FAILED(hr) || !mix) {
                fail(hrMessage(L"GetMixFormat", hr));
                break;
            }
            UINT32 bufferFrames = 0;
            hr = client->GetBufferSize(&bufferFrames);
            CoTaskMemFree(mix);
            if (FAILED(hr)) {
                fail(hrMessage(L"GetBufferSize", hr));
                break;
            }
            available = bufferFrames > padding ? bufferFrames - padding : 0;
            if (!available) continue;

            BYTE* destination = nullptr;
            hr = render->GetBuffer(available, &destination);
            if (FAILED(hr)) {
                fail(hrMessage(L"IAudioRenderClient::GetBuffer", hr));
                break;
            }
            auto* output = reinterpret_cast<float*>(destination);
            std::size_t copied = 0;
            {
                std::lock_guard lock(queueMutex);
                copied = std::min<std::size_t>(available, queuedFrames);
                std::size_t first = std::min(copied, queueFrames - readFrame);
                std::memcpy(output, queue.data() + readFrame * channels,
                    first * channels * sizeof(float));
                if (copied > first)
                    std::memcpy(output + first * channels, queue.data(),
                        (copied - first) * channels * sizeof(float));
                readFrame = (readFrame + copied) % queueFrames;
                queuedFrames -= copied;
            }
            if (copied < available)
                std::fill(output + copied * channels, output + available * channels, 0.f);

            hr = render->ReleaseBuffer(available, 0);
            if (FAILED(hr)) {
                fail(hrMessage(L"IAudioRenderClient::ReleaseBuffer", hr));
                break;
            }
        }
        if (mmcss) AvRevertMmThreadCharacteristics(mmcss);
    }
};

WasapiOutput::WasapiOutput() : m_impl(std::make_unique<Impl>()) {}
WasapiOutput::~WasapiOutput() = default;

bool WasapiOutput::start(std::wstring const& endpointId) {
    stop();
    m_impl->lastError.clear();

    HRESULT hr = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    bool const uninitializeCom = SUCCEEDED(hr);
    if (hr == RPC_E_CHANGED_MODE) {
        m_impl->lastError = L"WasapiOutput::start must be called from a multithreaded COM apartment.";
        return false;
    }
    if (FAILED(hr)) {
        m_impl->lastError = hrMessage(L"CoInitializeEx", hr);
        return false;
    }

    ComPtr<IMMDeviceEnumerator> enumerator;
    hr = CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_ALL,
        IID_PPV_ARGS(&enumerator));
    if (FAILED(hr)) {
        m_impl->lastError = hrMessage(L"Create MMDeviceEnumerator", hr);
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    ComPtr<IMMDevice> device;
    if (endpointId.empty()) {
        hr = enumerator->GetDefaultAudioEndpoint(eRender, eMultimedia, &device);
    } else {
        hr = enumerator->GetDevice(endpointId.c_str(), &device);
    }
    if (FAILED(hr)) {
        m_impl->lastError = hrMessage(L"Select render endpoint", hr);
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    hr = device->Activate(__uuidof(IAudioClient), CLSCTX_ALL, nullptr,
        reinterpret_cast<void**>(m_impl->client.GetAddressOf()));
    if (FAILED(hr)) {
        m_impl->lastError = hrMessage(L"Activate IAudioClient", hr);
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    WAVEFORMATEX* format = nullptr;
    hr = m_impl->client->GetMixFormat(&format);
    if (FAILED(hr) || !isFloatStereo48k(format)) {
        if (format) CoTaskMemFree(format);
        m_impl->lastError = L"Selected endpoint must use a 48 kHz, stereo, 32-bit float mix format.";
        m_impl->client.Reset();
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    m_impl->event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    if (!m_impl->event) {
        CoTaskMemFree(format);
        m_impl->lastError = L"Could not create the WASAPI render event.";
        m_impl->client.Reset();
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    constexpr REFERENCE_TIME duration = 1000000; // 100 ms
    hr = m_impl->client->Initialize(AUDCLNT_SHAREMODE_SHARED,
        AUDCLNT_STREAMFLAGS_EVENTCALLBACK, duration, 0, format, nullptr);
    CoTaskMemFree(format);
    if (SUCCEEDED(hr)) hr = m_impl->client->SetEventHandle(m_impl->event);
    if (SUCCEEDED(hr))
        hr = m_impl->client->GetService(IID_PPV_ARGS(&m_impl->render));
    if (SUCCEEDED(hr)) hr = m_impl->client->Start();
    if (FAILED(hr)) {
        m_impl->lastError = hrMessage(L"Initialize WASAPI output", hr);
        m_impl->shutdown();
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    m_impl->active.store(true, std::memory_order_release);
    m_impl->worker = std::thread([impl = m_impl.get()] {
        HRESULT const threadCom = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
        if (FAILED(threadCom) && threadCom != RPC_E_CHANGED_MODE) {
            impl->fail(hrMessage(L"Worker CoInitializeEx", threadCom));
            return;
        }
        impl->run();
        if (SUCCEEDED(threadCom)) CoUninitialize();
    });
    if (uninitializeCom) CoUninitialize();
    return true;
}

void WasapiOutput::stop() {
    if (m_impl) m_impl->shutdown();
}

bool WasapiOutput::write(float const* samples, std::size_t frames) {
    if (!samples || !frames || !running()) return false;
    std::lock_guard lock(m_impl->queueMutex);
    if (frames > queueFrames - m_impl->queuedFrames) return false;
    std::size_t writeFrame = (m_impl->readFrame + m_impl->queuedFrames) % queueFrames;
    std::size_t first = std::min(frames, queueFrames - writeFrame);
    std::memcpy(m_impl->queue.data() + writeFrame * channels, samples,
        first * channels * sizeof(float));
    if (frames > first)
        std::memcpy(m_impl->queue.data(), samples + first * channels,
            (frames - first) * channels * sizeof(float));
    m_impl->queuedFrames += frames;
    return true;
}

bool WasapiOutput::running() const noexcept {
    return m_impl && m_impl->active.load(std::memory_order_acquire);
}

std::wstring const& WasapiOutput::error() const noexcept {
    return m_impl->lastError;
}

} // namespace sljukebox

#endif
