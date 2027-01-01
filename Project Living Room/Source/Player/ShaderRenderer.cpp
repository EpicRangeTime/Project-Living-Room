#include "ShaderRenderer.h"

#include <d3d11.h>
#include <objbase.h>
#include <wrl/client.h>
#define LIBRA_RUNTIME_D3D11
#include "librashader.h"

#include <algorithm>
#include <cstdio>
#include <cstring>
#include <filesystem>
#include <fstream>
#include <stdexcept>
#include <string>
#include <string_view>
#include <vector>

namespace {
namespace fs = std::filesystem;
using Microsoft::WRL::ComPtr;

void check(HRESULT result, const char* operation) {
    if (FAILED(result)) {
        char code[16]{};
        std::snprintf(code, sizeof(code), "0x%08lX", static_cast<unsigned long>(result));
        throw std::runtime_error(std::string(operation) + " (" + code + ").");
    }
}

template<typename T>
T read(std::span<const char>& bytes) {
    if (bytes.size() < sizeof(T))
        throw std::runtime_error("The embedded shader package is incomplete.");
    T value;
    std::memcpy(&value, bytes.data(), sizeof(T));
    bytes = bytes.subspan(sizeof(T));
    return value;
}

fs::path entryPath(std::string_view name) {
    if (name.empty() || name.size() > 2048 || name.find_first_of("\\:") != std::string_view::npos ||
        name.find('\0') != std::string_view::npos)
        throw std::runtime_error("The embedded shader package contains an invalid path.");
    const auto path = fs::path(std::u8string(name.begin(), name.end()));
    if (path.has_root_path())
        throw std::runtime_error("The embedded shader package contains an absolute path.");
    for (const auto& part : path) {
        if (part.empty() || part == L"." || part == L".." || part.native().back() == L'.' || part.native().back() == L' ')
            throw std::runtime_error("The embedded shader package contains an invalid folder.");
    }
    return path;
}

void extract(std::span<const char> bytes, const fs::path& root) {
    constexpr std::string_view magic = "PLRSHDR1";
    if (bytes.size() < magic.size() || std::string_view(bytes.data(), magic.size()) != magic)
        throw std::runtime_error("The embedded shader package format is invalid.");
    bytes = bytes.subspan(magic.size());
    const uint32_t count = read<uint32_t>(bytes);
    if (count < 3 || count > 2048)
        throw std::runtime_error("The embedded shader package has an invalid file count.");
    for (uint32_t i = 0; i < count; ++i) {
        const uint32_t nameSize = read<uint32_t>(bytes);
        const uint32_t dataSize = read<uint32_t>(bytes);
        if (nameSize > bytes.size() || dataSize > bytes.size() - nameSize)
            throw std::runtime_error("The embedded shader package has an incomplete file.");
        const auto output = root / entryPath({bytes.data(), nameSize});
        bytes = bytes.subspan(nameSize);
        if (fs::exists(output))
            throw std::runtime_error("The embedded shader package has a duplicate file.");
        fs::create_directories(output.parent_path());
        std::ofstream file(output, std::ios::binary);
        file.write(bytes.data(), dataSize);
        file.close();
        if (!file)
            throw std::runtime_error("Could not extract a shader file.");
        bytes = bytes.subspan(dataSize);
    }
    if (!bytes.empty())
        throw std::runtime_error("The embedded shader package has unexpected trailing data.");
}

template<typename T>
T symbol(HMODULE module, const char* name) {
    auto address = GetProcAddress(module, name);
    if (!address)
        throw std::runtime_error(std::string("The shader runtime is missing ") + name + ".");
    return reinterpret_cast<T>(address);
}
}

struct ShaderRenderer::State {
    fs::path directory;
    HMODULE library = nullptr;
    PFN_libra_error_write errorWrite = nullptr;
    PFN_libra_error_free_string freeErrorString = nullptr;
    PFN_libra_error_free freeError = nullptr;
    PFN_libra_preset_free freePreset = nullptr;
    PFN_libra_d3d11_filter_chain_free freeChain = nullptr;
    PFN_libra_d3d11_filter_chain_frame renderFrame = nullptr;
    libra_d3d11_filter_chain_t chain = nullptr;
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    ComPtr<IDXGISwapChain> swapChain;
    ComPtr<ID3D11Texture2D> input;
    ComPtr<ID3D11ShaderResourceView> inputView;
    ComPtr<ID3D11RenderTargetView> outputView;
    std::vector<uint32_t> inputPixels;
    unsigned inputWidth = 0;
    unsigned inputHeight = 0;
    LONG windowWidth = 0;
    LONG windowHeight = 0;

