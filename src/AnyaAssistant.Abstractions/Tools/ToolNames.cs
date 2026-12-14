// SPDX-License-Identifier: GPL-3.0-or-later

namespace AnyaAssistant.Abstractions.Tools;

/// <summary>Канонические имена инструментов. Brain, плагины и тесты должны ссылаться на эти константы.</summary>
public static class ToolNames
{
    public const string GetDateTime = "system.get_datetime";
    public const string ListFiles = "code.list_files";
    public const string ReadFile = "code.read_file";
    public const string WriteFile = "code.write_file";
    public const string EditFile = "code.edit_file";
    public const string DeleteFile = "code.delete_file";
    public const string SearchFiles = "code.search_files";
    public const string GitStatus = "code.git_status";
    public const string GitLog = "code.git_log";
    public const string GitDiff = "code.git_diff";
    public const string GitBranch = "code.git_branch";
    public const string GitCommit = "code.git_commit";
    public const string GetSystemInfo = "system.get_system_info";
    public const string GetEnvironment = "system.get_environment";
    public const string ListProcesses = "system.list_processes";
    public const string RunCommand = "system.run_command";
    public const string WebSearch = "web.search";
    public const string WebFetch = "web.fetch";
    public const string FindSite = "web.find_site";
    public const string OpenSite = "web.open";
    public const string OpenApp = "system.open_app";
}
