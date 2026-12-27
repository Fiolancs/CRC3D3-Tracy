// Records GPU zones with the built DLL outside the game, for tracy-capture to connect to. Runs for the given seconds.
#include <d3d11.h>
#include <wrl/client.h>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <thread>
using Microsoft::WRL::ComPtr;
using Clock = std::chrono::steady_clock;

struct Location { const char *name, *function, *file; uint32_t line, color; };
struct Zone { uint32_t id; int active; uint64_t connection; };
enum Event { CollectTimes, BeginZone, EndZone }; // same as in client.cpp

int main(int count, char** arguments)
{
    const int seconds = count > 1 ? atoi(arguments[1]) : 5;
    HMODULE dll = LoadLibraryW(L"TracyClient.dll");
    if (!dll) { printf("FAIL load %lu\n", GetLastError()); return 1; }
    auto open = reinterpret_cast<void (*)(ID3D11DeviceChild*)>(GetProcAddress(dll, "GpuOpen"));
    auto callback = reinterpret_cast<void* (*)()>(GetProcAddress(dll, "GpuRenderEvent"));
    auto begin = reinterpret_cast<Zone (*)(const Location*, int)>(GetProcAddress(dll, "___tracy_emit_zone_begin"));
    auto end = reinterpret_cast<void (*)(Zone)>(GetProcAddress(dll, "___tracy_emit_zone_end"));
    auto frame = reinterpret_cast<void (*)(const char*)>(GetProcAddress(dll, "___tracy_emit_frame_mark"));
    auto plot = GetProcAddress(dll, "___tracy_emit_plot");
    if (!open || !callback || !begin || !end || !frame || !plot) { puts("FAIL exports"); return 1; }
    auto event = reinterpret_cast<void(__stdcall*)(int, const void*)>(callback());

    ComPtr<ID3D11Device> device; ComPtr<ID3D11DeviceContext> context;
    if (FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr, 0, nullptr, 0, D3D11_SDK_VERSION, &device, nullptr, &context))) { puts("FAIL device"); return 1; }
    const D3D11_TEXTURE2D_DESC description{4096, 4096, 1, 1, DXGI_FORMAT_R32G32B32A32_FLOAT, {1, 0}, D3D11_USAGE_DEFAULT, D3D11_BIND_RENDER_TARGET, 0, 0};
    ComPtr<ID3D11Texture2D> texture, copy; ComPtr<ID3D11Query> done, disjoint;
    const D3D11_QUERY_DESC doneType{D3D11_QUERY_EVENT, 0}, disjointType{D3D11_QUERY_TIMESTAMP_DISJOINT, 0};
    if (FAILED(device->CreateTexture2D(&description, nullptr, &texture)) || FAILED(device->CreateTexture2D(&description, nullptr, &copy)) ||
        FAILED(device->CreateQuery(&doneType, &done)) || FAILED(device->CreateQuery(&disjointType, &disjoint))) { puts("FAIL resources"); return 1; }

    static const Location cpu{"Test.Cpu", "Test.Cpu", "", 0, 0}, outer{"Test.Outer", "Test.Outer", "", 0, 0}, inner{"Test.Inner", "Test.Inner", "", 0, 0};
    // Ignored: no device yet, and an end without a begin
    event(BeginZone, &outer); event(EndZone, nullptr);
    open(texture.Get());
    const auto created = Clock::now();
    event(EndZone, nullptr);
    printf("ready in %.1f ms\n", std::chrono::duration<double, std::milli>(Clock::now() - created).count());

    int frames = 0, lost = 0;
    for (const auto start = Clock::now(); Clock::now() - start < std::chrono::seconds(seconds); frames++)
    {
        Zone zone = begin(&cpu, 1);
        context->Begin(disjoint.Get()); // like RenderOptimize, which has its own timer at the same time
        event(BeginZone, &outer);
        for (int i = 0; i < 2; i++)
        {
            event(BeginZone, &inner);
            context->CopyResource(copy.Get(), texture.Get());
            event(EndZone, nullptr);
        }
        event(EndZone, nullptr);
        context->End(disjoint.Get());
        // The GPU is done before the CPU zone ends, so in Tracy the GPU zones have to be inside it
        context->End(done.Get());
        while (context->GetData(done.Get(), nullptr, 0, 0) != S_OK) std::this_thread::yield();
        end(zone);
        D3D11_QUERY_DATA_TIMESTAMP_DISJOINT clock{};
        while (context->GetData(disjoint.Get(), &clock, sizeof(clock), 0) != S_OK) std::this_thread::yield();
        lost += clock.Disjoint || !clock.Frequency;
        event(CollectTimes, nullptr);
        frame(nullptr);
        std::this_thread::sleep_for(std::chrono::milliseconds(5));
    }
    printf("%d frames, %d without a clock for the other timer\n", frames, lost);
    std::this_thread::sleep_for(std::chrono::milliseconds(500)); // the last times go out
}
