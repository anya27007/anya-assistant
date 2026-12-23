using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Application.Tools;

public sealed class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.Ordinal);
    private readonly object _syncRoot = new();
    private HashSet<string> _disabled = new(StringComparer.Ordinal);

    public void Register(ITool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        var toolName = tool.Name;

        if (string.IsNullOrWhiteSpace(toolName))
        {
            throw new ArgumentException(
                "Имя инструмента не может быть пустым.",
                nameof(tool));
        }

        lock (_syncRoot)
        {
            if (!_tools.TryAdd(toolName, tool))
            {
                throw new InvalidOperationException(
                    $"Инструмент с именем '{toolName}' уже зарегистрирован.");
            }
        }
    }

    public ITool? Get(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        lock (_syncRoot)
        {
            if (_disabled.Contains(name)) return null;
            _tools.TryGetValue(name, out ITool? tool);
            return tool;
        }
    }

    // Отключённые имена остаются занятыми и не могут быть подменены другим плагином.
    internal bool IsRegistered(string name)
    {
        lock (_syncRoot) return _tools.ContainsKey(name);
    }

    public void SetDisabled(IEnumerable<string> names)
    {
        var disabled = names.ToHashSet(StringComparer.Ordinal);
        lock (_syncRoot) _disabled = disabled;
    }

    public IReadOnlyCollection<ITool> GetAll()
    {
        lock (_syncRoot)
        {
            return _tools.Where(pair => !_disabled.Contains(pair.Key)).Select(pair => pair.Value).ToArray();
        }
    }

    public ToolDefinition[] GetDefinitions() => GetAll().Select(tool => new ToolDefinition
    {
        Name = tool.Name,
        Description = tool.Description,
        ParametersJsonSchema = tool.ParametersJsonSchema
    }).ToArray();
}
