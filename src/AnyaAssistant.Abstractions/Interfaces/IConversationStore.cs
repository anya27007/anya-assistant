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
}
