using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Tools;
using Xunit;

namespace AnyaAssistant.Application.Tests;

public sealed class ToolRegistryTests
{
    [Fact]
    public void Register_And_Get_ReturnsRegisteredTool()
    {
        var registry = new ToolRegistry();
        var tool = new FakeTool("test.tool");

        registry.Register(tool);

        Assert.Same(tool, registry.Get("test.tool"));
    }

    [Fact]
    public void Get_UnknownName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        Assert.Null(registry.Get("missing.tool"));
    }

    [Fact]
    public void GetAll_ReturnsRegisteredTools()
    {
        var registry = new ToolRegistry();
        var first = new FakeTool("first.tool");
        var second = new FakeTool("second.tool");

        registry.Register(first);
        registry.Register(second);

        var tools = registry.GetAll();

        Assert.Equal(2, tools.Count);
        Assert.Contains(first, tools);
        Assert.Contains(second, tools);
    }

    [Fact]
    public void Register_SameName_ThrowsAndKeepsOriginalTool()
    {
        var registry = new ToolRegistry();
        var original = new FakeTool("duplicate.tool");
        var duplicate = new FakeTool("duplicate.tool");

        registry.Register(original);

        Assert.Throws<InvalidOperationException>(
            () => registry.Register(duplicate));

        Assert.Same(original, registry.Get("duplicate.tool"));
        Assert.Equal(1, registry.GetAll().Count);
    }

    [Fact]
    public void Register_NullTool_Throws()
    {
        var registry = new ToolRegistry();

        Assert.Throws<ArgumentNullException>(
            () => registry.Register(null!));
    }

    [Fact]
    public void Register_EmptyName_Throws()
    {
        var registry = new ToolRegistry();

        Assert.Throws<ArgumentException>(
            () => registry.Register(new FakeTool(" ")));
    }

    [Fact]
    public void Get_EmptyName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        Assert.Null(registry.Get(""));
        Assert.Null(registry.Get(" "));
    }

    private sealed class FakeTool(string name) : ITool
    {
        public string Name { get; } = name;
        public string Description => "Test tool";
        public AnyaAssistant.Abstractions.Enums.RiskLevel RiskLevel =>
            AnyaAssistant.Abstractions.Enums.RiskLevel.Safe;
        public string ParametersJsonSchema => "{}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult("{}");
        }
    }
}
