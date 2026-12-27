cmake_minimum_required(VERSION 3.18)
project(CRC3D3-Tracy LANGUAGES CXX)

file(TO_CMAKE_PATH "$ENV{TRACY_SOURCE}" TRACY_SOURCE)
if(NOT EXISTS "${TRACY_SOURCE}/public/TracyClient.cpp")
    message(FATAL_ERROR "TRACY_SOURCE has to be the folder with Tracy's source, not '${TRACY_SOURCE}'")
endif()

set(CMAKE_RUNTIME_OUTPUT_DIRECTORY_RELEASE "${CMAKE_SOURCE_DIR}/bin")

# Tracy's own build of its client, with the Direct3D 11 zones added to the same DLL
set(BUILD_SHARED_LIBS ON)
set(TRACY_ENABLE ON CACHE BOOL "" FORCE)
set(TRACY_ON_DEMAND ON CACHE BOOL "" FORCE)
add_subdirectory("${TRACY_SOURCE}" tracy)
target_sources(TracyClient PRIVATE "${CMAKE_SOURCE_DIR}/client.cpp")
# Only for our file: a new version of Tracy may bring warnings of its own
set_source_files_properties(client.cpp TARGET_DIRECTORY TracyClient PROPERTIES COMPILE_OPTIONS "/W4;/WX")

# Loads the DLL at runtime, like the game
add_executable(client_test EXCLUDE_FROM_ALL client_test.cpp)
target_compile_features(client_test PRIVATE cxx_std_20)
target_compile_options(client_test PRIVATE /W4 /WX)
target_link_libraries(client_test PRIVATE d3d11)
