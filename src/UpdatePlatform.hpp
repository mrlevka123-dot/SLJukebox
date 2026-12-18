#pragma once
#include <filesystem>
#include <string>
#include <vector>

namespace update_platform {
// Any supported desktop audio host process, from any path.
bool audioHostRunning();
// An update setup holds its lock.
bool setupWaiting();
bool underWine();
// Some existing part of the path is a symlink, junction or other reparse point.
bool pathHasLink(std::filesystem::path const& path);
// Whether a setup started now would survive GD's exit.
enum class Job {
    Free,
    Breakaway,
    Trapped
};
Job job();
// Starts program with args, no shell. On macOS program is /bin/zsh and args[0] the script.
bool startSetup(
    std::filesystem::path const& program, std::vector<std::string> const& args, bool breakaway
);
#ifdef __APPLE__
bool unzip(std::filesystem::path const& zip, std::filesystem::path const& into);
std::filesystem::path gdBundle();
#endif
} // namespace update_platform
