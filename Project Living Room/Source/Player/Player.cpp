#include <windows.h>
#include <objbase.h>
#include <shellapi.h>
#include <shlobj.h>
#include <uxtheme.h>

#include "AudioOutput.h"
#include "Gamepad.h"
#include "libretro.h"

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdlib>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <map>
#include <sstream>
#include <span>
#include <string>
#include <thread>
#include <vector>

namespace {
namespace fs = std::filesystem;
using Clock = std::chrono::steady_clock;
constexpr unsigned RomResource = 100;
constexpr unsigned ConfigResource = 101;
constexpr unsigned LicenseResource = 102;
constexpr unsigned BiosResource = 103;

std::span<const char> resource(unsigned id) {
    auto entry = FindResourceW(nullptr, MAKEINTRESOURCEW(id), RT_RCDATA);
    if (!entry)
        return {};
    auto bytes = static_cast<const char*>(LockResource(LoadResource(nullptr, entry)));
    return bytes ? std::span(bytes, SizeofResource(nullptr, entry)) : std::span<const char>{};
}

std::wstring widen(std::string_view utf8) {
    if (utf8.empty())
        return {};
    const int size = MultiByteToWideChar(CP_UTF8, 0, utf8.data(), static_cast<int>(utf8.size()), nullptr, 0);
    std::wstring result(size, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, utf8.data(), static_cast<int>(utf8.size()), result.data(), size);
    return result;
}

std::map<std::string, std::string> settings;
std::string systemDirectory;
std::ostream* optionsOutput = nullptr;
retro_system_av_info gameFormat{};
bool gameFormatChanged = false;
retro_pixel_format pixelFormat = RETRO_PIXEL_FORMAT_RGB565;

void writeOptions(const retro_core_options_v2* options) {
    if (!optionsOutput || !options || !options->definitions)
        return;
    for (auto entry = options->definitions; entry->key; ++entry) {
        auto& out = *optionsOutput;
        out << entry->key << '\t' << (entry->desc ? entry->desc : entry->key) << '\t'
            << (entry->default_value ? entry->default_value : "");
        for (const auto& choice : entry->values) {
            if (!choice.value)
                break;
            out << '\t' << choice.value;
        }
        out << '\n';
    }
}

void writeLegacyOptions(const retro_variable* variables) {
    if (!optionsOutput || !variables)
        return;
    for (auto entry = variables; entry->key; ++entry) {
        if (!entry->value)
            continue;
        std::string_view definition(entry->value);
        const auto separator = definition.find(';');
        if (separator == std::string_view::npos)
            continue;
        auto choices = definition.substr(separator + 1);
        const auto first = choices.find_first_not_of(" \t");
        if (first == std::string_view::npos)
            continue;
        choices.remove_prefix(first);

        auto& out = *optionsOutput;
        out << entry->key << '\t' << definition.substr(0, separator) << '\t'
            << choices.substr(0, choices.find('|'));
        out << '\t';
        for (const char character : choices)
            out << (character == '|' ? '\t' : character);
        out << '\n';
    }
}

bool environment(unsigned command, void* data) {
    switch (command) {
    case RETRO_ENVIRONMENT_GET_CORE_OPTIONS_VERSION:
        *static_cast<unsigned*>(data) = 2;
        return true;
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS_V2:
        writeOptions(static_cast<retro_core_options_v2*>(data));
        return true;
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS_V2_INTL:
        writeOptions(static_cast<retro_core_options_v2_intl*>(data)->us);
        return true;
    case RETRO_ENVIRONMENT_SET_VARIABLES:
        writeLegacyOptions(static_cast<retro_variable*>(data));
        return true;
    case RETRO_ENVIRONMENT_GET_VARIABLE: {
        auto& variable = *static_cast<retro_variable*>(data);
        auto value = settings.find(variable.key);
        variable.value = value == settings.end() ? nullptr : value->second.c_str();
        return variable.value != nullptr;
    }
    case RETRO_ENVIRONMENT_GET_VARIABLE_UPDATE:
        *static_cast<bool*>(data) = false;
        return true;
    case RETRO_ENVIRONMENT_GET_INPUT_BITMASKS:
        return true;
    case RETRO_ENVIRONMENT_SET_PIXEL_FORMAT: {
        const auto requested = *static_cast<retro_pixel_format*>(data);
        if (requested != RETRO_PIXEL_FORMAT_RGB565 && requested != RETRO_PIXEL_FORMAT_XRGB8888)
            return false;
        pixelFormat = requested;
        return true;
    }
    case RETRO_ENVIRONMENT_SET_GEOMETRY:
        gameFormat.geometry = *static_cast<retro_game_geometry*>(data);
        return true;
    case RETRO_ENVIRONMENT_SET_SYSTEM_AV_INFO:
        gameFormat = *static_cast<retro_system_av_info*>(data);
        gameFormatChanged = true;
        return true;
    case RETRO_ENVIRONMENT_GET_SAVE_DIRECTORY:
    case RETRO_ENVIRONMENT_GET_SYSTEM_DIRECTORY:
        *static_cast<const char**>(data) = systemDirectory.empty() ? nullptr : systemDirectory.c_str();
        return !systemDirectory.empty();
    default:
        return false;
    }
}

class SystemDirectory {
public:
    ~SystemDirectory() {
        std::error_code error;
        if (!file.empty())
            fs::remove(file, error);
        if (!contentFile.empty())
            fs::remove(contentFile, error);
        if (!directory.empty())
            fs::remove(directory, error);
    }

