
using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Tools;

public class ToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.Ordinal);

    public void Register(ITool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);

        if (string.IsNullOrWhiteSpace(tool.Name))
        {
            throw new ArgumentException(
                "Имя инструмента не может быть пустым.",
                nameof(tool));
        }

        _tools[tool.Name] = tool;
    }

    public ITool? Get(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        _tools.TryGetValue(name, out ITool? tool);
        return tool;
    }

    public IReadOnlyCollection<ITool> GetAll()
    {
        return _tools.Values;
    }
}
