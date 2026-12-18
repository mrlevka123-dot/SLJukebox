#include "WasapiOutput.hpp"

#ifdef _WIN32

#include <windows.h>
#include <audioclient.h>
#include <avrt.h>
#include <mmdeviceapi.h>
#include <functiondiscoverykeys_devpkey.h>
#include <ksmedia.h>
#include "ComPtr.hpp"

#include <algorithm>
#include <atomic>
#include <cstring>
#include <thread>
#include <vector>
#include <cwchar>

template <class T> using ComPtr = SljComPtr<T>;

namespace sljukebox {
namespace {
constexpr UINT32 sampleRate = 48000;
constexpr UINT32 channels = 2;
constexpr std::size_t queueFrames = sampleRate * 2;

// The playback core always supplies 48 kHz stereo float. In shared mode the
// Windows audio engine can convert this format to the endpoint's native mix
// format when AUTOCONVERTPCM and SRC_DEFAULT_QUALITY are requested.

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
    // Single-producer/single-consumer ring; the render thread never waits on a mutex.
    std::vector<float> queue = std::vector<float>(queueFrames * channels);
    std::atomic<std::uint64_t> writeFrame{0};
    std::atomic<std::uint64_t> readFrame{0};
    UINT32 bufferFrames = 0;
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
        writeFrame.store(0, std::memory_order_relaxed);
        readFrame.store(0, std::memory_order_relaxed);
        bufferFrames = 0;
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
            UINT32 const endpointBufferFrames = bufferFrames;
            available = endpointBufferFrames > padding ? endpointBufferFrames - padding : 0;
            if (!available) continue;