    bool prepare(const std::string& name, std::span<const char> bios) {
        size_t expected = 0;
        if (name == "gba_bios.bin")
            expected = 16384;
        else if (name == "gbc_bios.bin")
            expected = 2304;
        else if (name == "gb_bios.bin" || name == "sgb_bios.bin")
            expected = 256;
        if (!expected || bios.size() != expected)
            return false;

        if (!prepareEmpty())
            return false;
        file = directory / name;

        std::ofstream output(file, std::ios::binary | std::ios::trunc);
        output.write(bios.data(), static_cast<std::streamsize>(bios.size()));
        output.close();
        return static_cast<bool>(output);
    }

    bool prepareContent(const std::string& name, std::span<const char> content) {
        if (!prepareEmpty())
            return false;
        contentFile = directory / name;
        std::ofstream output(contentFile, std::ios::binary | std::ios::trunc);
        output.write(content.data(), static_cast<std::streamsize>(content.size()));
        output.close();
        return static_cast<bool>(output);
    }

    bool prepareEmpty() {
        if (!directory.empty())
            return true;
        GUID id{};
        wchar_t suffix[39]{};
        if (FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id, suffix, std::size(suffix)))
            return false;

        std::error_code error;
        const auto temporary = fs::temp_directory_path(error);
        if (error)
            return false;
        auto path = temporary / (std::wstring(L"PLR-") + suffix);
        if (!fs::create_directory(path, error))
            return false;
        directory = std::move(path);
        const auto utf8 = directory.u8string();
        systemDirectory.assign(utf8.begin(), utf8.end());
        return true;
    }

private:
    fs::path directory;
    fs::path file;
    fs::path contentFile;
};

BITMAPINFO image{};
std::vector<uint32_t> pixels;
HWND gameWindow = nullptr;
bool bufferedPainting = false;

void video(const void* data, unsigned width, unsigned height, size_t pitch) {
    if (!data)
        return;
    image.bmiHeader.biWidth = static_cast<LONG>(width);
    image.bmiHeader.biHeight = -static_cast<LONG>(height);
    pixels.resize(static_cast<size_t>(width) * height);
    for (unsigned y = 0; y < height; ++y) {
        const auto rawRow = static_cast<const char*>(data) + y * pitch;
        if (pixelFormat == RETRO_PIXEL_FORMAT_XRGB8888) {
            std::memcpy(pixels.data() + y * width, rawRow, width * sizeof(uint32_t));
            continue;
        }
        const auto row = reinterpret_cast<const uint16_t*>(rawRow);
        for (unsigned x = 0; x < width; ++x) {
            const uint16_t color = row[x];
            const uint32_t red = (color >> 11) * 255 / 31;
            const uint32_t green = ((color >> 5) & 63) * 255 / 63;
            const uint32_t blue = (color & 31) * 255 / 31;
            pixels[y * width + x] = (red << 16) | (green << 8) | blue;
        }
    }
    InvalidateRect(gameWindow, nullptr, FALSE);
}

Gamepad* gamepad = nullptr;

void pollInput() {
    if (gamepad)
        gamepad->poll();
}