    ~State() {
        if (chain) {
            if (auto error = freeChain(&chain))
                freeError(&error);
        }
        if (context) {
            context->ClearState();
            context->Flush();
        }
        if (library)
            FreeLibrary(library);
        if (!directory.empty()) {
            std::error_code ignored;
            fs::remove_all(directory, ignored);
        }
    }

    void checkLibrary(libra_error_t error, const char* operation) const {
        if (!error)
            return;
        char* details = nullptr;
        std::string message(operation);
        if (errorWrite(error, &details) == 0 && details) {
            message += "\n\n";
            message += details;
            freeErrorString(&details);
        }
        freeError(&error);
        throw std::runtime_error(message);
    }

    void initialize(HWND window, std::span<const char> package) {
        GUID id{};
        wchar_t suffix[39]{};
        if (FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id, suffix, std::size(suffix)))
            throw std::runtime_error("Could not create a temporary shader folder.");
        const auto path = fs::temp_directory_path() / (std::wstring(L"PLR-Shader-") + suffix);
        if (!fs::create_directory(path))
            throw std::runtime_error("Could not create a temporary shader folder.");
        directory = path;
        extract(package, directory);

        library = LoadLibraryExW((directory / L"librashader.dll").c_str(), nullptr,
            LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!library)
            throw std::runtime_error("Could not load the embedded librashader runtime (Windows error " +
                std::to_string(GetLastError()) + ").");

        const auto abi = symbol<PFN_libra_instance_abi_version>(library, "libra_instance_abi_version");
        const auto api = symbol<PFN_libra_instance_api_version>(library, "libra_instance_api_version");
        if (abi() != LIBRASHADER_CURRENT_ABI || api() < LIBRASHADER_CURRENT_VERSION)
            throw std::runtime_error("The embedded librashader runtime is incompatible with this player.");
        errorWrite = symbol<PFN_libra_error_write>(library, "libra_error_write");
        freeErrorString = symbol<PFN_libra_error_free_string>(library, "libra_error_free_string");
        freeError = symbol<PFN_libra_error_free>(library, "libra_error_free");
        freePreset = symbol<PFN_libra_preset_free>(library, "libra_preset_free");
        freeChain = symbol<PFN_libra_d3d11_filter_chain_free>(library, "libra_d3d11_filter_chain_free");
        renderFrame = symbol<PFN_libra_d3d11_filter_chain_frame>(library, "libra_d3d11_filter_chain_frame");
        const auto loadPreset = symbol<PFN_libra_preset_create_with_options>(library, "libra_preset_create_with_options");
        const auto createChain = symbol<PFN_libra_d3d11_filter_chain_create>(library, "libra_d3d11_filter_chain_create");

        RECT area{};
        GetClientRect(window, &area);
        windowWidth = std::max<LONG>(1, area.right);
        windowHeight = std::max<LONG>(1, area.bottom);
        DXGI_SWAP_CHAIN_DESC description{};
        description.BufferDesc.Width = windowWidth;
        description.BufferDesc.Height = windowHeight;
        description.BufferDesc.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
        description.SampleDesc.Count = 1;
        description.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
        description.BufferCount = 2;
        description.OutputWindow = window;
        description.Windowed = TRUE;
        description.SwapEffect = DXGI_SWAP_EFFECT_DISCARD;
        constexpr D3D_FEATURE_LEVEL levels[]{D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
        check(D3D11CreateDeviceAndSwapChain(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
            D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels, static_cast<UINT>(std::size(levels)), D3D11_SDK_VERSION,
            &description, swapChain.GetAddressOf(), device.GetAddressOf(), nullptr, context.GetAddressOf()),
            "Could not initialize Direct3D 11");
        ComPtr<IDXGIFactory> factory;
        if (SUCCEEDED(swapChain->GetParent(IID_PPV_ARGS(factory.GetAddressOf()))))
            factory->MakeWindowAssociation(window, DXGI_MWA_NO_ALT_ENTER);

        const auto presetPath = (directory / L"active.slangp").u8string();
        libra_shader_preset_t preset = nullptr;
        struct PresetGuard {
            PFN_libra_preset_free release;
            PFN_libra_error_free releaseError;
            libra_shader_preset_t& value;
            ~PresetGuard() {
                if (value) {
                    if (auto error = release(&value))
                        releaseError(&error);
                }
            }
        } guard{freePreset, freeError, preset};
        libra_preset_opt_t options{};
        options.version = LIBRASHADER_CURRENT_VERSION;
        options.original_aspect_uniforms = true;
        options.frametime_uniforms = true;
        checkLibrary(loadPreset(reinterpret_cast<const char*>(presetPath.c_str()), nullptr, &options, &preset),
            "Could not load the embedded Slang preset.");
        checkLibrary(createChain(&preset, device.Get(), nullptr, &chain), "Could not compile the Slang preset.");
    }

