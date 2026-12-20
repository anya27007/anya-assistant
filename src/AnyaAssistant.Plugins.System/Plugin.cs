// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Plugins.System.Tools;

namespace AnyaAssistant.Plugins.System;

public sealed class Plugin(PluginContext context) : IAnyaPlugin
{
    public IReadOnlyCollection<ITool> CreateTools() =>
    [
        new GetDateTimeTool(), new GetEnvironmentTool(), new GetSystemInfoTool(),
        new ListProcessesTool(), new OpenAppTool(context.Applications),
        new RunCommandTool(context.Terminal, context.WorkspaceRoot)
    ];
}
