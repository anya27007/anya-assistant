// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Cli.Commands;

namespace AnyaAssistant.Cli.Tests.Commands;

public sealed class CliCommandRouterTests
{
    private static CliCommandContext CreateContext (out StringWriter output, out StringWriter error)
    {
        output = new StringWriter ();
        error = new StringWriter ();
        return new CliCommandContext (output, error, Substitute.For<IServiceProvider> (), []);
    }

    [Fact]
    public void Commands_ExposesRegisteredCommandsInOrder ()
    {
        FakeCliCommand first = new ("first", 0);
        FakeCliCommand second = new ("second", 0);
        CliCommandRouter router = new ([first, second]);

        Assert.Equal (new ICliCommand[] { first, second }, router.Commands);
    }

    [Theory]
    [InlineData ("run")]
    [InlineData ("RUN")]
    [InlineData ("Run")]
    public void Find_IsCaseInsensitive (string name)
    {
        FakeCliCommand command = new ("run", 0);
        CliCommandRouter router = new ([command]);

        ICliCommand? found = router.Find (name);

        Assert.Same (command, found);
    }

    [Fact]
    public void Find_UnknownCommand_ReturnsNull ()
    {
        CliCommandRouter router = new ([new FakeCliCommand ("run", 0)]);

        Assert.Null (router.Find ("missing"));
    }

    [Fact]
    public async Task RunAsync_UnknownCommand_ReturnsExitCodeTwoAndWritesError ()
    {
        FakeCliCommand command = new ("run", 0);
        CliCommandRouter router = new ([command]);
        CliCommandContext context = CreateContext (out _, out StringWriter error);

        int exitCode = await router.RunAsync ("missing", [], context, CancellationToken.None);

        Assert.Equal (2, exitCode);
        Assert.Contains ("missing", error.ToString ());
        Assert.Equal (0, command.ExecutionCount);
    }

    [Fact]
    public async Task RunAsync_KnownCommand_PassesArgumentsAndTokenAndReturnsExitCode ()
    {
        FakeCliCommand command = new ("run", 42);
        CliCommandRouter router = new ([command]);
        CliCommandContext context = CreateContext (out _, out _);
        using CancellationTokenSource cancellation = new ();
        string[] arguments = ["a", "b"];

        int exitCode = await router.RunAsync ("RUN", arguments, context, cancellation.Token);

        Assert.Equal (42, exitCode);
        Assert.Equal (1, command.ExecutionCount);
        Assert.NotNull (command.LastContext);
        Assert.Equal (arguments, command.LastContext.Arguments);
        Assert.Equal (cancellation.Token, command.LastCancellationToken);
    }

    private sealed class FakeCliCommand : ICliCommand
    {
        private readonly int _exitCode;

        public FakeCliCommand (string name, int exitCode)
        {
            Name = name;
            _exitCode = exitCode;
        }

        public string Name { get; }

        public string Description => "fake command";

        public int ExecutionCount { get; private set; }

        public CliCommandContext? LastContext { get; private set; }

        public CancellationToken LastCancellationToken { get; private set; }

        public ValueTask<int> ExecuteAsync (CliCommandContext context, CancellationToken cancellationToken)
        {
            ExecutionCount++;
            LastContext = context;
            LastCancellationToken = cancellationToken;
            return ValueTask.FromResult (_exitCode);
        }
    }
}
