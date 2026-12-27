#!/bin/sh
# The same as build.cmd, for Git Bash on Windows: the Direct3D 11 zones need Visual Studio's compiler.
set -e
cd "$(dirname "$0")"
cmake -S . -B obj -A x64
cmake --build obj --config Release
if [ "$1" = test ]; then cmake --build obj --config Release --target client_test; fi
