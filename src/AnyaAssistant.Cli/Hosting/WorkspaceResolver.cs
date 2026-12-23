// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.CompilerServices;

using AnyaAssistant.Application.Workspaces;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Определяет и проверяет рабочую область так же, как composition root.
/// </summary>
internal static class WorkspaceResolver
{
    private static readonly ConditionalWeakTable<IConfiguration, object> WarnedConfigurations = new ();
    private static readonly object WarnGate = new ();

    public static string Resolve (
        IConfiguration configuration,
        WorkspaceManager manager)
        => Resolve (configuration, manager, warnOnDefault: true, Console.Error);

    public static string Resolve (
        IConfiguration configuration,
        WorkspaceManager manager,
        bool warnOnDefault)
        => Resolve (configuration, manager, warnOnDefault, Console.Error);

    public static string Resolve (
        IConfiguration configuration,
        WorkspaceManager manager,
        bool warnOnDefault,
        TextWriter warningWriter)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (manager);
        ArgumentNullException.ThrowIfNull (warningWriter);

        string? configuredRoot = configuration["Workspace:Root"];
        bool usesDefault = string.IsNullOrWhiteSpace (configuredRoot);
        string root = manager.OpenExisting (
            usesDefault ? Environment.CurrentDirectory : configuredRoot!);

        if (usesDefault && warnOnDefault && MarkWarned (configuration))
        {
            warningWriter.WriteLine (
                $"Рабочая область не задана: используется текущий каталог {root}. "
                + "Чтобы задать другой каталог, укажите Workspace:Root в appsettings.json "
                + "или переменную окружения ANYA_Workspace__Root.");
        }

        return root;
    }

    private static bool MarkWarned (IConfiguration configuration)
    {
        lock (WarnGate)
        {
            if (WarnedConfigurations.TryGetValue (configuration, out _))
            {
                return false;
            }

            WarnedConfigurations.Add (configuration, new object ());
            return true;
        }
    }
}
