// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Agent;
using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Tools;
using Microsoft.Extensions.DependencyInjection;

namespace AnyaAssistant.Runtime;

public sealed partial class StudioSession
{
    public ToolSettings ToolSettings => _services.GetRequiredService<ToolSettingsStore>().Get();

    public void SetEnabled(string target, string name, bool enabled) =>
        _services.GetRequiredService<ToolSettingsStore>().SetEnabled(
            _services.GetRequiredService<ToolRegistry>(), Mode, target, name, enabled);

    public async Task<ChatToolResult> RunToolAsync(string name, string arguments,
        Func<string, Task<bool>> confirm, CancellationToken token)
    {
        // Ручные вызовы используют тот же AgentService, что и команда CLI tool. Автооткрытие здесь не действует.
        var agent = _services.GetRequiredService<AgentService>();
        bool explicitRequired = false;
        var result = await agent.ExecuteToolAsync(name, arguments, async (pending, ct) =>
        {
            explicitRequired = pending.RequiresExplicitConfirmation;
            return new AgentConfirmation(!explicitRequired && await confirm(pending.ConfirmationPrompt).WaitAsync(ct));
        }, token);
        string status = result.Status.ToString();
        _services.GetRequiredService<FileChatSessionStorage>().GetStore(User.Chat, true).Audit(name, status);
        string detail = explicitRequired ? "Для критического действия требуется отдельное подтверждение в CLI."
            : result.Status == ToolCallStatus.Executed ? result.Result : result.Reason;
        return new ChatToolResult(name, status, detail);
    }
}
