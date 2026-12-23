// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Plugins.Code.Tools;

namespace AnyaAssistant.Plugins.Code;

public sealed class Plugin(PluginContext context) : IAnyaPlugin
{
    public IReadOnlyCollection<ITool> CreateTools()
    {
        string root = context.WorkspaceRoot;
        var git = new Git.GitClient(root, context.Processes);
        return
        [
            new ListFilesTool(root), new ReadFileTool(root), new SearchFilesTool(root),
            new ReviewedWriter(root), new EditFileTool(root), new DeleteFileTool(root, context.Files),
            new GitStatusTool(root, git), new GitLogTool(root, git), new GitDiffTool(root, git),
            new GitBranchTool(root, git), new GitCommitTool(root, git)
        ];
    }
}
