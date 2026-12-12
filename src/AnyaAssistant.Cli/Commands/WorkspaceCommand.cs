// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Workspaces;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>workspace</c> — текущая рабочая область.</summary>
internal sealed class WorkspaceCommand : ICliCommand, ICliCommandJsonResult
{
    private readonly IConfiguration _configuration;
    private readonly WorkspaceManager _workspaceManager;

    public WorkspaceCommand (
        IConfiguration configuration,
        WorkspaceManager workspaceManager)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (workspaceManager);
        _configuration = configuration;
        _workspaceManager = workspaceManager;
    }

    public string Name => "workspace";

    public string Description => "показать рабочую область";

    public object? JsonResult { get; private set; }

    /// <inheritdoc />
    public ValueTask<int> ExecuteAsync (
        CliCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        JsonResult = null;

        if (context.Arguments.Count > 0)
        {
            context.Error.WriteLine (
                "Использование: anya-assistant workspace. Рабочая область задаётся настройкой Workspace:Root.");
            return ValueTask.FromResult (2);
        }

        cancellationToken.ThrowIfCancellationRequested ();

        string root = CommandInfo.Workspace (_configuration, _workspaceManager);
        JsonResult = new { root };
        context.Out.WriteLine (root);
        return ValueTask.FromResult (0);
    }
}
