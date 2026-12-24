#define SDL_MAIN_HANDLED
#include <SDL3/SDL_main.h>
#include <SDL3/SDL.h>

#include "Gamepad.h"
#include "libretro.h"

#include <algorithm>
#include <array>

Gamepad::~Gamepad() {
    if (active)
        SDL_CloseGamepad(active);
    if (initialized)
        SDL_QuitSubSystem(SDL_INIT_GAMEPAD);
}

bool Gamepad::initialize() {
    SDL_SetMainReady();
    // The player owns a Win32 window. Only its foreground input callback sends input to the core.
    SDL_SetHint(SDL_HINT_JOYSTICK_ALLOW_BACKGROUND_EVENTS, "1");
    if (!SDL_InitSubSystem(SDL_INIT_GAMEPAD))
        return false;
    initialized = true;
    SDL_SetJoystickEventsEnabled(false);
    SDL_SetGamepadEventsEnabled(false);
    return true;
}

void Gamepad::poll() {
    if (!initialized)
        return;
    SDL_UpdateGamepads();
    if (active) {
        if (SDL_GamepadConnected(active))
            return;
        SDL_CloseGamepad(active);
        active = nullptr;
        nextScan = 0;
    }

    const auto now = SDL_GetTicks();
    if (now < nextScan)
        return;
    nextScan = now + 250;
    int count = 0;
    SDL_JoystickID* ids = SDL_GetGamepads(&count);
    for (int i = 0; i < count && !active; ++i)
        active = SDL_OpenGamepad(ids[i]);
    SDL_free(ids);
}

bool Gamepad::button(unsigned id) const {
    // The first 16 RetroPad IDs match this order, with face buttons mapped by position.
    constexpr std::array buttons{
        SDL_GAMEPAD_BUTTON_SOUTH, SDL_GAMEPAD_BUTTON_WEST, SDL_GAMEPAD_BUTTON_BACK, SDL_GAMEPAD_BUTTON_START,
        SDL_GAMEPAD_BUTTON_DPAD_UP, SDL_GAMEPAD_BUTTON_DPAD_DOWN, SDL_GAMEPAD_BUTTON_DPAD_LEFT, SDL_GAMEPAD_BUTTON_DPAD_RIGHT,
        SDL_GAMEPAD_BUTTON_EAST, SDL_GAMEPAD_BUTTON_NORTH, SDL_GAMEPAD_BUTTON_LEFT_SHOULDER, SDL_GAMEPAD_BUTTON_RIGHT_SHOULDER,
        SDL_GAMEPAD_BUTTON_INVALID, SDL_GAMEPAD_BUTTON_INVALID, SDL_GAMEPAD_BUTTON_LEFT_STICK, SDL_GAMEPAD_BUTTON_RIGHT_STICK
    };
    if (!active || id >= buttons.size())
        return false;
    if (id == RETRO_DEVICE_ID_JOYPAD_L2 || id == RETRO_DEVICE_ID_JOYPAD_R2)
        return analog(RETRO_DEVICE_INDEX_ANALOG_BUTTON, id) > 16384;
    return SDL_GetGamepadButton(active, buttons[id]);
}

std::int16_t Gamepad::analog(unsigned index, unsigned id) const {
    if (!active)
        return 0;
    if (index == RETRO_DEVICE_INDEX_ANALOG_BUTTON) {
        if (id == RETRO_DEVICE_ID_JOYPAD_L2)
            return std::max<Sint16>(0, SDL_GetGamepadAxis(active, SDL_GAMEPAD_AXIS_LEFT_TRIGGER));
        if (id == RETRO_DEVICE_ID_JOYPAD_R2)
            return std::max<Sint16>(0, SDL_GetGamepadAxis(active, SDL_GAMEPAD_AXIS_RIGHT_TRIGGER));
        return button(id) ? 32767 : 0;
    }
    if (index == RETRO_DEVICE_INDEX_ANALOG_LEFT || index == RETRO_DEVICE_INDEX_ANALOG_RIGHT) {
        constexpr SDL_GamepadAxis sticks[][2] = {
            {SDL_GAMEPAD_AXIS_LEFTX, SDL_GAMEPAD_AXIS_LEFTY},
            {SDL_GAMEPAD_AXIS_RIGHTX, SDL_GAMEPAD_AXIS_RIGHTY}
        };
        if (id == RETRO_DEVICE_ID_ANALOG_X || id == RETRO_DEVICE_ID_ANALOG_Y)
            return SDL_GetGamepadAxis(active, sticks[index][id]);
    }
    return 0;
}