bool digitalInput(unsigned id) {
    constexpr std::array<int, 12> keys{
        'Z', VK_RSHIFT, VK_BACK, VK_RETURN, VK_UP, VK_DOWN, VK_LEFT, VK_RIGHT, 'X', 'A', 'Q', 'W'
    };
    return (id < keys.size() && (GetAsyncKeyState(keys[id]) & 0x8000) != 0) ||
        (gamepad && gamepad->button(id));
}

int16_t readInput(unsigned port, unsigned device, unsigned index, unsigned button) {
    if (port != 0 || !gameWindow || GetForegroundWindow() != gameWindow)
        return 0;
    if (device == RETRO_DEVICE_JOYPAD) {
        if (button != RETRO_DEVICE_ID_JOYPAD_MASK)
            return digitalInput(button);
        uint16_t buttons = 0;
        for (unsigned id = 0; id <= RETRO_DEVICE_ID_JOYPAD_R3; ++id) {
            if (digitalInput(id))
                buttons |= uint16_t{1} << id;
        }
        return static_cast<int16_t>(buttons);
    }
    if (device == RETRO_DEVICE_ANALOG) {
        if (index == RETRO_DEVICE_INDEX_ANALOG_BUTTON &&
            button != RETRO_DEVICE_ID_JOYPAD_L2 && button != RETRO_DEVICE_ID_JOYPAD_R2)
            return digitalInput(button) ? 32767 : 0;
        return gamepad ? gamepad->analog(index, button) : 0;
    }
    return 0;
}

void paintFrame(HDC dc, const RECT& area) {
    if (area.right <= 0 || area.bottom <= 0)
        return;

    HDC bufferDc = nullptr;
    auto buffer = bufferedPainting
        ? BeginBufferedPaint(dc, &area, BPBF_COMPATIBLEBITMAP, nullptr, &bufferDc) : nullptr;
    HDC frameDc = buffer ? bufferDc : dc;
    auto background = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
    if (pixels.empty()) {
        FillRect(frameDc, &area, background);
    } else {
        int width = image.bmiHeader.biWidth;
        int height = -image.bmiHeader.biHeight;
        double displayWidth = width;
#ifndef PLR_MGBA
        if (gameFormat.geometry.aspect_ratio > 0)
            displayWidth = height * static_cast<double>(gameFormat.geometry.aspect_ratio);
#endif
        double scale = std::min(area.right / displayWidth, double(area.bottom) / height);
        int shownWidth = static_cast<int>(displayWidth * scale);
        int shownHeight = static_cast<int>(height * scale);
        int left = (area.right - shownWidth) / 2;
        int top = (area.bottom - shownHeight) / 2;
        const RECT bars[] = {
            {0, 0, area.right, top}, {0, top + shownHeight, area.right, area.bottom},
            {0, top, left, top + shownHeight}, {left + shownWidth, top, area.right, top + shownHeight}
        };
        for (const auto& bar : bars)
            FillRect(frameDc, &bar, background);
        SetStretchBltMode(frameDc, COLORONCOLOR);
        StretchDIBits(frameDc, left, top, shownWidth, shownHeight,
            0, 0, width, height, pixels.data(), &image, DIB_RGB_COLORS, SRCCOPY);
    }
    if (buffer)
        EndBufferedPaint(buffer, TRUE);
}

LRESULT CALLBACK windowProc(HWND window, UINT message, WPARAM key, LPARAM extra) {
    if (message == WM_CREATE) {
        bufferedPainting = SUCCEEDED(BufferedPaintInit());
        return 0;
    }
    if (message == WM_ERASEBKGND)
        return 1;
    if (message == WM_PAINT) {
        PAINTSTRUCT paint{};
        HDC dc = BeginPaint(window, &paint);
        RECT area{};
        GetClientRect(window, &area);
        paintFrame(dc, area);
        EndPaint(window, &paint);
        return 0;
    }
    if (message == WM_KEYDOWN && key == VK_ESCAPE) {
        DestroyWindow(window);
        return 0;
    }
    if (message == WM_KEYDOWN && key == VK_F1) {
        auto notice = resource(LicenseResource);
        auto text = notice.empty() ? std::wstring{} : widen(std::string_view(notice.data(), notice.size()));
        auto end = text.find(L"Complete notices follow.");
        if (end != std::wstring::npos)
            text.resize(end);
        MessageBoxW(window, text.c_str(), L"Third-party licenses", MB_OK);
        return 0;
    }
    if (message == WM_DESTROY) {
        PostQuitMessage(0);
        return 0;
    }
    if (message == WM_NCDESTROY && bufferedPainting) {
        BufferedPaintUnInit();
        bufferedPainting = false;
    }
    return DefWindowProcW(window, message, key, extra);
}