            BYTE* destination = nullptr;
            hr = render->GetBuffer(available, &destination);
            if (FAILED(hr)) {
                fail(hrMessage(L"IAudioRenderClient::GetBuffer", hr));
                break;
            }
            auto* output = reinterpret_cast<float*>(destination);
            std::uint64_t const read = readFrame.load(std::memory_order_relaxed);
            std::uint64_t const write = writeFrame.load(std::memory_order_acquire);
            std::size_t const copied = std::min<std::uint64_t>(available, write - read);
            std::size_t const offset = static_cast<std::size_t>(read % queueFrames);
            std::size_t const first = std::min(copied, queueFrames - offset);
            std::memcpy(output, queue.data() + offset * channels,
                first * channels * sizeof(float));
            if (copied > first)
                std::memcpy(output + first * channels, queue.data(),
                    (copied - first) * channels * sizeof(float));
            readFrame.store(read + copied, std::memory_order_release);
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

bool WasapiOutput::start(std::wstring const& endpointName) {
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
    if (endpointName.empty()) {
        hr = enumerator->GetDefaultAudioEndpoint(eRender, eMultimedia, &device);
    } else {
        // Match the friendly Windows playback-device name, e.g. "CABLE Input".
        ComPtr<IMMDeviceCollection> devices;
        hr = enumerator->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, &devices);
        UINT count = 0;
        if (SUCCEEDED(hr)) hr = devices->GetCount(&count);
        bool found = false;
        std::wstring availableDevices;
        for (UINT i = 0; SUCCEEDED(hr) && i < count && !found; ++i) {
            ComPtr<IMMDevice> candidate;
            if (FAILED(devices->Item(i, &candidate))) continue;

            // Accept either the user-facing playback name or the stable WASAPI
            // endpoint ID. GetDevice() only accepts the latter, never a name.
            LPWSTR endpointId = nullptr;
            HRESULT idResult = candidate->GetId(&endpointId);
            bool idMatches = SUCCEEDED(idResult) && endpointId &&
                CompareStringOrdinal(endpointId, -1, endpointName.c_str(), -1, TRUE) == CSTR_EQUAL;
            if (SUCCEEDED(idResult) && endpointId) CoTaskMemFree(endpointId);

            ComPtr<IPropertyStore> properties;
            PROPVARIANT name;
            PropVariantInit(&name);
            bool nameMatches = false;
            if (SUCCEEDED(candidate->OpenPropertyStore(STGM_READ, &properties))) {
                HRESULT nameResult = properties->GetValue(PKEY_Device_FriendlyName, &name);
                if (SUCCEEDED(nameResult) && name.vt == VT_LPWSTR && name.pwszVal) {
                    std::wstring const friendlyName = name.pwszVal;
                    // Windows/driver versions may append a vendor description
                    // to the friendly name, e.g. "CABLE Input (VB-Audio Virtual Cable)".
                    // Accept that suffix, but not unrelated names such as "CABLE In 16ch".
                    int const selectedLength = static_cast<int>(endpointName.size());
                    bool const exactMatch = CompareStringOrdinal(
                        friendlyName.c_str(), -1, endpointName.c_str(), -1, TRUE) == CSTR_EQUAL;
                    bool const describedMatch = friendlyName.size() > endpointName.size() + 2 &&
                        CompareStringOrdinal(friendlyName.c_str(), selectedLength,
                            endpointName.c_str(), selectedLength, TRUE) == CSTR_EQUAL &&
                        friendlyName[endpointName.size()] == L' ' &&
                        friendlyName[endpointName.size() + 1] == L'(';
                    nameMatches = exactMatch || describedMatch;

                    if (!availableDevices.empty()) availableDevices += L", ";
                    availableDevices += friendlyName;
                }
            }

            if (idMatches || nameMatches) {
                candidate->AddRef();
                device.Reset(candidate.Get());
                found = true;
            }
            PropVariantClear(&name);
        }
        if (SUCCEEDED(hr) && !found) {
            // A friendly name is not an endpoint ID. Do not pass it to
            // IMMDeviceEnumerator::GetDevice(), which would fail misleadingly.
            m_impl->lastError = L"Could not match an active Windows playback device named or identified as '" +
                endpointName + L"'. Active playback devices: " +
                (availableDevices.empty() ? L"(none enumerated)" : availableDevices) + L".";
            if (uninitializeCom) CoUninitialize();
            return false;
        }
        if (SUCCEEDED(hr) && found) hr = S_OK;
    }
    if (FAILED(hr)) {
        m_impl->lastError = endpointName.empty() ?
            hrMessage(L"Select default render endpoint", hr) :
            L"Could not find that active Windows playback device. Enter its exact name, e.g. CABLE Input.";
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

    // Request the decoder's canonical format and let the Windows shared-mode
    // audio engine resample / convert to the selected device's actual mix format.
    // This supports common 44.1 kHz, 48 kHz, 16/24-bit and multichannel devices.
    WAVEFORMATEX format{};
    format.wFormatTag = WAVE_FORMAT_IEEE_FLOAT;
    format.nChannels = channels;
    format.nSamplesPerSec = sampleRate;
    format.wBitsPerSample = 32;
    format.nBlockAlign = channels * sizeof(float);
    format.nAvgBytesPerSec = format.nSamplesPerSec * format.nBlockAlign;
    format.cbSize = 0;

    m_impl->event = CreateEventW(nullptr, FALSE, FALSE, nullptr);
    if (!m_impl->event) {
        m_impl->lastError = L"Could not create the WASAPI render event.";
        m_impl->client.Reset();
        if (uninitializeCom) CoUninitialize();
        return false;
    }

    constexpr REFERENCE_TIME duration = 1000000; // 100 ms
    constexpr DWORD streamFlags = AUDCLNT_STREAMFLAGS_EVENTCALLBACK |
        AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
    hr = m_impl->client->Initialize(AUDCLNT_SHAREMODE_SHARED,
        streamFlags, duration, 0, &format, nullptr);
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

    hr = m_impl->client->GetBufferSize(&m_impl->bufferFrames);
    if (FAILED(hr) || !m_impl->bufferFrames) {
        m_impl->lastError = hrMessage(L"GetBufferSize", hr);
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
    std::uint64_t const write = m_impl->writeFrame.load(std::memory_order_relaxed);
    std::uint64_t const read = m_impl->readFrame.load(std::memory_order_acquire);
    std::uint64_t const used = write - read;
    if (used > queueFrames || frames > queueFrames - used) return false;
    std::size_t const offset = static_cast<std::size_t>(write % queueFrames);
    std::size_t const first = std::min(frames, queueFrames - offset);
    std::memcpy(m_impl->queue.data() + offset * channels, samples,
        first * channels * sizeof(float));
    if (frames > first)
        std::memcpy(m_impl->queue.data(), samples + first * channels,
            (frames - first) * channels * sizeof(float));
    m_impl->writeFrame.store(write + frames, std::memory_order_release);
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
