// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.UiBridge.Messages;

internal abstract record BridgeMessage(int Id);

internal sealed record ReadyMessage(int Id) : BridgeMessage(Id);

internal sealed record StateMessage(int Id) : BridgeMessage(Id);

internal sealed record AskMessage(int Id, string Text, bool AutoOpen) : BridgeMessage(Id);

internal sealed record VoiceMessage(int Id) : BridgeMessage(Id);

internal sealed record StopMessage(int Id) : BridgeMessage(Id);

internal sealed record CancelMessage(int Id) : BridgeMessage(Id);

internal sealed record DecisionMessage(int Id, Guid Key, bool Allow) : BridgeMessage(Id);

internal sealed record SelectVoiceMessage(int Id, string Speaker) : BridgeMessage(Id);

internal sealed record SpeakMessage(int Id, string Text) : BridgeMessage(Id);

internal sealed record CloudMessage(int Id, string Provider, string Endpoint, string Model, string Key) : BridgeMessage(Id);

internal sealed record SearchMessage(int Id, string Provider, string Endpoint) : BridgeMessage(Id);

internal sealed record ModeMessage(int Id, string Mode) : BridgeMessage(Id);
internal sealed record CommandListMessage(int Id) : BridgeMessage(Id);
internal sealed record CommandAddMessage(int Id, string Phrase, string[] Actions) : BridgeMessage(Id);
internal sealed record CommandSaveMessage(int Id, string? OriginalPhrase, string Phrase, CommandAction[] Actions, string[]? Aliases) : BridgeMessage(Id);
internal sealed record CommandRemoveMessage(int Id, string Phrase) : BridgeMessage(Id);
