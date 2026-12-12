namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>
/// Необязательный интерфейс инструмента. Даёт пользователю понятный текст запроса подтверждения.
/// Метод не должен выполнять действие.
/// </summary>
public interface IConfirmationDescriber
{
    string DescribeAction(string arguments);
}
