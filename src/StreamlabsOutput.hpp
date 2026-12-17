#pragma once
#ifdef _WIN32
#include "Bridge.hpp"
namespace separate_song::streamlabs_output {
void start();
void shutdown();
void setEnabled(bool enabled);
void setOutputDevice(std::string deviceName);
void publish(Snapshot const& snapshot);
}
#endif