fs::path savePath() {
    wchar_t folder[MAX_PATH]{};
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, folder)))
        return {};
    return fs::path(folder) / L"Project Living Room" / L"Saves" / PLR_CORE_NAME /
        (widen(settings.at("player.gameId")) + L".sav");
}

void loadSave(const fs::path& path, std::span<char> memory) {
    std::ifstream input(path, std::ios::binary | std::ios::ate);
    const auto storedSize = input.tellg();
    if (storedSize > 0 && storedSize <= static_cast<std::streamoff>(memory.size())) {
        input.seekg(0);
        input.read(memory.data(), static_cast<std::streamsize>(storedSize));
    }
}

std::span<char> saveMemory() {
    auto data = static_cast<char*>(retro_get_memory_data(RETRO_MEMORY_SAVE_RAM));
    return data ? std::span(data, retro_get_memory_size(RETRO_MEMORY_SAVE_RAM)) : std::span<char>{};
}

bool writeSave(const fs::path& path, std::span<char> memory) {
    std::error_code error;
    fs::create_directories(path.parent_path(), error);
    if (error)
        return false;
    fs::path temporary = path;
    temporary += L"." + std::to_wstring(GetCurrentProcessId()) + L".tmp";
    std::ofstream output(temporary, std::ios::binary | std::ios::trunc);
    output.write(memory.data(), static_cast<std::streamsize>(memory.size()));
    output.close();
    bool saved = output && MoveFileExW(temporary.c_str(), path.c_str(), MOVEFILE_REPLACE_EXISTING);
    if (!saved)
        fs::remove(temporary, error);
    return saved;
}

