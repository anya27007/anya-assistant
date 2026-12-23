using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Tools;

namespace AnyaAssistant.Brains.CommandOnly;

/// <summary>Связывает фразы с командами режима без ИИ.</summary>
public sealed class CommandRegistry
{
    private readonly Dictionary<string, IReadOnlyList<TextCommandParser.Command>> _entries =
        new(StringComparer.OrdinalIgnoreCase);

    public CommandRegistry(IEnumerable<KeyValuePair<string, CommandAction[]>> bindings)
    {
        foreach (var (phrase, actions) in bindings)
        {
            var trigger = TextCommandParser.Normalize(phrase);
            if (trigger.Length is 0 or > 512 || trigger.StartsWith('/') || trigger.Any(char.IsControl))
                throw new ArgumentException($"Недопустимая фраза команды «{phrase}».", nameof(bindings));
            if (_entries.ContainsKey(trigger))
                throw new ArgumentException($"Команда «{phrase}» уже существует.", nameof(bindings));

            if (actions is null || actions.Length is 0 or > TextCommandParser.MaxCommands)
                throw new ArgumentException($"Для команды «{phrase}» укажите от 1 до {TextCommandParser.MaxCommands} действий.", nameof(bindings));

            var steps = new List<TextCommandParser.Command>(actions.Length);
            foreach (var action in actions)
            {
                if (action is null || string.IsNullOrWhiteSpace(action.ToolName) ||
                    action.Arguments.ValueKind != JsonValueKind.Object ||
                    (action.OpenFoundSite && action.ToolName != ToolNames.FindSite))
                    throw new ArgumentException($"Некорректное действие команды «{phrase}».", nameof(bindings));

                steps.Add(new TextCommandParser.Command(action.ToolName, new ToolCallRequest
                {
                    ToolName = action.ToolName,
                    Arguments = JsonSerializer.Serialize(action.Arguments)
                }, action.OpenFoundSite));
            }

            _entries.Add(trigger, steps);
        }
    }

    public CommandRegistry(IEnumerable<KeyValuePair<string, string[]>> bindings)
        : this(bindings.Select(entry =>
            KeyValuePair.Create(entry.Key, ParseActions(entry.Key, entry.Value))))
    {
    }

    public static CommandAction[] ParseActions(string phrase, string[] actions) => actions.Select(action =>
    {
        var parsed = TextCommandParser.Parse(action?.Trim() ?? string.Empty);
        if (parsed.Count != 1)
            throw new ArgumentException($"Для команды «{phrase}» не удалось распознать одно действие в «{action}».", nameof(actions));

        var step = parsed[0];
        using var arguments = JsonDocument.Parse(step.Call.Arguments);
        return new CommandAction(step.Call.ToolName, arguments.RootElement.Clone(), step.OpenFoundSite);
    }).ToArray();

    public static string NormalizePhrase(string phrase) => TextCommandParser.Normalize(phrase);

    public bool Contains(string phrase) => Find(phrase) != null;

    internal IReadOnlyList<TextCommandParser.Command>? Find(string message) =>
        _entries.GetValueOrDefault(TextCommandParser.Normalize(message));
}
