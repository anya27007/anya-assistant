using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Tools;
using AnyaAssistant.Brains.CommandOnly;
using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Runtime;

internal sealed class CommandRegistryStore(string dataDirectory, IConfiguration configuration, ToolRegistry tools) : ICommandSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic),
        WriteIndented = true
    };

    private readonly string _directory = Path.Combine(dataDirectory, "commands");

    private string FilePath => Path.Combine(_directory, "commands.json");

    private static CommandRegistry Compile(IEnumerable<CommandBinding> bindings) =>
        new(bindings.SelectMany(binding => binding.Phrases.Select(phrase =>
            KeyValuePair.Create(phrase, binding.Actions))));

    public CommandRegistry LoadRegistry() => Compile(LoadBindings());

    public IReadOnlyList<CommandBinding> List()
    {
        var bindings = LoadBindings();
        _ = Compile(bindings);
        return bindings;
    }

    public IBrain? Resolve(string phrase)
    {
        var registry = LoadRegistry();
        return registry.Contains(phrase) ? new CommandOnlyBrain(loadRegistry: () => registry) : null;
    }

    public IReadOnlyList<ToolDefinition> GetTools() =>
        tools.GetDefinitions().OrderBy(tool => tool.Name, StringComparer.Ordinal).ToArray();

    public void Add(string phrase, string[] actions) => Save(null, phrase, CommandRegistry.ParseActions(phrase, actions));

    public void Save(string? originalPhrase, string phrase, CommandAction[] actions, string[]? aliases = null)
    {
        Directory.CreateDirectory(_directory);
        using var writeLock = OpenWriteLock();
        var bindings = ReadFile() ?? ReadLegacySettings();
        var previous = originalPhrase == null ? null : Find(bindings, originalPhrase);
        var binding = new CommandBinding(phrase.Trim(), actions)
        {
            Aliases = aliases?.Select(alias => alias.Trim()).ToArray() ?? previous?.Aliases ?? []
        };
        if (previous == null)
            bindings.Add(binding);
        else
            bindings[bindings.IndexOf(previous)] = binding;

        _ = Compile(bindings);
        foreach (var action in actions)
        {
            var tool = tools.Get(action.ToolName)
                ?? throw new ArgumentException($"Инструмент «{action.ToolName}» недоступен. Проверьте плагины.", nameof(actions));
            ToolArgumentValidator.Validate(action.Arguments.GetRawText(), tool.ParametersJsonSchema);
        }

        WriteFile(bindings);
    }

    private static CommandBinding Find(List<CommandBinding> bindings, string phrase)
    {
        var target = CommandRegistry.NormalizePhrase(phrase);
        return bindings.Find(binding => binding.Phrases.Any(name =>
            CommandRegistry.NormalizePhrase(name).Equals(target, StringComparison.OrdinalIgnoreCase)))
            ?? throw new InvalidOperationException($"Команда «{phrase}» уже изменена или удалена.");
    }

    public void AddAlias(string phrase, string newPhrase)
    {
        Directory.CreateDirectory(_directory);
        using var writeLock = OpenWriteLock();
        var bindings = ReadFile() ?? ReadLegacySettings();
        var binding = Find(bindings, phrase);
        bindings[bindings.IndexOf(binding)] = binding with { Aliases = [.. binding.Aliases, newPhrase.Trim()] };
        _ = Compile(bindings);
        WriteFile(bindings);
    }

    public void Remove(string phrase)
    {
        Directory.CreateDirectory(_directory);
        using var writeLock = OpenWriteLock();
        var bindings = ReadFile() ?? ReadLegacySettings();
        bindings.Remove(Find(bindings, phrase));

        WriteFile(bindings);
    }

    private List<CommandBinding> LoadBindings()
    {
        var bindings = ReadFile();
        if (bindings != null)
            return bindings;

        bindings = ReadLegacySettings();
        if (bindings.Count == 0)
            return bindings;

        Directory.CreateDirectory(_directory);
        using var writeLock = OpenWriteLock();
        var existing = ReadFile();
        if (existing != null)
            return existing;

        _ = Compile(bindings);
        WriteFile(bindings);
        return bindings;
    }

    private FileStream OpenWriteLock() =>
        new(Path.Combine(_directory, "commands.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private List<CommandBinding> ReadLegacySettings() =>
        configuration.GetSection("Brain:CommandOnly:Commands").GetChildren()
            .Select(command => new CommandBinding(command.Key, CommandRegistry.ParseActions(command.Key,
                command.GetChildren().Select(action => action.Value ?? string.Empty).ToArray()))).ToList();

    private List<CommandBinding>? ReadFile()
    {
        try
        {
            using var stream = new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var root = JsonSerializer.Deserialize<JsonElement>(stream, JsonOptions);
            if (root.ValueKind == JsonValueKind.Array)
            {
                var bindings = root.Deserialize<List<CommandBinding>>(JsonOptions) ?? throw new JsonException();
                if (bindings.Any(binding => binding == null || string.IsNullOrWhiteSpace(binding.Phrase)
                    || binding.Aliases == null || binding.Aliases.Any(string.IsNullOrWhiteSpace)))
                    throw new JsonException();
                return bindings;
            }
            var file = root.Deserialize<Dictionary<string, JsonElement[]>>(JsonOptions)
                ?? throw new JsonException();
            return file.Select(entry => new CommandBinding(entry.Key,
                (entry.Value ?? throw new JsonException()).Select(action =>
                {
                    if (action.ValueKind == JsonValueKind.String)
                        return CommandRegistry.ParseActions(entry.Key, [action.GetString()!])[0];
                    return action.Deserialize<CommandAction>(JsonOptions) ?? throw new JsonException();
                }).ToArray())).ToList();
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"Некорректный JSON в файле {FilePath}.", exception);
        }
    }

    private void WriteFile(List<CommandBinding> bindings)
    {
        var tempPath = Path.Combine(_directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(stream, bindings, JsonOptions);

            File.Move(tempPath, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(tempPath);
        }
    }
}
