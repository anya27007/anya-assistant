using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class CommandSettingsHandler : IBridgeHandler
{
    public bool IsExclusive => true;
    public bool CanHandle(BridgeMessage message) =>
        message is CommandListMessage or CommandAddMessage or CommandSaveMessage or CommandRemoveMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var commands = context.Session.Commands;
        switch (message)
        {
            case CommandAddMessage add:
                commands.Add(add.Phrase, add.Actions);
                return Task.FromResult<object>(new { text = "Команда добавлена." });
            case CommandSaveMessage save:
                commands.Save(save.OriginalPhrase, save.Phrase, save.Actions, save.Aliases);
                return Task.FromResult<object>(new { text = "Команда сохранена." });
            case CommandRemoveMessage remove:
                commands.Remove(remove.Phrase);
                return Task.FromResult<object>(new { text = "Команда удалена." });
            default:
                return Task.FromResult<object>(new
                {
                    commands = commands.List().Select(binding => new
                    {
                        binding.Phrase,
                        binding.Aliases,
                        Actions = binding.Actions.Select(action => new
                        {
                            action.ToolName,
                            Arguments = action.Arguments.GetRawText(),
                            action.OpenFoundSite
                        }).ToArray()
                    }).ToArray(),
                    tools = commands.GetTools()
                });
        }
    }
}
