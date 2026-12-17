cmake_minimum_required(VERSION 3.25)
project(SLJukeboxWasapi LANGUAGES CXX)

if(NOT WIN32)
  message(FATAL_ERROR "The Streamlabs audio helper is Windows-only.")
endif()

add_library(sljukebox_wasapi STATIC WasapiOutput.cpp)
target_compile_features(sljukebox_wasapi PUBLIC cxx_std_20)
target_include_directories(sljukebox_wasapi PUBLIC ${CMAKE_CURRENT_SOURCE_DIR})
target_compile_definitions(sljukebox_wasapi PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(sljukebox_wasapi PUBLIC ole32 uuid avrt)
if(MSVC)
  target_compile_options(sljukebox_wasapi PRIVATE /W4 /permissive-)
endif()


# Compile the existing local-song decoder without pulling in the OBS SDK. Keeping this
# independently buildable is the first extraction seam for the standalone playback core.
add_library(sljukebox_decoder STATIC
    ../obs-plugin/Decoder.cpp
)
target_compile_features(sljukebox_decoder PUBLIC cxx_std_20)
target_include_directories(sljukebox_decoder PUBLIC
    ${CMAKE_CURRENT_SOURCE_DIR}/../obs-plugin
    ${CMAKE_CURRENT_SOURCE_DIR}/../vendor
)
target_compile_definitions(sljukebox_decoder PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(sljukebox_decoder PRIVATE mfplat mfreadwrite mfuuid ole32)


# Compile the same authenticated packet/key and clock code used by the OBS receiver, without OBS.
add_executable(sljukebox_protocol_smoke ProtocolSmoke.cpp)
target_compile_features(sljukebox_protocol_smoke PRIVATE cxx_std_20)
target_compile_definitions(sljukebox_protocol_smoke PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_include_directories(sljukebox_protocol_smoke PRIVATE
    ${CMAKE_CURRENT_SOURCE_DIR}/../src
    ${CMAKE_CURRENT_SOURCE_DIR}/../obs-plugin
)
target_link_libraries(sljukebox_protocol_smoke PRIVATE ole32 shell32 ws2_32)

enable_testing()
add_test(NAME sljukebox_protocol_smoke COMMAND sljukebox_protocol_smoke)

# Small Windows-only routing test: decode a local file and send it to the default
# Multimedia render endpoint. This validates the WASAPI -> virtual-cable path only;
# it is not the Geometry Dash packet receiver.
add_executable(sljukebox_audio_test AudioFileTest.cpp)
target_compile_features(sljukebox_audio_test PRIVATE cxx_std_20)
target_compile_definitions(sljukebox_audio_test PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN)
target_link_libraries(sljukebox_audio_test PRIVATE sljukebox_wasapi sljukebox_decoder ole32)