    void resizeOutput(const RECT& area) {
        if (area.right != windowWidth || area.bottom != windowHeight) {
            context->OMSetRenderTargets(0, nullptr, nullptr);
            outputView.Reset();
            check(swapChain->ResizeBuffers(0, area.right, area.bottom, DXGI_FORMAT_UNKNOWN, 0),
                "Could not resize the shader output");
            windowWidth = area.right;
            windowHeight = area.bottom;
        }
        if (!outputView) {
            ComPtr<ID3D11Texture2D> buffer;
            check(swapChain->GetBuffer(0, IID_PPV_ARGS(buffer.GetAddressOf())), "Could not access the shader output");
            check(device->CreateRenderTargetView(buffer.Get(), nullptr, outputView.GetAddressOf()),
                "Could not create the shader output view");
        }
    }

    void resizeInput(unsigned width, unsigned height) {
        if (input && width == inputWidth && height == inputHeight)
            return;
        inputView.Reset();
        input.Reset();
        D3D11_TEXTURE2D_DESC description{};
        description.Width = width;
        description.Height = height;
        description.MipLevels = 1;
        description.ArraySize = 1;
        description.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
        description.SampleDesc.Count = 1;
        description.Usage = D3D11_USAGE_DEFAULT;
        description.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        check(device->CreateTexture2D(&description, nullptr, input.GetAddressOf()),
            "Could not create the shader input texture");
        check(device->CreateShaderResourceView(input.Get(), nullptr, inputView.GetAddressOf()),
            "Could not create the shader input view");
        inputWidth = width;
        inputHeight = height;
    }
};

ShaderRenderer::ShaderRenderer(HWND window, std::span<const char> package) : state(std::make_unique<State>()) {
    state->initialize(window, package);
}

ShaderRenderer::~ShaderRenderer() = default;

void ShaderRenderer::draw(const RECT& area, const RECT& viewport, std::span<const uint32_t> pixels,
    unsigned width, unsigned height, size_t frame, double fps) {
    state->resizeOutput(area);
    constexpr float black[]{0, 0, 0, 1};
    state->context->ClearRenderTargetView(state->outputView.Get(), black);
    if (!pixels.empty()) {
        state->resizeInput(width, height);
        // librashader uses the input format when it creates textures for previous frames.
        state->inputPixels.resize(pixels.size());
        std::transform(pixels.begin(), pixels.end(), state->inputPixels.begin(), [](uint32_t pixel) {
            const uint32_t red = (pixel >> 16) & 0xff;
            const uint32_t green = pixel & 0x0000ff00;
            const uint32_t blue = (pixel & 0xff) << 16;
            return 0xff000000 | blue | green | red;
        });
        state->context->UpdateSubresource(
            state->input.Get(), 0, nullptr, state->inputPixels.data(), width * sizeof(uint32_t), 0);
        const libra_viewport_t view{static_cast<float>(viewport.left), static_cast<float>(viewport.top),
            static_cast<uint32_t>(viewport.right - viewport.left), static_cast<uint32_t>(viewport.bottom - viewport.top)};
        frame_d3d11_opt_t options{};
        options.version = LIBRASHADER_CURRENT_VERSION;
        options.frame_direction = 1;
        options.total_subframes = 1;
        options.current_subframe = 1;
        options.aspect_ratio = static_cast<float>(view.width) / view.height;
        options.frames_per_second = static_cast<float>(std::max(1.0, fps));
        options.frametime_delta = static_cast<uint32_t>(1000.0 / options.frames_per_second);
        options.brightness_nits = 200;
        state->checkLibrary(state->renderFrame(&state->chain, state->context.Get(), frame,
            state->inputView.Get(), state->outputView.Get(), &view, nullptr, &options), "Could not render the Slang preset.");
    }
    check(state->swapChain->Present(0, 0), "Could not present the shader output");
}

std::wstring ShaderRenderer::noticesDirectory() const {
    return (state->directory / L"notices").native();
}
