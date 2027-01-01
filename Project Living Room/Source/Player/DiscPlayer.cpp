#include <windows.h>
#include <shlobj.h>
#include <shobjidl.h>

#include <algorithm>
#include <array>
#include <cstdint>
#include <cstdio>
#include <filesystem>
#include <fstream>
#include <memory>
#include <stdexcept>
#include <string>
#include <string_view>
#include <type_traits>
#include <vector>

namespace {
namespace fs = std::filesystem;
constexpr std::int64_t FooterSize = 20;

std::string utf8(const fs::path& path) {
    const auto bytes = path.generic_u8string();
    return {bytes.begin(), bytes.end()};
}

struct RunDirectory {
    fs::path path;
    ~RunDirectory() {
        if (!path.empty()) {
            std::error_code error;
            fs::remove_all(path, error);
        }
    }
};

struct Progress {
    IProgressDialog* dialog = nullptr;
    bool com = SUCCEEDED(CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED));

    Progress() {
        if (com && SUCCEEDED(CoCreateInstance(CLSID_ProgressDialog, nullptr, CLSCTX_INPROC_SERVER,
            IID_IProgressDialog, reinterpret_cast<void**>(&dialog)))) {
            dialog->SetTitle(L"Project Living Room");
            dialog->SetLine(1, L"Preparing the game files…", FALSE, nullptr);
            dialog->StartProgressDialog(nullptr, nullptr, PROGDLG_AUTOTIME | PROGDLG_NOMINIMIZE, nullptr);
        }
    }
    ~Progress() {
        if (dialog) {
            dialog->StopProgressDialog();
            dialog->Release();
        }
        if (com)
            CoUninitialize();
    }
    void update(std::uint64_t done, std::uint64_t total) {
        if (!dialog)
            return;
        dialog->SetProgress64(done, total);
        if (dialog->HasUserCancelled())
            throw std::runtime_error("Game preparation was cancelled.");
    }
};

template<class T>
T readNumber(std::istream& file) {
    T value{};
    if (!file.read(reinterpret_cast<char*>(&value), sizeof(value)))
        throw std::runtime_error("The embedded archive is incomplete.");
    return value;
}

fs::path relative(std::string_view value) {
    if (value.empty() || value.find_first_of(":\\") != std::string_view::npos || value.find('\0') != std::string_view::npos)
        throw std::runtime_error("The embedded archive contains an invalid path.");
    auto name = fs::path(std::u8string(value.begin(), value.end()));
    if (name.has_root_path())
        throw std::runtime_error("The embedded archive contains an absolute path.");
    for (const auto& component : name) {
        const auto part = component.native();
        if (part.empty() || part.back() == L'.' || part.back() == L' ' ||
            part.find_first_of(L"<>\"|?*") != std::wstring::npos)
            throw std::runtime_error("The embedded archive contains an invalid path component.");
        auto stem = component.stem().native();
        if (!stem.empty()) {
            CharUpperBuffW(stem.data(), static_cast<DWORD>(stem.size()));
            if (stem == L"CON" || stem == L"AUX" || stem == L"NUL" || stem == L"PRN" ||
                (stem.size() == 4 && (stem.starts_with(L"COM") || stem.starts_with(L"LPT")) &&
                    stem.back() >= L'1' && stem.back() <= L'9'))
                throw std::runtime_error("The embedded archive contains a reserved filename.");
        }
    }
    return name;
}

