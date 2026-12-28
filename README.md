# CRC3D3-Tracy

A BepInEx 5 plugin for CRC 3D 3 that sends zones to the [Tracy](https://github.com/wolfpld/tracy) profiler.  
Tracy not included. Tested with v0.15.1.

## Building

Requires Windows, the game, the .NET SDK, CMake, and Visual Studio with the C++ x64 build tools.

1. Get the Tracy source, at the same version as your profiler.

   ```
   git clone --branch=<profiler version> --depth 1 https://github.com/wolfpld/tracy.git
   ```

2. Build the client, from CMD:

   ```
   set "TRACY_SOURCE=C:\path\to\tracy"
   native\build.cmd
   ```

   Or Bash:

   ```
   TRACY_SOURCE=/c/path/to/tracy sh native/build.sh
   ```

3. Build the plugin.

   ```
   dotnet build -c Release
   ```

   To build without the game, which leaves out zones for cameras and render passes:

   ```
   dotnet build -c Release -p:NoGame=true
   ```

## Installing

Requires BepInEx 5.

1. Copy `CRC3D3_Tracy.dll` and `TracyClient.dll` into the same folder in `BepInEx/plugins`.
1. Start the game once, so that `BepInEx/config/fiolancs.crc3d3.tracy.cfg` is created.
1. Set `Mode`. Default: `Off`.
1. Connect with the Tracy profiler.

## For other mods

Mods can add their own zones and plots through `CRC3D3_Tracy.TracyApi`, see [TracyApi.cs](TracyApi.cs).

## Honesty Disclosure

This plugin was made with Claude Code, an AI coding tool.
