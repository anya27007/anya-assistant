namespace AnyaAssistant.Abstractions.Enums;

/// <summary>Уровень риска действия. Совпадает с ТЗ v0.5 и README.</summary>
public enum RiskLevel
{
    /// <summary>Чтение, поиск, сборка, тесты. Выполняется автоматически.</summary>
    Safe,

    /// <summary>Изменение файлов в рабочей области. Выполняется автоматически.</summary>
    Moderate,

    /// <summary>Запуск программ, удаление, сеть. Нужно подтверждение пользователя.</summary>
    Dangerous,

    /// <summary>Права администратора, реестр, службы. Нужно отдельное явное подтверждение.</summary>
    Critical
}
