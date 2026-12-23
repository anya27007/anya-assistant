// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using System.Text;

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Снимок состояния CLI и прикладного ядра.</summary>
internal sealed record StatusInfo (
    string Version,
    string BrainProvider,
    string WorkspaceRoot,
    int ToolCount,
    string DataDirectory,
    string LogLevel,
    bool Json,
    bool NonInteractive,
    bool UseColor);

/// <summary>
/// Общее формирование данных для one-shot и slash-команд.
/// </summary>
internal static class CommandInfo
{
    public static SortedDictionary<string, string> Settings (
        IConfiguration configuration,
        CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (settings);

        return new SortedDictionary<string, string> (StringComparer.OrdinalIgnoreCase)
        {
            ["Brain:Cloud:Endpoint"] = Value (configuration["Brain:Cloud:Endpoint"]),
            ["Brain:Cloud:Model"] = Value (configuration["Brain:Cloud:Model"]),
            ["Brain:Local:Endpoint"] = Value (configuration["Brain:Local:Endpoint"]),
            ["Brain:Local:Model"] = Value (configuration["Brain:Local:Model"]),
            ["Brain:Provider"] = BrainProvider (configuration),
            ["Cli:DataDirectory"] = settings.DataDirectory,
            ["Cli:Json"] = settings.Json.ToString (),
            ["Cli:LogLevel"] = settings.LogLevel.ToString (),
            ["Cli:NonInteractive"] = settings.NonInteractive.ToString (),
            ["Cli:UseColor"] = settings.UseColor.ToString (),
            ["Plugins:Directory"] = Value (
                configuration["Plugins:Directory"]
                ?? PluginLoader.GetDefaultDirectory ()),
            ["Plugins:Enabled"] = string.IsNullOrWhiteSpace (
                configuration["Plugins:Enabled"])
                ? "true"
                : configuration["Plugins:Enabled"]!,
            ["WebSearch:Endpoint"] = Value (configuration["WebSearch:Endpoint"]),
            ["WebSearch:Provider"] = Value (configuration["WebSearch:Provider"]),
            ["Workspace:Root"] = Value (
                configuration["Workspace:Root"] ?? Environment.CurrentDirectory)
        };
    }

    public static string Workspace (
        IConfiguration configuration,
        WorkspaceManager workspaceManager) =>
        WorkspaceResolver.Resolve (configuration, workspaceManager);

    public static StatusInfo Status (
        AgentService agent,
        IConfiguration configuration,
        WorkspaceManager workspaceManager,
        CliSettings settings)
    {
        ArgumentNullException.ThrowIfNull (agent);

        return new StatusInfo (
            CurrentVersion (),
            BrainProvider (configuration),
            Workspace (configuration, workspaceManager),
            agent.GetTools ().Count,
            settings.DataDirectory,
            settings.LogLevel.ToString (),
            settings.Json,
            settings.NonInteractive,
            settings.UseColor);
    }

    public static string FormatTools (IReadOnlyList<ToolSummary> tools)
    {
        ArgumentNullException.ThrowIfNull (tools);

        if (tools.Count == 0)
        {
            return "Инструменты не зарегистрированы.";
        }

        StringBuilder builder = new ();

        foreach (ToolSummary tool in tools)
        {
            builder.AppendLine (
                TerminalText.Sanitize (
                    $"{tool.Name}  [{tool.RiskLevel}]  {tool.Description}"));
        }

        return builder.ToString ().TrimEnd ();
    }

    public static string FormatSettings (IReadOnlyDictionary<string, string> settings)
    {
        ArgumentNullException.ThrowIfNull (settings);

        StringBuilder builder = new ();

        foreach ((string key, string value) in settings)
        {
            builder.AppendLine (TerminalText.Sanitize ($"{key} = {value}"));
        }

        return builder.ToString ().TrimEnd ();
    }

    public static string FormatStatus (StatusInfo status)
    {
        ArgumentNullException.ThrowIfNull (status);

        return TerminalText.Sanitize (string.Join (
            Environment.NewLine,
            $"Версия: {status.Version}",
            $"Brain: {status.BrainProvider}",
            $"Рабочая область: {status.WorkspaceRoot}",
            $"Инструментов: {status.ToolCount}",
            $"Каталог данных: {status.DataDirectory}",
            $"Уровень логов: {status.LogLevel}",
            $"JSON: {status.Json}",
            $"Non-interactive: {status.NonInteractive}",
            $"Цвет: {status.UseColor}"));
    }

    public static string CurrentVersion ()
    {
        Assembly assembly = typeof (CommandInfo).Assembly;

        string? informational = assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute> ()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace (informational))
        {
            return informational;
        }

        return assembly.GetName ().Version?.ToString () ?? "0.0.0";
    }

    private static string Value (string? value) =>
        string.IsNullOrWhiteSpace (value) ? "(не задано)" : value;

    private static string BrainProvider (IConfiguration configuration) =>
        string.IsNullOrWhiteSpace (configuration["Brain:Provider"])
            ? "command-only"
            : configuration["Brain:Provider"]!;
}
