namespace AnyaAssistant.Abstractions.Interfaces;

/// <summary>Инструмент, который заранее фиксирует конкретное действие для подтверждения.</summary>
public interface IPreparedConfirmation : IConfirmationDescriber
{
    PreparedConfirmationAction PrepareAction(string arguments);
}

/// <summary>Неизменяемое описание и исполнение действия, показанного пользователю.</summary>
public sealed class PreparedConfirmationAction
{
    public string Prompt { get; }
    private readonly Func<CancellationToken, Task<string>> _execute;

    public PreparedConfirmationAction(
        string prompt,
        Func<CancellationToken, Task<string>> execute)
    {
        Prompt = string.IsNullOrWhiteSpace(prompt)
            ? throw new ArgumentException("Текст подтверждения не может быть пустым.", nameof(prompt))
            : prompt;
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
    }

    public Task<string> ExecuteAsync(CancellationToken cancellationToken)
        => _execute(cancellationToken);
}
