using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>
/// Контракт сервиса проверки разрешений.
/// </summary>
public interface IPermissionService
{
    /// <summary>
    /// Проверяет, разрешено ли выполнение действия.
    /// </summary>
    PermissionResult CheckPermission(PermissionRequest request);
}
