// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Workspaces;
using AnyaAssistant.Cli.Hosting;

using Microsoft.Extensions.Configuration;

namespace AnyaAssistant.Cli.Tests.Hosting;
public sealed class WorkspaceResolverTests
{
    [Fact]
    public void Resolve_ImplicitWorkspace_PrintsWarningOnceWithPathAndHint ()
    {
        IConfiguration configuration = new ConfigurationBuilder ().Build ();
        using StringWriter warning = new ();

        string first = WorkspaceResolver.Resolve (
            configuration,
            new WorkspaceManager (),
            warnOnDefault: true,
            warning);
        string second = WorkspaceResolver.Resolve (
            configuration,
            new WorkspaceManager (),
            warnOnDefault: true,
            warning);

        Assert.Equal (first, second);
        Assert.Equal (Path.GetFullPath (Environment.CurrentDirectory), first);
        string text = warning.ToString ();
        Assert.Contains (first, text);
        Assert.Contains ("Workspace:Root", text);
        Assert.Equal (1, text.Split (Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Fact]
    public void Resolve_ExplicitWorkspace_IsSilent ()
    {
        DirectoryInfo temp = Directory.CreateTempSubdirectory ();

        try
        {
            IConfiguration configuration = new ConfigurationBuilder ()
                .AddInMemoryCollection (new Dictionary<string, string?>
                {
                    ["Workspace:Root"] = temp.FullName
                })
                .Build ();
            using StringWriter warning = new ();

            string root = WorkspaceResolver.Resolve (
                configuration,
                new WorkspaceManager (),
                warnOnDefault: true,
                warning);

            Assert.Equal (Path.GetFullPath (temp.FullName), root);
            Assert.Equal (string.Empty, warning.ToString ());
        }
        finally
        {
            temp.Delete (recursive: true);
        }
    }
}
