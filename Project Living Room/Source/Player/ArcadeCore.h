#pragma once

#include "libretro.h"
#include <string_view>

namespace arcade {

#define PLR_ARCADE_FUNCTIONS(X) \
    X(retro_init) X(retro_deinit) X(retro_api_version) \
    X(retro_get_system_info) X(retro_get_system_av_info) \
    X(retro_set_environment) X(retro_set_video_refresh) \
    X(retro_set_audio_sample) X(retro_set_audio_sample_batch) \
    X(retro_set_input_poll) X(retro_set_input_state) X(retro_set_controller_port_device) \
    X(retro_load_game) X(retro_unload_game) X(retro_run) \
    X(retro_get_memory_data) X(retro_get_memory_size)

#define PLR_DECLARE(function) extern decltype(&::function) function;
PLR_ARCADE_FUNCTIONS(PLR_DECLARE)
#undef PLR_DECLARE

bool loadCore(const wchar_t* absolutePath);
void unloadCore();
bool hasVersion(std::string_view expected);

}
