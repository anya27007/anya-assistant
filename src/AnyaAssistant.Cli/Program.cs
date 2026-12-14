// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;
using AnyaAssistant.Cli.Input;

using Microsoft.Extensions.DependencyInjection;

if (args is ["--studio"])
{
    await StudioConsole.Run();
    return 0;
}

CliParseResult parseResult = new CliArgumentParser ().Parse (args);

if (parseResult.Invocation is null)
{
    CliOutput.WriteUsageError (
        parseResult.Error ?? "Некорректные аргументы.",
        ServiceRegistration.ShouldUseJson (parseResult.Options));
    return 2;
}

CliInvocation invocation = parseResult.Invocation;

try
{
    await using ServiceProvider provider = ServiceRegistration.Build (
        invocation.Options,
        warnOnDefaultWorkspace: invocation.Action is not (CliAction.Help or CliAction.Version));

    return await provider
        .GetRequiredService<CliApplication> ()
        .RunAsync (invocation, CancellationToken.None);
}
catch (OperationCanceledException)
{
    return 130;
}
catch (Exception exception)
{
    CliOutput.WriteExecutionError ($"Ошибка: {exception.Message}", invocation.Options);
    return 1;
}
