namespace AnyaAssistant.Abstractions.Tools;

/// <summary>Канонические имена инструментов. Brain, реестр и тесты используют только эти константы.</summary>
public static class ToolNames
{
    public const string GetDateTime = "system.get_datetime";
    public const string ListFiles = "code.list_files";
    public const string ReadFile = "code.read_file";
    public const string WriteFile = "code.write_file";
    public const string EditFile = "code.edit_file";
    public const string SearchFiles = "code.search_files";
    public const string GetSystemInfo = "system.get_system_info";
    public const string GetEnvironment = "system.get_environment";
    public const string ListProcesses = "system.list_processes";
    public const string WebSearch = "web.search";
    public const string WebFetch = "web.fetch";
    public const string FindSite = "web.find_site";
    public const string OpenSite = "web.open";
    public const string OpenApp = "system.open_app";
}
