@echo off
rem Builds bin\TracyClient.dll, and bin\client_test.exe with the argument "test". Needs CMake, Visual Studio with C++, and
rem the source of Tracy in TRACY_SOURCE. It has to be the version of the profiler.
setlocal
cd /d "%~dp0"
cmake -S . -B obj -A x64 || exit /b 1
cmake --build obj --config Release || exit /b 1
if "%1"=="test" (cmake --build obj --config Release --target client_test || exit /b 1)
