using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IPermissionService
{
    PermissionResult CheckPermission(PermissionRequest request);
}
