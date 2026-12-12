// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Workspaces;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Hosting;

/// <summary>
/// Определяет и проверяет рабочую область так же, как composition root.
/// </summary>
internal static class WorkspaceResolver
{
    public static string Resolve (
        IConfiguration configuration,
        WorkspaceManager manager)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (manager);

        return manager.OpenExisting (
            configuration["Workspace:Root"] ?? Environment.CurrentDirectory);
    }
}
