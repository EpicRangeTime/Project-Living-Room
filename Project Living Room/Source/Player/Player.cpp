#include <windows.h>
#include <objbase.h>
#include <shellapi.h>
#include <shlobj.h>
#include <uxtheme.h>

#include "AudioOutput.h"
#include "Gamepad.h"
#include "ShaderRenderer.h"
#include "libretro.h"
#ifdef PLR_MAME
#include "ArcadeCore.h"
#define PLR_RETRO(function) arcade::function
#else
#define PLR_RETRO(function) function
#endif

#include <algorithm>
#include <array>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <cstdarg>
#include <cstdio>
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
constexpr unsigned ShaderResource = 105;
#ifdef PLR_MAME
constexpr unsigned ArcadeCoreResource = 104;
std::string arcadeSaveDirectory;
unsigned arcadeRotation = 0;
#endif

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

template<typename Definition>
void writeOptions(const Definition* definitions) {
    if (!optionsOutput || !definitions)
        return;
    for (auto entry = definitions; entry->key; ++entry) {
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

#ifdef PLR_MAME
void logArcade(retro_log_level, const char* format, ...) {
    va_list arguments;
    va_start(arguments, format);
    std::vfprintf(stderr, format, arguments);
    va_end(arguments);
}
#endif

bool environment(unsigned command, void* data) {
    switch (command) {
    case RETRO_ENVIRONMENT_GET_CORE_OPTIONS_VERSION:
        *static_cast<unsigned*>(data) = 2;
        return true;
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS_V2:
        writeOptions(static_cast<retro_core_options_v2*>(data)->definitions);
        return true;
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS_V2_INTL: {
        const auto* options = static_cast<const retro_core_options_v2_intl*>(data)->us;
        if (options)
            writeOptions(options->definitions);
        return true;
    }
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS:
        writeOptions(static_cast<retro_core_option_definition*>(data));
        return true;
    case RETRO_ENVIRONMENT_SET_CORE_OPTIONS_INTL:
        writeOptions(static_cast<retro_core_options_intl*>(data)->us);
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
        if (requested != RETRO_PIXEL_FORMAT_RGB565 && requested != RETRO_PIXEL_FORMAT_XRGB8888
            && requested != RETRO_PIXEL_FORMAT_0RGB1555)
            return false;
        pixelFormat = requested;
        return true;
    }
#ifdef PLR_MAME
    case RETRO_ENVIRONMENT_GET_LOG_INTERFACE:
        static_cast<retro_log_callback*>(data)->log = logArcade;
        return true;
    case RETRO_ENVIRONMENT_SET_ROTATION:
        arcadeRotation = *static_cast<unsigned*>(data) % 4;
        return true;
#endif
    case RETRO_ENVIRONMENT_SET_GEOMETRY:
        gameFormat.geometry = *static_cast<retro_game_geometry*>(data);
        return true;
    case RETRO_ENVIRONMENT_SET_SYSTEM_AV_INFO:
        gameFormat = *static_cast<retro_system_av_info*>(data);
        gameFormatChanged = true;
        return true;
    case RETRO_ENVIRONMENT_GET_SAVE_DIRECTORY:
#ifdef PLR_MAME
        *static_cast<const char**>(data) = arcadeSaveDirectory.c_str();
        return !arcadeSaveDirectory.empty();
#endif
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
#ifdef PLR_MAME
        if (!coreFile.empty())
            fs::remove(coreFile, error);
#endif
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

#ifdef PLR_MAME
    bool prepareArcadeCore(std::span<const char> bytes) {
        if (bytes.empty() || !prepareEmpty())
            return false;

        coreFile = directory / L"arcade_libretro.dll";
        std::ofstream output(coreFile, std::ios::binary | std::ios::trunc);
        output.write(bytes.data(), static_cast<std::streamsize>(bytes.size()));
        output.close();
        return output && arcade::loadCore(coreFile.c_str());
    }
#endif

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
#ifdef PLR_MAME
    fs::path coreFile;
#endif
};

BITMAPINFO image{};
std::vector<uint32_t> pixels;
HWND gameWindow = nullptr;
bool bufferedPainting = false;
std::unique_ptr<ShaderRenderer> shader;
size_t videoFrame = 0;

uint32_t expandPixel(uint16_t color) {
    const bool rgb565 = pixelFormat == RETRO_PIXEL_FORMAT_RGB565;
    const uint32_t red = ((color >> (rgb565 ? 11 : 10)) & 31) * 255 / 31;
    const uint32_t green = rgb565 ? ((color >> 5) & 63) * 255 / 63 : ((color >> 5) & 31) * 255 / 31;
    const uint32_t blue = (color & 31) * 255 / 31;
    return (red << 16) | (green << 8) | blue;
}

void video(const void* data, unsigned width, unsigned height, size_t pitch) {
    ++videoFrame;
    if (!data) {
        if (shader && !pixels.empty())
            InvalidateRect(gameWindow, nullptr, FALSE);
        return;
    }

    unsigned rotation = 0;
#ifdef PLR_MAME
    rotation = arcadeRotation;
#endif
    const unsigned outputWidth = rotation % 2 ? height : width;
    const unsigned outputHeight = rotation % 2 ? width : height;
    image.bmiHeader.biWidth = static_cast<LONG>(outputWidth);
    image.bmiHeader.biHeight = -static_cast<LONG>(outputHeight);
    pixels.resize(static_cast<size_t>(outputWidth) * outputHeight);
    for (unsigned y = 0; y < height; ++y) {
        const auto row = static_cast<const char*>(data) + y * pitch;
        if (rotation == 0 && pixelFormat == RETRO_PIXEL_FORMAT_XRGB8888) {
            std::memcpy(pixels.data() + y * width, row, width * sizeof(uint32_t));
            continue;
        }
        for (unsigned x = 0; x < width; ++x) {
            size_t destination;
            switch (rotation) {
            case 1: destination = (width - 1 - x) * static_cast<size_t>(outputWidth) + y; break;
            case 2: destination = (height - 1 - y) * static_cast<size_t>(outputWidth) + width - 1 - x; break;
            case 3: destination = x * static_cast<size_t>(outputWidth) + height - 1 - y; break;
            default: destination = y * static_cast<size_t>(outputWidth) + x; break;
            }
            pixels[destination] = pixelFormat == RETRO_PIXEL_FORMAT_XRGB8888
                ? reinterpret_cast<const uint32_t*>(row)[x]
                : expandPixel(reinterpret_cast<const uint16_t*>(row)[x]);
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

RECT gameViewport(const RECT& area, int width, int height) {
    if (width <= 0 || height <= 0)
        return area;

    double displayWidth = width;
#ifndef PLR_MGBA
    if (gameFormat.geometry.aspect_ratio > 0) {
        auto aspect = static_cast<double>(gameFormat.geometry.aspect_ratio);
#ifdef PLR_MAME
        if (arcadeRotation % 2)
            aspect = 1 / aspect;
#endif
        displayWidth = height * aspect;
    }
#endif
    const double scale = std::min(area.right / displayWidth, double(area.bottom) / height);
    const int shownWidth = std::max(1, static_cast<int>(displayWidth * scale));
    const int shownHeight = std::max(1, static_cast<int>(height * scale));
    const int left = (area.right - shownWidth) / 2;
    const int top = (area.bottom - shownHeight) / 2;
    return {left, top, left + shownWidth, top + shownHeight};
}

void paintFrame(HDC dc, const RECT& area) {
    if (area.right <= 0 || area.bottom <= 0)
        return;
    const int width = image.bmiHeader.biWidth;
    const int height = -image.bmiHeader.biHeight;
    const RECT viewport = gameViewport(area, width, height);
    if (shader) {
        shader->draw(area, viewport, pixels, width, height, videoFrame, gameFormat.timing.fps);
        return;
    }

    HDC bufferDc = nullptr;
    auto buffer = bufferedPainting
        ? BeginBufferedPaint(dc, &area, BPBF_COMPATIBLEBITMAP, nullptr, &bufferDc) : nullptr;
    HDC frameDc = buffer ? bufferDc : dc;
    auto background = static_cast<HBRUSH>(GetStockObject(BLACK_BRUSH));
    if (pixels.empty()) {
        FillRect(frameDc, &area, background);
    } else {
        const RECT bars[] = {
            {0, 0, area.right, viewport.top}, {0, viewport.bottom, area.right, area.bottom},
            {0, viewport.top, viewport.left, viewport.bottom},
            {viewport.right, viewport.top, area.right, viewport.bottom}
        };
        for (const auto& bar : bars)
            FillRect(frameDc, &bar, background);
        SetStretchBltMode(frameDc, COLORONCOLOR);
        StretchDIBits(frameDc, viewport.left, viewport.top, viewport.right - viewport.left,
            viewport.bottom - viewport.top, 0, 0, width, height, pixels.data(), &image, DIB_RGB_COLORS, SRCCOPY);
    }
    if (buffer)
        EndBufferedPaint(buffer, TRUE);
}

void warnShader(HWND window, const std::exception& error) {
    const auto message = widen(error.what()) + L"\n\nThe game will continue with shaders off.";
    MessageBoxW(window, message.c_str(), L"Shader unavailable", MB_OK | MB_ICONWARNING);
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
        std::string failure;
        try {
            paintFrame(dc, area);
        } catch (const std::exception& error) {
            failure = error.what();
            shader.reset();
            paintFrame(dc, area);
        }
        EndPaint(window, &paint);
        if (!failure.empty())
            warnShader(window, std::runtime_error(failure));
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
        if (shader) {
            text += L"\n\nlibrashader 0.12.0, Mozilla Public License 2.0.\n"
                L"Upstream source: https://github.com/SnowflakePowered/librashader/tree/librashader-v0.12.0\n"
                L"Shader notices, runtime license, and source patch: ";
            text += shader->noticesDirectory();
        }
        MessageBoxW(window, text.c_str(), L"Third-party licenses", MB_OK);
        return 0;
    }
    if (message == WM_DESTROY) {
        shader.reset();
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
    auto data = static_cast<char*>(PLR_RETRO(retro_get_memory_data)(RETRO_MEMORY_SAVE_RAM));
    return data ? std::span(data, PLR_RETRO(retro_get_memory_size)(RETRO_MEMORY_SAVE_RAM)) : std::span<char>{};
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
#ifdef PLR_MAME
    if (count == 5 && std::wstring_view(args[1]) == L"--options") {
        std::ofstream output(fs::path(args[2]), std::ios::binary);
        const std::wstring_view wideVersion(args[4]);
        const std::string version(wideVersion.begin(), wideVersion.end());
        const bool loaded = arcade::loadCore(args[3]) && arcade::hasVersion(version);
        LocalFree(args);
        if (!loaded)
            return 1;
        optionsOutput = &output;
        arcade::retro_set_environment(environment);
        arcade::unloadCore();
        return output ? 0 : 1;
    }
#else
    if (count == 3 && std::wstring_view(args[1]) == L"--options") {
        std::ofstream output(fs::path(args[2]), std::ios::binary);
        LocalFree(args);
        optionsOutput = &output;
        PLR_RETRO(retro_set_environment)(environment);
        return output && output.tellp() > 0 ? 0 : 1;
    }
#endif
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

#ifdef PLR_MAME
    if (!firmware.prepareArcadeCore(resource(ArcadeCoreResource)))
        return fail(L"The embedded MAME core could not be loaded.");
    struct ArcadeCoreCleanup {
        ~ArcadeCoreCleanup() { arcade::unloadCore(); }
    } arcadeCoreCleanup;
    if (!arcade::hasVersion(settings["player.mameVersion"]))
        return fail(L"The embedded MAME core does not match the selected ROM-set revision.");

    if (settings["player.mameVersion"] == "b713018") {
        settings["mame2003-plus_input_interface"] = "retropad";
        settings["mame2003-plus_skip_disclaimer"] = "disabled";
        settings["mame2003-plus_skip_warnings"] = "disabled";
    } else {
        const std::string corePrefix = settings["player.mameVersion"] == "0.174" ? "mame2016_" : "mame_";
        // MAME uses the parent directory as the system name unless arcade ZIPs use the ROM media type.
        settings[corePrefix + "media_type"] = "rom";
        settings[corePrefix + "softlists_enable"] = "disabled";
        settings[corePrefix + "mouse_enable"] = "disabled";
    }

    const auto save = savePath();
    const auto saveDirectory = save.parent_path() / widen(settings["player.mameVersion"]) / widen(settings["player.arcadeSet"]);
    std::error_code saveError;
    if (save.empty() || (!fs::create_directories(saveDirectory, saveError) && saveError))
        return fail(L"The MAME save directory could not be created.");
    const auto saveUtf8 = saveDirectory.u8string();
    arcadeSaveDirectory.assign(saveUtf8.begin(), saveUtf8.end());
#endif

    Gamepad input;
    input.initialize();
    gamepad = &input;
    PLR_RETRO(retro_set_environment)(environment);
    PLR_RETRO(retro_set_video_refresh)(video);
    PLR_RETRO(retro_set_audio_sample)([](int16_t left, int16_t right) {
        const int16_t stereo[]{left, right};
        writeAudio(stereo, 1);
    });
    PLR_RETRO(retro_set_audio_sample_batch)(writeAudio);
    PLR_RETRO(retro_set_input_poll)(pollInput);
    PLR_RETRO(retro_set_input_state)(readInput);
    PLR_RETRO(retro_init)();
    PLR_RETRO(retro_set_controller_port_device)(0, RETRO_DEVICE_JOYPAD);

    const auto& extension = settings["player.extension"];
    if (extension.size() < 2 || extension.size() > 8 || extension.front() != '.'
        || extension.find_first_not_of("abcdefghijklmnopqrstuvwxyz0123456789", 1) != std::string::npos) {
        PLR_RETRO(retro_deinit)();
        return fail(L"The embedded cartridge file type is invalid.");
    }
#ifdef PLR_MAME
    const auto& setName = settings["player.arcadeSet"];
    if (extension != ".zip" || setName.empty() || setName.size() > 64
        || setName.find_first_not_of("abcdefghijklmnopqrstuvwxyz0123456789_") != std::string::npos) {
        PLR_RETRO(retro_deinit)();
        return fail(L"The embedded MAME set name is invalid.");
    }
    const std::string contentName = setName + extension;
#else
    const std::string contentName = "game" + extension;
#endif
    std::string contentPath = contentName;
    retro_system_info info{};
    PLR_RETRO(retro_get_system_info)(&info);
    if (info.need_fullpath) {
        if (!firmware.prepareContent(contentName, rom)) {
            PLR_RETRO(retro_deinit)();
            return fail(L"The embedded cartridge could not be prepared.");
        }
#ifdef PLR_MAME
        auto path = (fs::path(widen(systemDirectory)) / contentName).u8string();
        contentPath.assign(path.begin(), path.end());
#else
        contentPath = systemDirectory + "/" + contentName;
#endif
    }
    retro_game_info game{contentPath.c_str(),
        info.need_fullpath ? nullptr : rom.data(), info.need_fullpath ? 0 : rom.size(), nullptr};
    if (!PLR_RETRO(retro_load_game)(&game)) {
        PLR_RETRO(retro_deinit)();
        return fail(PLR_CORE_NAME L" could not open the embedded ROM.");
    }
#ifdef PLR_GENESIS_PLUS_GX
    const unsigned padType = settings["player.segaPad"] == "3 button pad" ? 0 : 1;
    PLR_RETRO(retro_set_controller_port_device)(0, RETRO_DEVICE_SUBCLASS(RETRO_DEVICE_JOYPAD, padType));
#endif
    PLR_RETRO(retro_get_system_av_info)(&gameFormat);
    image.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    image.bmiHeader.biPlanes = 1;
    image.bmiHeader.biBitCount = 32;
    image.bmiHeader.biCompression = BI_RGB;

    const bool fullscreen = settings["player.display"] == "Fullscreen";
    const int scale = std::clamp(std::atoi(settings["player.scale"].c_str()), 1, 4);
    const DWORD style = fullscreen ? WS_POPUP : WS_OVERLAPPEDWINDOW;
    auto width = gameFormat.geometry.base_width;
    auto height = gameFormat.geometry.base_height;
#ifdef PLR_MAME
    if (arcadeRotation % 2)
        std::swap(width, height);
#endif
    RECT size{0, 0, static_cast<LONG>(width * scale), static_cast<LONG>(height * scale)};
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
        PLR_RETRO(retro_unload_game)();
        PLR_RETRO(retro_deinit)();
        return fail(L"The game window could not be opened.");
    }

#ifndef PLR_MAME
    const auto save = savePath();
#endif
    auto initialMemory = saveMemory();
    if (!save.empty() && !initialMemory.empty())
        loadSave(save, initialMemory);
    std::vector<char> lastSave(initialMemory.begin(), initialMemory.end());
    auto flush = [&] {
        auto memory = saveMemory();
        if (!save.empty() && !memory.empty() && !std::ranges::equal(memory, lastSave) && writeSave(save, memory))
            lastSave.assign(memory.begin(), memory.end());
    };

    const auto shaderPackage = resource(ShaderResource);
    if (!shaderPackage.empty()) {
        try {
            shader = std::make_unique<ShaderRenderer>(gameWindow, shaderPackage);
        } catch (const std::exception& error) {
            warnShader(gameWindow, error);
        }
    }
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
        PLR_RETRO(retro_run)();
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
    PLR_RETRO(retro_unload_game)();
    PLR_RETRO(retro_deinit)();
    return 0;
}
