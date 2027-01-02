#include <windows.h>
#include <shlobj.h>

#include <filesystem>
#include <fstream>
#include <memory>
#include <stdexcept>
#include <string>
#include <string_view>

namespace {
namespace fs = std::filesystem;

std::string_view resource(int id) {
    const auto module = GetModuleHandleW(nullptr);
    const auto entry = FindResourceW(module, MAKEINTRESOURCEW(id), RT_RCDATA);
    if (!entry)
        throw std::runtime_error("The Flash game package is missing or damaged.");
    const auto bytes = static_cast<const char*>(LockResource(LoadResource(module, entry)));
    const auto size = SizeofResource(module, entry);
    if (!bytes || !size)
        throw std::runtime_error("The Flash game package contains an empty file.");
    return {bytes, size};
}

void writeFile(const fs::path& path, std::string_view bytes) {
    std::ofstream file(path, std::ios::binary);
    file.write(bytes.data(), bytes.size());
    file.close();
    if (!file)
        throw std::runtime_error("Could not unpack the Flash game. Check the free space in your temporary folder.");
}

struct Session {
    fs::path path;

    Session() {
        GUID guid{};
        wchar_t name[39]{};
        if (FAILED(CoCreateGuid(&guid)) || !StringFromGUID2(guid, name, 39))
            throw std::runtime_error("Could not create a Flash game session.");
        const auto directory = fs::temp_directory_path() / (std::wstring(L"PLR-Flash-") + name);
        if (!fs::create_directory(directory))
            throw std::runtime_error("Could not create the temporary Flash game folder.");
        path = directory;
    }

    ~Session() {
        std::error_code error;
        fs::remove_all(path, error);
    }
};

std::wstring quote(const fs::path& path) {
    return L"\"" + path.native() + L"\"";
}

DWORD play() {
    Session session;
    writeFile(session.path / L"Ruffle licenses.txt", resource(102));

    const auto movie = resource(100);
    const auto player = resource(104);
    const auto id = resource(106);
    if (id.size() != 64 || id.find_first_not_of("0123456789ABCDEF") != std::string_view::npos)
        throw std::runtime_error("The Flash game package has an invalid save identifier.");

    wchar_t localAppData[MAX_PATH]{};
    if (FAILED(SHGetFolderPathW(nullptr, CSIDL_LOCAL_APPDATA, nullptr, SHGFP_TYPE_CURRENT, localAppData)))
        throw std::runtime_error("Could not locate the Flash game save folder.");
    const auto saves = fs::path(localAppData) / L"Project Living Room" / L"Saves" / L"Flash" / std::string(id);
    fs::create_directories(saves);
    const auto frontend = session.path / L"ruffle.exe";
    const auto content = session.path / L"game.swf";
    writeFile(frontend, player);
    writeFile(content, movie);

    auto command = quote(frontend) + L" --no-gui --storage disk --save-directory " + quote(saves) +
        L" --config " + quote(session.path) + L" --cache-directory " + quote(session.path) +
        L" --spoof-url file:///game.swf";
    if (resource(101) == "Fullscreen")
        command += L" --fullscreen";
    command += L" " + quote(content);

    STARTUPINFOW startup{};
    startup.cb = sizeof(startup);
    PROCESS_INFORMATION process{};
    if (!CreateProcessW(frontend.c_str(), command.data(), nullptr, nullptr, FALSE,
        CREATE_NO_WINDOW, nullptr, session.path.c_str(), &startup, &process))
        throw std::runtime_error("Windows could not start the packaged Ruffle player (error " +
            std::to_string(GetLastError()) + ").");

    CloseHandle(process.hThread);
    const std::unique_ptr<void, decltype(&CloseHandle)> handle(process.hProcess, CloseHandle);
    DWORD code = 1;
    if (WaitForSingleObject(handle.get(), INFINITE) != WAIT_OBJECT_0 || !GetExitCodeProcess(handle.get(), &code))
        throw std::runtime_error("Could not determine whether Ruffle closed successfully.");
    if (code != 0)
        throw std::runtime_error("Ruffle exited with error " + std::to_string(code) + ".");
    return code;
}
}

int WINAPI wWinMain(HINSTANCE, HINSTANCE, PWSTR, int) {
    try {
        return static_cast<int>(play());
    } catch (const std::exception& error) {
        MessageBoxA(nullptr, error.what(), "Project Living Room - Flash", MB_ICONERROR);
        return 1;
    }
}