void unpack(const fs::path& executable, RunDirectory& run) {
    std::ifstream input(executable, std::ios::binary | std::ios::ate);
    const auto size = static_cast<std::int64_t>(input.tellg());
    if (size < FooterSize)
        throw std::runtime_error("Create a disc game EXE from the Project Living Room injector.");
    const auto end = size - FooterSize;
    input.seekg(end);
    const auto start = readNumber<std::int64_t>(input);
    const auto count = readNumber<std::uint32_t>(input);
    std::array<char, 8> magic{};
    if (!input.read(magic.data(), magic.size()) ||
        std::string_view(magic.data(), magic.size()) != "PLRDISC1" ||
        start <= 0 || start >= end || count == 0 || count > 100000)
        throw std::runtime_error("The disc package is missing or damaged.");

    const auto temp = fs::temp_directory_path();
    if (fs::space(temp).available < static_cast<std::uint64_t>(size - start))
        throw std::runtime_error("There is not enough free space in your Windows temporary folder for this game.");

    GUID guid{};
    wchar_t name[39]{};
    if (FAILED(CoCreateGuid(&guid)) || !StringFromGUID2(guid, name, 39))
        throw std::runtime_error("Could not create a game session.");
    const auto path = temp / (std::wstring(L"PLR-Disc-") + name);
    if (!fs::create_directory(path))
        throw std::runtime_error("Could not create the temporary game folder.");
    run.path = path;

    Progress progress;
    std::vector<char> buffer(1024 * 1024);
    input.seekg(start);
    auto position = start;
    for (std::uint32_t i = 0; i < count; ++i) {
        const auto pathSize = readNumber<std::uint32_t>(input);
        const auto length = readNumber<std::int64_t>(input);
        position += 12;
        if (pathSize == 0 || pathSize > 2048 || length < 0 ||
            static_cast<std::int64_t>(pathSize) > end - position || length > end - position - pathSize)
            throw std::runtime_error("The embedded archive has an invalid entry.");
        std::string nameBytes(pathSize, '\0');
        if (!input.read(nameBytes.data(), pathSize))
            throw std::runtime_error("The embedded archive has an incomplete filename.");
        const auto destination = path / relative(nameBytes);
        position += pathSize;
        fs::create_directories(destination.parent_path());
        if (fs::exists(destination))
            throw std::runtime_error("The embedded archive contains duplicate files.");
        std::ofstream output(destination, std::ios::binary);
        if (!output)
            throw std::runtime_error("Could not create a temporary game file.");
        for (std::int64_t remaining = length; remaining > 0;) {
            const auto bytes = static_cast<std::streamsize>(
                std::min(remaining, static_cast<std::int64_t>(buffer.size())));
            if (!input.read(buffer.data(), bytes) || !output.write(buffer.data(), bytes))
                throw std::runtime_error("Could not unpack the game files.");
            remaining -= bytes;
            position += bytes;
            progress.update(position - start, end - start);
        }
        output.close();
        if (!output)
            throw std::runtime_error("Could not finish writing a temporary game file.");
    }
    if (position != end)
        throw std::runtime_error("The embedded archive has an invalid size.");
}

bool identifier(std::string_view text) {
    return !text.empty() && text.size() <= 64 &&
        text.find_first_not_of("abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-_") == std::string_view::npos;
}

void copyDreamcastSaves(const fs::path& from, const fs::path& to) {
    if (!fs::is_directory(from))
        return;
    fs::create_directories(to);
    for (const auto& entry : fs::directory_iterator(from)) {
        const auto name = entry.path().filename().native();
        if (entry.is_regular_file() && (name == L"dc_nvmem.bin" ||
            (name.starts_with(L"vmu_save_") && name.ends_with(L".bin"))))
            fs::copy_file(entry.path(), to / name, fs::copy_options::overwrite_existing);
    }
}

struct WindowTitle {
    DWORD pid;
    const wchar_t* text;
};

BOOL CALLBACK setGameTitle(HWND window, LPARAM data) {
    auto& title = *reinterpret_cast<WindowTitle*>(data);
    DWORD owner = 0;
    GetWindowThreadProcessId(window, &owner);
    if (owner != title.pid || !IsWindowVisible(window) || GetWindow(window, GW_OWNER))
        return TRUE;
    wchar_t current[256]{};
    GetWindowTextW(window, current, 256);
    if (std::wstring_view(current).starts_with(L"RetroArch") && std::wstring_view(current) != title.text)
        SendMessageTimeoutW(window, WM_SETTEXT, 0, reinterpret_cast<LPARAM>(title.text),
            SMTO_ABORTIFHUNG, 250, nullptr);
    return TRUE;
}

PROCESS_INFORMATION startFrontend(const fs::path& frontend, std::wstring& command, const fs::path& directory) {
    // RetroArch may initialize logging before it processes --log-file. Valid
    // standard handles keep it from attaching to or allocating a log console.
    SECURITY_ATTRIBUTES inherit{sizeof(inherit), nullptr, TRUE};
    HANDLE sink = CreateFileW(L"NUL", GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
        &inherit, OPEN_EXISTING, 0, nullptr);
    if (sink == INVALID_HANDLE_VALUE)
        throw std::runtime_error("Could not prepare quiet game startup.");
    const std::unique_ptr<void, decltype(&CloseHandle)> closeSink(sink, CloseHandle);

    SIZE_T size = 0;
    InitializeProcThreadAttributeList(nullptr, 1, 0, &size);
    std::vector<unsigned char> storage(size);
    auto attributes = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
    if (!size || !InitializeProcThreadAttributeList(attributes, 1, 0, &size))
        throw std::runtime_error("Could not prepare the game process.");
    const std::unique_ptr<std::remove_pointer_t<LPPROC_THREAD_ATTRIBUTE_LIST>,
        decltype(&DeleteProcThreadAttributeList)> deleteAttributes(attributes, DeleteProcThreadAttributeList);
    if (!UpdateProcThreadAttribute(attributes, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST,
        &sink, sizeof(sink), nullptr, nullptr))
        throw std::runtime_error("Could not set up the game process handles.");

    STARTUPINFOEXW startup{};
    startup.StartupInfo.cb = sizeof(startup);
    startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
    startup.StartupInfo.hStdInput = sink;
    startup.StartupInfo.hStdOutput = sink;
    startup.StartupInfo.hStdError = sink;
    startup.lpAttributeList = attributes;

    PROCESS_INFORMATION process{};
    if (!CreateProcessW(frontend.c_str(), command.data(), nullptr, nullptr, TRUE,
        EXTENDED_STARTUPINFO_PRESENT | CREATE_NO_WINDOW, nullptr, directory.c_str(), &startup.StartupInfo, &process))
        throw std::runtime_error("Windows could not start the packaged RetroArch runtime.");
    return process;
}

