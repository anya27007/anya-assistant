using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Cli.Hosting;

namespace AnyaAssistant.Cli.Commands;

internal sealed class CommandsCommand(ICommandSettings commands) : ICliCommand, ICliCommandJsonResult
{
    private const string Usage = "commands [list|tools|alias <фраза> <новая фраза>|add <фраза> <действие> ...|add-plugin <фраза> <инструмент> <JSON> ...]";

    public string Name => "commands";
    public string Description => "команды без ИИ: " + Usage;
    public object? JsonResult { get; private set; }

    public ValueTask<int> ExecuteAsync(CliCommandContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        JsonResult = null;
        var args = context.Arguments;
        try
        {
            if (args.Count == 0 || (args.Count == 1 && args[0].Equals("list", StringComparison.OrdinalIgnoreCase)))
            {
                var bindings = commands.List();
                JsonResult = bindings.Select(binding => new
                {
                    phrase = binding.Phrase,
                    aliases = binding.Aliases,
                    actions = binding.Actions.Select(action => new
                    {
                        toolName = action.ToolName,
                        arguments = action.Arguments,
                        openFoundSite = action.OpenFoundSite
                    }).ToArray()
                }).ToArray();
                if (bindings.Count == 0)
                    context.Out.WriteLine("Команд пока нет.");
                foreach (var binding in bindings)
                    context.Out.WriteLine(TerminalText.Sanitize(binding.Describe()));
                return ValueTask.FromResult(0);
            }

            if (args.Count == 1 && args[0].Equals("tools", StringComparison.OrdinalIgnoreCase))
            {
                var tools = commands.GetTools();
                JsonResult = tools.Select(tool => new { name = tool.Name, description = tool.Description, parametersJsonSchema = tool.ParametersJsonSchema }).ToArray();
                foreach (var tool in tools)
                    context.Out.WriteLine(TerminalText.Sanitize($"{tool.Name} — {tool.Description}\n  {tool.ParametersJsonSchema}"));
                return ValueTask.FromResult(0);
            }

            if (args.Count == 3 && args[0].Equals("alias", StringComparison.OrdinalIgnoreCase))
            {
                commands.AddAlias(args[1], args[2]);
                context.Out.WriteLine("Фраза добавлена.");
                return ValueTask.FromResult(0);
            }

            if (args.Count >= 3 && args[0].Equals("add", StringComparison.OrdinalIgnoreCase))
            {
                commands.Add(args[1], args.Skip(2).ToArray());
                context.Out.WriteLine("Команда добавлена.");
                return ValueTask.FromResult(0);
            }

            if (args.Count is >= 4 and <= 10 && args.Count % 2 == 0 &&
                args[0].Equals("add-plugin", StringComparison.OrdinalIgnoreCase))
            {
                var actions = new List<CommandAction>();
                for (var index = 2; index < args.Count; index += 2)
                {
                    using var document = JsonDocument.Parse(args[index + 1], new JsonDocumentOptions { AllowDuplicateProperties = false });
                    actions.Add(new CommandAction(args[index], document.RootElement.Clone()));
                }

                commands.Save(null, args[1], actions.ToArray());
                context.Out.WriteLine("Команда добавлена.");
                return ValueTask.FromResult(0);
            }

            context.Error.WriteLine($"Использование: anya-assistant {Usage}");
            return ValueTask.FromResult(2);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException or JsonException)
        {
            context.Error.WriteLine(TerminalText.Sanitize(exception.Message));
            return ValueTask.FromResult(1);
        }
    }
}
