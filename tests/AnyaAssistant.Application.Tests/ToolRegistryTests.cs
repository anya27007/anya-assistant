using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace AnyaAssistant.Application.Tests;

[TestClass]
public sealed class ToolRegistryTests
{
    [TestMethod]
    public void Register_And_Get_ReturnsRegisteredTool()
    {
        var registry = new ToolRegistry();
        var tool = new FakeTool("test.tool");

        registry.Register(tool);

        Assert.AreSame(tool, registry.Get("test.tool"));
    }

    [TestMethod]
    public void Get_UnknownName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        Assert.IsNull(registry.Get("missing.tool"));
    }

    [TestMethod]
    public void GetAll_ReturnsRegisteredTools()
    {
        var registry = new ToolRegistry();
        var first = new FakeTool("first.tool");
        var second = new FakeTool("second.tool");

        registry.Register(first);
        registry.Register(second);

        var tools = registry.GetAll();

        Assert.AreEqual(2, tools.Count);
        CollectionAssert.AreEquivalent(
            new ITool[] { first, second },
            tools.ToArray());
    }

    [TestMethod]
    public void Register_SameName_ThrowsAndKeepsOriginalTool()
    {
        var registry = new ToolRegistry();
        var original = new FakeTool("duplicate.tool");
        var duplicate = new FakeTool("duplicate.tool");

        registry.Register(original);

        AssertThrows<InvalidOperationException>(
            () => registry.Register(duplicate));

        Assert.AreSame(original, registry.Get("duplicate.tool"));
        Assert.AreEqual(1, registry.GetAll().Count);
    }

    [TestMethod]
    public void Register_NullTool_Throws()
    {
        var registry = new ToolRegistry();

        AssertThrows<ArgumentNullException>(
            () => registry.Register(null!));
    }

    [TestMethod]
    public void Register_EmptyName_Throws()
    {
        var registry = new ToolRegistry();

        AssertThrows<ArgumentException>(
            () => registry.Register(new FakeTool(" ")));
    }

    [TestMethod]
    public void Get_EmptyName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        Assert.IsNull(registry.Get(""));
        Assert.IsNull(registry.Get(" "));
    }

    private static TException AssertThrows<TException>(Action action)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException exception)
        {
            return exception;
        }
        catch (Exception exception)
        {
            Assert.Fail(
                $"Ожидалось исключение {typeof(TException).Name}, " +
                $"но получено {exception.GetType().Name}.");
        }

        Assert.Fail($"Ожидалось исключение {typeof(TException).Name}.");
        return null!;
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
