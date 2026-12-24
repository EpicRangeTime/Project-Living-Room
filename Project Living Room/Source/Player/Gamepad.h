#pragma once

#include <SDL3/SDL_gamepad.h>

#include <cstdint>

class Gamepad {
public:
    Gamepad() = default;
    ~Gamepad();
    Gamepad(const Gamepad&) = delete;
    Gamepad& operator=(const Gamepad&) = delete;

    bool initialize();
    void poll();
    bool button(unsigned id) const;
    std::int16_t analog(unsigned index, unsigned id) const;

private:
    SDL_Gamepad* active = nullptr;
    bool initialized = false;
    std::uint64_t nextScan = 0;
};
