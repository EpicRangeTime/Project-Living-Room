#include "AudioOutput.h"

#include <windows.h>
#include <audioclient.h>
#include <audiopolicy.h>
#include <mmdeviceapi.h>

#include <algorithm>
#include <chrono>
#include <cstring>

namespace {
using Clock = std::chrono::steady_clock;

// Keep this ID stable across player templates and releases to retain the mixer settings.
constexpr GUID GameAudioSession{0x30439a07, 0xdedd, 0x49aa, {0xbe, 0x35, 0xf6, 0x97, 0xb3, 0x87, 0xf8, 0x60}};
constexpr unsigned Channels = 2;
constexpr unsigned BytesPerFrame = Channels * sizeof(std::int16_t);
constexpr REFERENCE_TIME BufferDuration = 800000; // 80 ms in 100 ns units

template<typename T>
class ComRef {
public:
    ComRef() = default;
    ~ComRef() { reset(); }
    ComRef(const ComRef&) = delete;
    ComRef& operator=(const ComRef&) = delete;

    T* operator->() const { return value; }
    explicit operator bool() const { return value != nullptr; }
    T** out() { return &value; }

    void reset() {
        if (value) {
            value->Release();
            value = nullptr;
        }
    }

private:
    T* value = nullptr;
};

ComRef<IAudioClient> client;
ComRef<IAudioRenderClient> renderer;
unsigned sampleRate = 0;
UINT32 bufferCapacity = 0;
bool started = false;
bool comInitialized = false;
Clock::time_point retryAfter{};

void disconnect() {
    if (started)
        client->Stop();
    started = false;
    renderer.reset();
    client.reset();
}

bool connect() {
    ComRef<IMMDeviceEnumerator> enumerator;
    ComRef<IMMDevice> endpoint;
    if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_INPROC_SERVER,
            IID_PPV_ARGS(enumerator.out()))) ||
        FAILED(enumerator->GetDefaultAudioEndpoint(eRender, eMultimedia, endpoint.out())) ||
        FAILED(endpoint->Activate(__uuidof(IAudioClient), CLSCTX_INPROC_SERVER, nullptr,
            reinterpret_cast<void**>(client.out()))))
        return false;

    WAVEFORMATEX format{WAVE_FORMAT_PCM, Channels, sampleRate, sampleRate * BytesPerFrame,
        BytesPerFrame, 16, 0};
    constexpr DWORD flags = AUDCLNT_STREAMFLAGS_CROSSPROCESS | AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM |
        AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY;
    if (FAILED(client->Initialize(AUDCLNT_SHAREMODE_SHARED, flags, BufferDuration, 0,
            &format, &GameAudioSession)) ||
        FAILED(client->GetBufferSize(&bufferCapacity)) ||
        FAILED(client->GetService(IID_PPV_ARGS(renderer.out()))))
        return false;

    ComRef<IAudioSessionControl> session;
    if (SUCCEEDED(client->GetService(IID_PPV_ARGS(session.out()))))
        session->SetDisplayName(L"Project Living Room", nullptr);
    return true;
}

void scheduleReconnect() {
    disconnect();
    retryAfter = Clock::now() + std::chrono::seconds(1);
}
}

void openAudio(unsigned rate) {
    if (rate == sampleRate)
        return;
    disconnect();
    sampleRate = rate;
    retryAfter = {};
    if (sampleRate && !comInitialized)
        comInitialized = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED));
}

void closeAudio() {
    disconnect();
    sampleRate = 0;
    if (comInitialized) {
        CoUninitialize();
        comInitialized = false;
    }
}

std::size_t writeAudio(const std::int16_t* samples, std::size_t frames) {
    if (!frames || !sampleRate || !comInitialized)
        return frames;
    if (!renderer) {
        if (Clock::now() < retryAfter)
            return frames;
        if (!connect()) {
            scheduleReconnect();
            return frames;
        }
    }

    UINT32 padding = 0;
    if (FAILED(client->GetCurrentPadding(&padding))) {
        scheduleReconnect();
        return frames;
    }

    const auto available = bufferCapacity - std::min(padding, bufferCapacity);
    const auto count = static_cast<UINT32>(std::min<std::size_t>(frames, available));
    if (!count)
        return frames;

    BYTE* buffer = nullptr;
    if (FAILED(renderer->GetBuffer(count, &buffer))) {
        scheduleReconnect();
        return frames;
    }
    std::memcpy(buffer, samples, static_cast<std::size_t>(count) * BytesPerFrame);
    if (FAILED(renderer->ReleaseBuffer(count, 0))) {
        scheduleReconnect();
        return frames;
    }

    // Queue about two frames of emulator audio before the endpoint starts consuming samples.
    if (!started && padding + count >= std::min(bufferCapacity, sampleRate / 30)) {
        if (SUCCEEDED(client->Start()))
            started = true;
        else
            scheduleReconnect();
    }
    return frames;
}
