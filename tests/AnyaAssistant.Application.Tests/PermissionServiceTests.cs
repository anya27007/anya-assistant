using AnyaAssistant.Abstractions.Enums;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Permissions;
using Xunit;

namespace AnyaAssistant.Application.Tests;

public sealed class PermissionServiceTests
{
    private readonly PermissionService _permissionService =
        new(new RiskClassifier());

    [Theory]
    [InlineData(RiskLevel.Safe, PermissionDecision.Allow)]
    [InlineData(RiskLevel.Moderate, PermissionDecision.Allow)]
    [InlineData(RiskLevel.Dangerous, PermissionDecision.RequireConfirmation)]
    [InlineData(RiskLevel.Critical, PermissionDecision.RequireExplicitConfirmation)]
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

        Assert.Equal(expectedDecision, result.Decision);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Fact]
    public void CheckPermission_EmptyToolName_ReturnsDeny()
    {
        var request = new PermissionRequest
        {
            ToolName = "",
            RiskLevel = RiskLevel.Safe
        };

        var result = _permissionService.CheckPermission(request);

        Assert.Equal(PermissionDecision.Deny, result.Decision);
    }

    [Fact]
    public void CheckPermission_NullRequest_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(
            () => _permissionService.CheckPermission(null!));
    }
}
