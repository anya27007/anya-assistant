// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Workspaces;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Commands;

/// <summary>Команда <c>/workspace</c> — рабочая область в чате.</summary>
internal sealed class WorkspaceChatCommand : IChatCommand
{
    private readonly IConfiguration _configuration;
    private readonly WorkspaceManager _workspaceManager;

    public WorkspaceChatCommand (
        IConfiguration configuration,
        WorkspaceManager workspaceManager)
    {
        ArgumentNullException.ThrowIfNull (configuration);
        ArgumentNullException.ThrowIfNull (workspaceManager);
        _configuration = configuration;
        _workspaceManager = workspaceManager;
    }

    public string Name => "/workspace";

    public string Description => "показать рабочую область";

    /// <inheritdoc />
    public ValueTask ExecuteAsync (
        ChatCommandContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull (context);
        cancellationToken.ThrowIfCancellationRequested ();

        context.Host.WriteSystemMessage (
            CommandInfo.Workspace (_configuration, _workspaceManager));

        return ValueTask.CompletedTask;
    }
}
