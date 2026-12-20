// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Plugins.Web.Tools;

namespace AnyaAssistant.Abstractions.Interfaces;

public interface IBrainPlugin : IAnyaPlugin
{
    string Model { get; }
    IBrain CreateBrain();
}

public interface ISearchPlugin : IAnyaPlugin, IWebSearchProvider, ISearchRequestDescriber
{
}
