#include "WasapiOutput.hpp"
#include "../obs-plugin/Decoder.hpp"

#include <windows.h>
#include <iostream>
#include <string>
#include <vector>

namespace {
std::string toUtf8(std::wstring const& value) {
    if (value.empty()) return {};
    int const size = WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS,
        value.data(), static_cast<int>(value.size()), nullptr, 0, nullptr, nullptr);
    if (size <= 0) return {};
    std::string result(static_cast<std::size_t>(size), '\0');
    if (!WideCharToMultiByte(CP_UTF8, WC_ERR_INVALID_CHARS, value.data(),
        static_cast<int>(value.size()), result.data(), size, nullptr, nullptr))
        return {};
    return result;
}
}

int wmain(int argc, wchar_t** argv) {
    if (argc != 2) {
        std::wcerr << L"Usage: sljukebox_audio_test.exe <local-audio-file>\n"
                   << L"Plays the file through the Windows default Multimedia output.\n";
        return 2;
    }

    HRESULT const com = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    if (FAILED(com) && com != RPC_E_CHANGED_MODE) {
        std::wcerr << L"COM initialization failed. HRESULT: 0x"
                   << std::hex << static_cast<unsigned long>(com) << L"\n";
        return 1;
    }

    int result = 0;
    {
        Decoder decoder;
        auto path = toUtf8(argv[1]);
        if (path.empty() || !decoder.open(path)) {
            std::wcerr << L"Could not open audio file. "
                       << (decoder.error.empty() ? L"Invalid file path." :
                           std::wstring(decoder.error.begin(), decoder.error.end())) << L"\n";
            result = 1;
        } else {
            sljukebox::WasapiOutput output;
            if (!output.start()) {
                std::wcerr << L"Could not start Windows audio output: "
                           << output.error() << L"\n";
                result = 1;
            } else {
                std::wcout << L"Playing through the Windows default Multimedia output.\n"
                           << L"Press Ctrl+C to stop.\n";
                constexpr std::size_t frames = 480;
                std::vector<float> pcm(frames * 2);
                while (output.running() && decoder.hasAudioAt(decoder.position)) {
                    decoder.render(pcm.data(), frames, 1.0);
                    while (output.running() && !output.write(pcm.data(), frames))
                        Sleep(2);
                    if (!output.running()) break;
                }
                if (!output.running()) {
                    std::wcerr << L"Audio output stopped: " << output.error() << L"\n";
                    result = 1;
                }
                output.stop();
            }
        }
    }

    if (SUCCEEDED(com)) CoUninitialize();
    return result;
}
