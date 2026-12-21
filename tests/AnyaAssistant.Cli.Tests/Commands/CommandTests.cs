// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Permissions;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Commands;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AnyaAssistant.Cli.Tests.Commands;
public sealed class CommandTests
{
    [Fact]
    public async Task ToolsCommand_ListsRegisteredTools ()
    {
        AgentService agent = CreateAgent (new FakeTool ("test.tool", "Test tool"));
        ToolsCommand command = new (agent);
        StringWriter output = new ();
        StringWriter error = new ();

        int code = await command.ExecuteAsync (
            Context (output, error),
            CancellationToken.None);

        Assert.Equal (0, code);
        Assert.Contains ("test.tool", output.ToString ());
        Assert.Equal (string.Empty, error.ToString ());
        Assert.NotNull (command.JsonResult);
    }

    [Fact]
    public async Task ToolCommand_SafeTool_ExecutesAndPrintsResult ()
    {
        AgentService agent = CreateAgent (new FakeTool ("test.tool", "Test tool"));
        ToolCommand command = new (agent, Settings ());
        StringWriter output = new ();
        StringWriter error = new ();

        int code = await command.ExecuteAsync (
            Context (output, error, "test.tool"),
            CancellationToken.None);

        Assert.Equal (0, code);
        Assert.Contains ("tool result", output.ToString ());
        Assert.Equal (string.Empty, error.ToString ());
    }

    [Fact]
    public async Task ToolCommand_UnknownTool_ReturnsExecutionError ()
    {
        AgentService agent = CreateAgent ();
        ToolCommand command = new (agent, Settings ());
        StringWriter output = new ();
        StringWriter error = new ();

        int code = await command.ExecuteAsync (
            Context (output, error, "missing.tool"),
            CancellationToken.None);

        Assert.Equal (1, code);
        Assert.Contains ("Инструмент «missing.tool» недоступен", error.ToString (), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ConfigCommand_HidesSecrets ()
    {
        IConfiguration configuration = new ConfigurationBuilder ()
            .AddInMemoryCollection (new Dictionary<string, string?>
            {
                ["Brain:Cloud:ApiKey"] = "secret",
                ["Brain:Provider"] = "cloud"
            })
            .Build ();

        ConfigCommand command = new (configuration, Settings ());
        StringWriter output = new ();

        int code = await command.ExecuteAsync (
            Context (output, new StringWriter ()),
            CancellationToken.None);

        Assert.Equal (0, code);
        Assert.Contains ("Brain:Provider = cloud", output.ToString ());
        Assert.DoesNotContain ("secret", output.ToString ());
    }

    [Fact]
    public async Task WorkspaceCommand_PrintsConfiguredRoot ()
    {
        string root = Path.Combine (
            Path.GetTempPath (),
            $"anya-cli-tests-{Guid.NewGuid ():N}");

        Directory.CreateDirectory (root);

        try
        {
            IConfiguration configuration = new ConfigurationBuilder ()
                .AddInMemoryCollection (new Dictionary<string, string?>
                {
                    ["Workspace:Root"] = root
                })
                .Build ();

            WorkspaceCommand command = new (configuration, new WorkspaceManager ());
            StringWriter output = new ();

            int code = await command.ExecuteAsync (
                Context (output, new StringWriter ()),
                CancellationToken.None);

            Assert.Equal (0, code);
            Assert.Equal (root, output.ToString ().Trim ());
        }
        finally
        {
            Directory.Delete (root, recursive: true);
        }
    }

    [Fact]
    public async Task ToolCommand_DangerousTool_NonInteractive_IsDenied ()
    {
        FakeTool tool = new ("test.dangerous", "Dangerous tool", RiskLevel.Dangerous);
        AgentService agent = CreateAgent (tool);
        ToolCommand command = new (agent, Settings ());
        StringWriter output = new ();
        StringWriter error = new ();

        int code = await command.ExecuteAsync (
            Context (output, error, "test.dangerous"),
            CancellationToken.None);

        Assert.Equal (1, code);
        Assert.Equal (0, tool.ExecutionCount);
        Assert.Contains ("отклонил", error.ToString (), StringComparison.OrdinalIgnoreCase);
    }

    private static CliCommandContext Context (
        TextWriter output,
        TextWriter error,
        params string[] arguments) =>
        new (output, error, Services: null!, arguments);

    private static CliSettings Settings () => new (
        UseColor: true,
        Json: false,
        NonInteractive: true,
        DataDirectory: Path.GetTempPath (),
        LogLevel.Information);

    private static AgentService CreateAgent (params ITool[] tools)
    {
        ToolRegistry registry = new ();

        foreach (ITool tool in tools)
        {
            registry.Register (tool);
        }

        return new AgentService (
            new FakeBrain (),
            registry,
            new PermissionService (new RiskClassifier ()));
    }

    private sealed class FakeBrain : IBrain
    {
        public Task<BrainResponse> ProcessAsync (
            BrainRequest request,
            CancellationToken cancellationToken = default) =>
            Task.FromResult (new BrainResponse ());
    }

    private sealed class FakeTool : ITool
    {
        public FakeTool (string name, string description, RiskLevel riskLevel = RiskLevel.Safe)
        {
            Name = name;
            Description = description;
            RiskLevel = riskLevel;
        }

        public string Name { get; }
        public string Description { get; }
        public RiskLevel RiskLevel { get; }
        public string ParametersJsonSchema => "{}";
        public int ExecutionCount { get; private set; }

        public Task<string> ExecuteAsync (
            string arguments,
            CancellationToken cancellationToken = default)
        {
            ExecutionCount++;
            return Task.FromResult ("tool result");
        }
    }
}
