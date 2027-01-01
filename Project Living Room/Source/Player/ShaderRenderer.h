#pragma once

#include <windows.h>
#include <cstdint>
#include <memory>
#include <span>
#include <string>

class ShaderRenderer {
public:
    ShaderRenderer(HWND window, std::span<const char> package);
    ~ShaderRenderer();

    void draw(const RECT& area, const RECT& viewport, std::span<const uint32_t> pixels,
        unsigned width, unsigned height, size_t frame, double fps);
    std::wstring noticesDirectory() const;

private:
    struct State;
    std::unique_ptr<State> state;
};
