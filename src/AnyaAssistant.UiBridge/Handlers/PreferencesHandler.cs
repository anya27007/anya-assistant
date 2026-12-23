// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class PreferencesHandler : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is PreferencesMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        var session = context.Session;
        switch (message)
        {
            case PreferencesMessage.Profile profile:
                session.SaveProfile(profile.Name, profile.Preferences);
                break;
            case PreferencesMessage.Models models:
                session.SaveModels(models.Mode, models.Options);
                break;
            case PreferencesMessage.Storage storage:
                if (!await context.ConfirmAsync(
                    "После перезапуска инструменты получат доступ к папке «" + storage.Options.Workspace +
                    "». Плагины выполняются с правами вашего пользователя. Сохраняйте только проверенные источники и идентификаторы."))
                    throw new InvalidOperationException("Изменения отменены.");
                session.SaveStorage(storage.Options);
                break;
            case PreferencesMessage.Behavior behavior:
                session.SaveBehavior(behavior.Options);
                break;
            case PreferencesMessage.ClearKey:
                if (!await context.ConfirmAsync("Удалить сохранённый ключ для " + session.CloudInfo?.Endpoint + "?"))
                    throw new InvalidOperationException("Удаление отменено.");
                return new { text = session.ClearCloudKey() };
        }
        return new { text = "Настройки сохранены." };
    }
}
