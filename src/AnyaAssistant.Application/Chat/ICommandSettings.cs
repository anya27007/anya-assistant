using System.Text.Json.Serialization;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Application.Chat;

public sealed record CommandBinding(string Phrase, CommandAction[] Actions)
{
    public string[] Aliases { get; init; } = [];

    [JsonIgnore]
    public IEnumerable<string> Phrases => Aliases.Prepend(Phrase);

    public string Describe() => $"{string.Join(" / ", Phrases)} → {string.Join(" + ", Actions.Select(action => $"{action.ToolName} {action.Arguments.GetRawText()}"))}";
}

public interface ICommandSettings
{
    IReadOnlyList<CommandBinding> List();

    IBrain? Resolve(string phrase);

    void Add(string phrase, string[] actions);

    IReadOnlyList<ToolDefinition> GetTools();

    void Save(string? originalPhrase, string phrase, CommandAction[] actions, string[]? aliases = null);

    void AddAlias(string phrase, string newPhrase);

    void Remove(string phrase);
}