DWORD play(const fs::path& folder) {
    std::ifstream launch(folder / L"launch.txt");
    std::string dll, content, core, id, title;
    if (!std::getline(launch, dll) || !std::getline(launch, content) || !std::getline(launch, core) ||
        !std::getline(launch, id) || !identifier(core) || !identifier(id) || id.size() != 64)
        throw std::runtime_error("The game launch information is incomplete.");

    const auto runtime = folder / L"runtime";
    const auto frontend = runtime / L"retroarch.exe";
    const auto emulator = runtime / relative(dll);
    const auto rom = folder / relative(content);
    if (!fs::is_regular_file(frontend) || !fs::is_regular_file(emulator) || !fs::is_regular_file(rom))
        throw std::runtime_error("The package is missing its emulator or disc image.");

    wchar_t appData[MAX_PATH]{};
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, appData)))
        throw std::runtime_error("Could not locate the game save folder.");
    const auto saves = fs::path(appData) / L"Project Living Room" / L"Saves" / relative(core) / relative(id);
    fs::create_directories(saves);
    fs::create_directories(folder / L"system");
    fs::create_directories(runtime / L"config");
    const auto dreamcast = folder / L"system" / L"dc";
    if (core == "flycast")
        copyDreamcastSaves(saves / L"dc", dreamcast);

    const auto config = runtime / L"retroarch.cfg";
    std::ofstream options(config, std::ios::app | std::ios::binary);
    options << "system_directory = \"" << utf8(folder / L"system") << "\"\n"
            << "savefile_directory = \"" << utf8(saves) << "\"\n"
            << "savestate_directory = \"" << utf8(saves) << "\"\n"
            << "core_options_path = \"" << utf8(runtime / L"core-options.cfg") << "\"\n"
            << "joypad_autoconfig_dir = \"" << utf8(runtime / L"autoconfig") << "\"\n";
    options.close();
    if (!options)
        throw std::runtime_error("Could not write the game runtime configuration.");

    auto quote = [](const fs::path& path) { return L"\"" + path.native() + L"\""; };
    std::wstring command = quote(frontend) + L" -c " + quote(config) + L" -L " + quote(emulator)
        + L" --verbose --log-file " + quote(saves / L"player.log");
    const auto slang = runtime / L"shaders" / L"active.slangp";
    const auto glsl = runtime / L"shaders" / L"active.glslp";
    if (fs::is_regular_file(slang))
        command += L" --set-shader " + quote(slang);
    else if (fs::is_regular_file(glsl))
        command += L" --set-shader " + quote(glsl);
    command += L" " + quote(rom);
    const auto process = startFrontend(frontend, command, runtime);

    CloseHandle(process.hThread);
    if (std::getline(launch, title) && !title.empty()) {
        const std::wstring windowTitle = fs::path(std::u8string(title.begin(), title.end())).native();
        WindowTitle rename{process.dwProcessId, windowTitle.c_str()};
        while (WaitForSingleObject(process.hProcess, 500) == WAIT_TIMEOUT)
            EnumWindows(setGameTitle, reinterpret_cast<LPARAM>(&rename));
    } else {
        WaitForSingleObject(process.hProcess, INFINITE);
    }
    DWORD code = 1;
    GetExitCodeProcess(process.hProcess, &code);
    CloseHandle(process.hProcess);
    if (core == "flycast")
        copyDreamcastSaves(dreamcast, saves / L"dc");
    if (code)
        MessageBoxW(nullptr, (std::wstring(L"The game runtime exited with an error.\n\nLog: ") +
            (saves / L"player.log").native()).c_str(), L"Project Living Room", MB_ICONERROR);
    return code;
}
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    try {
        std::wstring path(32768, L'\0');
        const auto length = GetModuleFileNameW(nullptr, path.data(), static_cast<DWORD>(path.size()));
        if (!length || length == path.size())
            throw std::runtime_error("Could not locate the game executable.");
        path.resize(length);
        RunDirectory run;
        unpack(path, run);
        return static_cast<int>(play(run.path));
    } catch (const std::exception& error) {
        std::fprintf(stderr, "%s\n", error.what());
        MessageBoxA(nullptr, error.what(), "Project Living Room", MB_ICONERROR);
        return 1;
    }
}

