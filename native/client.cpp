// TracyClient.dll: Tracy's client, and its own Direct3D 11 zones for Unity's render thread. Tracy has those only as a
// C++ header, which C# cannot call.
#include <tracy/TracyD3D11.hpp>
#include <atomic>
#include <stack>

namespace
{
// Same as in GpuTimer.cs
enum Event { CollectTimes, BeginZone, EndZone };

std::atomic<ID3D11Device*> device;

// Only used on the render thread. Never freed: at exit the device may be gone before this DLL.
tracy::D3D11Ctx* context;
auto& zones = *new std::stack<tracy::D3D11ZoneScope>;

// A plugin event of Unity
void __stdcall OnRenderEvent(int event, void* location)
{
    ID3D11Device* const target = device.load();
    if (!target)
        return;
    if (!context)
    {
        ID3D11DeviceContext* immediate;
        target->GetImmediateContext(&immediate);
        context = tracy::CreateD3D11Context(target, immediate); // waits for the GPU once
        immediate->Release();
        context->Name("D3D11", 5);
    }
    switch (event)
    {
    case CollectTimes:
        context->Collect();
        break;
    case BeginZone:
        zones.emplace(context, static_cast<const tracy::SourceLocationData*>(location), true);
        break;
    case EndZone:
        // Empty if the zone began before the device was known
        if (!zones.empty())
            zones.pop();
        break;
    }
}
}

extern "C" __declspec(dllexport) void* GpuRenderEvent() { return reinterpret_cast<void*>(&OnRenderEvent); }

// Zones are recorded from here on. Takes any resource of the device to time, such as a texture.
extern "C" __declspec(dllexport) void GpuOpen(ID3D11DeviceChild* resource)
{
    ID3D11Device* found;
    resource->GetDevice(&found);
    device = found;
}