int fail(const wchar_t* text) {
    MessageBoxW(nullptr, text, L"Project Living Room Player", MB_OK | MB_ICONERROR);
    return 1;
}
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE, PWSTR, int show) {
    int count = 0;
    auto args = CommandLineToArgvW(GetCommandLineW(), &count);
    if (count == 3 && std::wstring_view(args[1]) == L"--options") {
        std::ofstream output(fs::path(args[2]), std::ios::binary);
        LocalFree(args);
        optionsOutput = &output;
        retro_set_environment(environment);
        return output && output.tellp() > 0 ? 0 : 1;
    }
    LocalFree(args);

    auto rom = resource(RomResource);
    auto config = resource(ConfigResource);
    if (rom.empty() || config.empty())
        return fail(L"This is a player template. Open a ROM in Project Living Room and create an EXE.");

    std::istringstream lines(std::string(config.data(), config.size()));
    for (std::string line; std::getline(lines, line);) {
        auto tab = line.find('\t');
        if (tab != std::string::npos)
            settings.emplace(line.substr(0, tab), line.substr(tab + 1));
    }
    if (settings["player.gameId"].size() != 64 ||
        settings["player.gameId"].find_first_not_of("0123456789ABCDEF") != std::string::npos)
        return fail(L"The game settings are incomplete.");

    SystemDirectory firmware;
#ifdef PLR_MGBA
    const auto bios = resource(BiosResource);
    const auto& biosName = settings["player.bios"];
    if (bios.empty() != biosName.empty() || (!bios.empty() && !firmware.prepare(biosName, bios)))
        return fail(L"The embedded BIOS could not be prepared for mGBA.");
    settings["mgba_use_bios"] = bios.empty() ? "OFF" : "ON";
#else
    if (!firmware.prepareEmpty())
        return fail(L"The system directory could not be prepared for " PLR_CORE_NAME L".");
#endif

    Gamepad input;
    input.initialize();
    gamepad = &input;
    retro_set_environment(environment);
    retro_set_video_refresh(video);
    retro_set_audio_sample([](int16_t left, int16_t right) {
        const int16_t stereo[]{left, right};
        writeAudio(stereo, 1);
    });
    retro_set_audio_sample_batch(writeAudio);
    retro_set_input_poll(pollInput);
    retro_set_input_state(readInput);
    retro_init();
    retro_set_controller_port_device(0, RETRO_DEVICE_JOYPAD);

    const auto& extension = settings["player.extension"];
    if (extension.size() < 2 || extension.size() > 8 || extension.front() != '.'
        || extension.find_first_not_of("abcdefghijklmnopqrstuvwxyz0123456789", 1) != std::string::npos) {
        retro_deinit();
        return fail(L"The embedded cartridge file type is invalid.");
    }
    const std::string contentName = "game" + extension;
    std::string contentPath = contentName;
    retro_system_info info{};
    retro_get_system_info(&info);
    if (info.need_fullpath) {
        if (!firmware.prepareContent(contentName, rom)) {
            retro_deinit();
            return fail(L"The embedded cartridge could not be prepared.");
        }
        contentPath = systemDirectory + "/" + contentName;
    }
    retro_game_info game{contentPath.c_str(),
        info.need_fullpath ? nullptr : rom.data(), info.need_fullpath ? 0 : rom.size(), nullptr};
    if (!retro_load_game(&game)) {
        retro_deinit();
        return fail(PLR_CORE_NAME L" could not open the embedded ROM.");
    }
    retro_get_system_av_info(&gameFormat);
    image.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    image.bmiHeader.biPlanes = 1;
    image.bmiHeader.biBitCount = 32;
    image.bmiHeader.biCompression = BI_RGB;

    const bool fullscreen = settings["player.display"] == "Fullscreen";
    const int scale = std::clamp(std::atoi(settings["player.scale"].c_str()), 1, 4);
    const DWORD style = fullscreen ? WS_POPUP : WS_OVERLAPPEDWINDOW;
    RECT size{0, 0, static_cast<LONG>(gameFormat.geometry.base_width * scale),
        static_cast<LONG>(gameFormat.geometry.base_height * scale)};
    AdjustWindowRect(&size, style, FALSE);
    WNDCLASSW cls{};
    cls.lpfnWndProc = windowProc;
    cls.hInstance = instance;
    cls.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    cls.lpszClassName = L"ProjectLivingRoomPlayer";
    RegisterClassW(&cls);
    auto title = widen(settings["player.title"]);
    gameWindow = CreateWindowExW(0, cls.lpszClassName, title.empty() ? L"Project Living Room" : title.c_str(),
        style, fullscreen ? 0 : CW_USEDEFAULT, fullscreen ? 0 : CW_USEDEFAULT,
        fullscreen ? GetSystemMetrics(SM_CXSCREEN) : size.right - size.left,
        fullscreen ? GetSystemMetrics(SM_CYSCREEN) : size.bottom - size.top,
        nullptr, nullptr, instance, nullptr);
    if (!gameWindow) {
        retro_unload_game();
        retro_deinit();
        return fail(L"The game window could not be opened.");
    }

    const auto save = savePath();
    auto initialMemory = saveMemory();
    if (!save.empty() && !initialMemory.empty())
        loadSave(save, initialMemory);
    std::vector<char> lastSave(initialMemory.begin(), initialMemory.end());
    auto flush = [&] {
        auto memory = saveMemory();
        if (!save.empty() && !memory.empty() && !std::ranges::equal(memory, lastSave) && writeSave(save, memory))
            lastSave.assign(memory.begin(), memory.end());
    };

    ShowWindow(gameWindow, fullscreen ? SW_SHOW : show);
    openAudio(static_cast<unsigned>(gameFormat.timing.sample_rate));
    MSG message{};
    bool running = true;
    auto nextFrame = Clock::now();
    auto nextSave = nextFrame + std::chrono::seconds(2);
    while (running) {
        while (PeekMessageW(&message, nullptr, 0, 0, PM_REMOVE)) {
            if (message.message == WM_QUIT) {
                running = false;
                break;
            }
            TranslateMessage(&message);
            DispatchMessageW(&message);
        }
        if (!running)
            break;
        retro_run();
        if (gameFormatChanged) {
            openAudio(static_cast<unsigned>(gameFormat.timing.sample_rate));
            gameFormatChanged = false;
        }
        const auto now = Clock::now();
        if (now >= nextSave) {
            flush();
            nextSave = now + std::chrono::seconds(2);
        }
        nextFrame += std::chrono::duration_cast<Clock::duration>(
            std::chrono::duration<double>(1.0 / std::max(1.0, gameFormat.timing.fps)));
        if (nextFrame < now - std::chrono::milliseconds(100))
            nextFrame = now;
        std::this_thread::sleep_until(nextFrame);
    }
    flush();
    closeAudio();
    retro_unload_game();
    retro_deinit();
    return 0;
}
