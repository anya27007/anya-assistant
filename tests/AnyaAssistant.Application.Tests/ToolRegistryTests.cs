
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using AnyaAssistant.Abstractions.Enums;

namespace AnyaAssistant.Application.Tests;

[TestClass]
public class ToolRegistryTests
{
    [TestMethod]
    public void Register_And_Get_ReturnsRegisteredTool()
    {
        var registry = new ToolRegistry();
        var tool = new TestTool();

        registry.Register(tool);
        var result = registry.Get("test_tool");

        Assert.AreSame(tool, result);
    }

    [TestMethod]
    public void Get_UnknownName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        var result = registry.Get("unknown_tool");

        Assert.IsNull(result);
    }

    [TestMethod]
    public void GetAll_ReturnsRegisteredTools()
    {
        var registry = new ToolRegistry();
        var firstTool = new TestTool();
        var secondTool = new AnotherTestTool();

        registry.Register(firstTool);
        registry.Register(secondTool);

        var result = registry.GetAll();

        Assert.AreEqual(2, result.Count);
        Assert.IsTrue(result.Contains(firstTool));
        Assert.IsTrue(result.Contains(secondTool));
    }

    [TestMethod]
    public void Register_SameName_ReplacesPreviousTool()
    {
        var registry = new ToolRegistry();
        var firstTool = new TestTool();
        var secondTool = new TestTool();

        registry.Register(firstTool);
        registry.Register(secondTool);

        Assert.AreSame(secondTool, registry.Get("test_tool"));
        Assert.AreEqual(1, registry.GetAll().Count);
    }

    [TestMethod]
    public void Register_NullTool_ThrowsArgumentNullException()
    {
        var registry = new ToolRegistry();

        Assert.Throws<ArgumentNullException>(
            () => registry.Register(null!));
    }

    [TestMethod]
    public void Register_EmptyName_ThrowsArgumentException()
    {
        var registry = new ToolRegistry();
        var tool = new EmptyNameTool();

        Assert.Throws<ArgumentException>(
            () => registry.Register(tool));
    }

    [TestMethod]
    public void Get_EmptyName_ReturnsNull()
    {
        var registry = new ToolRegistry();

        var result = registry.Get("");

        Assert.IsNull(result);
    }


    private class TestTool : ITool
    {
        public string Name => "test_tool";
        public string Description => "Тестовый инструмент";
        public RiskLevel RiskLevel => RiskLevel.Low;

        public string ParametersJsonSchema =>
            "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult("Успешно");
        }
    }

    private class AnotherTestTool : ITool
    {
        public string Name => "another_tool";
        public string Description => "Другой тестовый инструмент";
        public RiskLevel RiskLevel => RiskLevel.Low;

        public string ParametersJsonSchema =>
            "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult("Успешно");
        }
    }

    private class EmptyNameTool : ITool
    {
        public string Name => "";
        public string Description => "Инструмент с пустым именем";
        public RiskLevel RiskLevel => RiskLevel.Low;

        public string ParametersJsonSchema =>
            "{\"type\":\"object\",\"properties\":{},\"additionalProperties\":false}";

        public Task<string> ExecuteAsync(
            string arguments,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult("Успешно");
        }
    }

}
