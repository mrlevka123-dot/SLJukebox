cmake_minimum_required(VERSION 3.25)
project(SeparateSong LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 23)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
option(OBS_JUKEBOX_QA "Enable test-only environment overrides" OFF)

# Standalone capture deliberately builds no Jukebox UI, song-file reader, or Node IDs hooks.
# The two FMOD taps provide music and effects; CaptureOnly publishes only session/clock metadata.
add_library(${PROJECT_NAME} SHARED
  src/CaptureOnly.cpp
  src/Bridge.cpp
  src/AudioTap.cpp
)

if(OBS_JUKEBOX_QA)
  target_compile_definitions(${PROJECT_NAME} PRIVATE OBS_JUKEBOX_QA=1)
endif()
if(MSVC)
  target_compile_options(${PROJECT_NAME} PRIVATE /W4)
else()
  target_compile_options(${PROJECT_NAME} PRIVATE -Wall -Wextra)
endif()
if(WIN32)
  target_compile_definitions(${PROJECT_NAME} PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
  if(MSVC)
    target_compile_options(${PROJECT_NAME} PRIVATE /utf-8 /bigobj)
  endif()
  target_link_libraries(${PROJECT_NAME} ws2_32 bcrypt)
endif()
if(NOT DEFINED ENV{GEODE_SDK})
  message(FATAL_ERROR "Set GEODE_SDK to the Geode SDK directory")
endif()
add_subdirectory($ENV{GEODE_SDK} ${CMAKE_BINARY_DIR}/geode)
setup_geode_mod(${PROJECT_NAME} DONT_INSTALL)
