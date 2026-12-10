using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Permissions;

namespace AnyaAssistant.Application.Tests;

[TestClass]
public sealed class PermissionServiceTests
{
    private readonly PermissionService _permissionService =
        new(new RiskClassifier());

    [TestMethod]
    [DataRow(RiskLevel.Safe, PermissionDecision.Allow)]
    [DataRow(RiskLevel.Moderate, PermissionDecision.Allow)]
    [DataRow(RiskLevel.Dangerous, PermissionDecision.RequireConfirmation)]
    [DataRow(RiskLevel.Critical, PermissionDecision.RequireExplicitConfirmation)]
    public void CheckPermission_ReturnsExpectedDecision(
        RiskLevel riskLevel,
        PermissionDecision expectedDecision)
    {
        var request = new PermissionRequest
        {
            ToolName = "test_tool",
            RiskLevel = riskLevel
        };

        var result = _permissionService.CheckPermission(request);

        Assert.AreEqual(expectedDecision, result.Decision);
        Assert.IsFalse(string.IsNullOrWhiteSpace(result.Reason));
    }

    [TestMethod]
    public void CheckPermission_EmptyToolName_ReturnsDeny()
    {
        var request = new PermissionRequest
        {
            ToolName = "",
            RiskLevel = RiskLevel.Safe
        };

        var result = _permissionService.CheckPermission(request);

        Assert.AreEqual(PermissionDecision.Deny, result.Decision);
    }

    [TestMethod]
    public void CheckPermission_NullRequest_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => _permissionService.CheckPermission(null!));
    }
}
