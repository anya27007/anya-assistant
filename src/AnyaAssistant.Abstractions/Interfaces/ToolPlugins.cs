// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Abstractions.Interfaces;

public sealed record PluginContext(
    string WorkspaceRoot,
    IApplicationCatalog Applications,
    IProcessRunner Processes,
    ITerminalService Terminal,
    IFileSystemService Files,
    IWebSearchProvider Search,
    Func<string> SearchName);

public interface ISearchProviderFactory
{
    IWebSearchProvider Create(string provider, HttpClient client, string endpoint, bool allowInsecureHttp);
}

/// <summary>Инструмент записи, который умеет откатывать последнюю правку.</summary>
public interface IUndoableWriter : ITool
{
    string? UndoPath { get; }

    Task UndoAsync(CancellationToken token);
}
