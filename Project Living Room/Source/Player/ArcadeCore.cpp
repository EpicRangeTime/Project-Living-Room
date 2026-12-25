#include <windows.h>
#include "ArcadeCore.h"

namespace arcade {

static HMODULE module = nullptr;

#define PLR_DEFINE(function) decltype(&::function) function = nullptr;
PLR_ARCADE_FUNCTIONS(PLR_DEFINE)
#undef PLR_DEFINE

bool loadCore(const wchar_t* absolutePath)
{
    module = LoadLibraryExW(absolutePath, nullptr, LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!module)
        return false;

#define PLR_LOAD(function) \
    function = reinterpret_cast<decltype(function)>(GetProcAddress(module, #function)); \
    if (!function) { unloadCore(); return false; }
    PLR_ARCADE_FUNCTIONS(PLR_LOAD)
#undef PLR_LOAD
    if (arcade::retro_api_version() == RETRO_API_VERSION)
        return true;

    unloadCore();
    return false;
}

void unloadCore()
{
    if (module)
        FreeLibrary(module);
    module = nullptr;
}

bool hasVersion(std::string_view expected)
{
    retro_system_info info{};
    arcade::retro_get_system_info(&info);
    if (expected.empty() || !info.library_version)
        return false;

    std::string_view version(info.library_version);
    while (version.starts_with(' '))
        version.remove_prefix(1);
    return version == expected || (version.starts_with(expected) && version[expected.size()] == ' ');
}

}
