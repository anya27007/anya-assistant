namespace AnyaAssistant.Abstractions.Interfaces;

public sealed record Turn(string Question, string Answer);

public interface IConversationStore
{
    IReadOnlyList<Turn> Recent();
    void Save(string question, string answer);
    void Audit(string tool, string status);
}

public interface ISecretStore
{
    string? Read(string target);

    /// <summary>Сохраняет секрет. Реализации могут не поддерживать запись.</summary>
    void Write(string target, string value)
        => throw new NotSupportedException("Хранилище секретов не поддерживает запись.");

    /// <summary>Удаляет секрет, если он есть.</summary>
    void Delete(string target)
        => throw new NotSupportedException("Хранилище секретов не поддерживает удаление.");
}
