namespace AnyaAssistant.Abstractions.Enums;

/// <summary>
/// Уровень риска действия. Одна согласованная модель:
/// <list type="bullet">
/// <item><description><see cref="Safe"/> — чтение и поиск без сети (файлы, справка, время). Выполняется автоматически.</description></item>
/// <item><description><see cref="Moderate"/> — только чтение из сети (web.fetch/web.search). Выполняется автоматически; при «заражении» сессии локальными файлами такой вызов повышается до <see cref="Dangerous"/>.</description></item>
/// <item><description><see cref="Dangerous"/> — необратимые записи, запуск приложений, удаление. Требует подтверждения пользователя.</description></item>
/// <item><description><see cref="Critical"/> — права администратора, реестр, службы. Требует отдельного явного подтверждения.</description></item>
/// </list>
/// <para>
/// <see cref="Moderate"/> также зарезервирован для записывающих операций, которые можно
/// откатить через контрольную точку (checkpoint/undo). Пока универсального механизма
/// отката нет, запись файлов (<c>code.write_file</c>) остаётся <see cref="Dangerous"/>.
/// </para>
/// </summary>
public enum RiskLevel
{
    /// <summary>Чтение и поиск без сети. Выполняется автоматически.</summary>
    Safe,

    /// <summary>
    /// Только чтение из сети (web.fetch/web.search); автоматически, но повышается до
    /// <see cref="Dangerous"/>, если в этой сессии уже читались локальные файлы.
    /// Зарезервирован также для записывающих операций с checkpoint/undo.
    /// </summary>
    Moderate,

    /// <summary>Необратимые записи, запуск программ, удаление. Нужно подтверждение пользователя.</summary>
    Dangerous,

    /// <summary>Права администратора, реестр, службы. Нужно отдельное явное подтверждение.</summary>
    Critical
}
