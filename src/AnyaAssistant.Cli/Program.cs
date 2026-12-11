// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.DependencyInjection;

using CancellationTokenSource cts = new ();

Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    cts.Cancel ();
};

await using ServiceProvider provider = ServiceRegistration.Build (args);
return await provider.GetRequiredService<CliApplication> ().RunAsync (args, cts.Token);
