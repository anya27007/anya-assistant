// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Text.Json;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Validation;

internal static class MessageValidator
{
    private const int MaxMessageBytes = 16384;
    private const int MaxJsonDepth = 3;

    public static bool TryParse(string json, string channel, out BridgeMessage? message)
    {
        message = null;
        JsonElement root;
        try
        {
            if (json.Length > MaxMessageBytes || Encoding.UTF8.GetByteCount(json) > MaxMessageBytes) return false;
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = MaxJsonDepth,
                AllowDuplicateProperties = false
            });
            if (!ValidEnvelope(doc.RootElement, channel)) return false;
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return false;
        }

        int id = root.GetProperty("id").GetInt32();
        string type = root.GetProperty("type").GetString()!;
        var count = root.EnumerateObject().Count();
        switch (type)
        {
            case "ready":
                message = new ReadyMessage(id);
                return true;
            case "state":
                message = new StateMessage(id);
                return true;
            case "voice":
                message = new VoiceMessage(id);
                return true;
            case "stop":
                message = new StopMessage(id);
                return true;
            case "cancel":
                message = new CancelMessage(id);
                return true;
            case "decision" when count == 5 &&
                root.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String &&
                key.TryGetGuid(out var decisionKey) &&
                root.TryGetProperty("allow", out var allow) &&
                allow.ValueKind is JsonValueKind.True or JsonValueKind.False:
                message = new DecisionMessage(id, decisionKey, allow.GetBoolean());
                return true;
            case "ask" when HasText(root, out var askText, 4096):
                bool autoOpen = false;
                if (count == 5)
                {
                    if (!root.TryGetProperty("autoOpen", out var flag) || flag.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        return false;
                    autoOpen = flag.GetBoolean();
                }
                message = new AskMessage(id, askText!, autoOpen);
                return true;
            case "selectVoice" when count == 4 && TryString(root, "speaker", out var speaker)
                && NeuralSpeech.IsSupported(speaker):
                message = new SelectVoiceMessage(id, speaker!);
                return true;
            case "speak" when count == 4 && HasText(root, out var speakText, 600):
                message = new SpeakMessage(id, speakText!);
                return true;
            case "cloud" when count == 7 &&
                HasCloudField(root, "provider", 1, 32, out var provider) &&
                HasCloudField(root, "endpoint", 0, 500, out var endpoint) &&
                HasCloudField(root, "model", 0, 200, out var model) &&
                HasCloudField(root, "key", 0, 512, out var cloudKey):
                message = new CloudMessage(id, provider!, endpoint!, model!, cloudKey!);
                return true;
            case "search" when count == 5 &&
                HasCloudField(root, "provider", 1, 256, out var searchProvider) &&
                HasCloudField(root, "endpoint", 0, 500, out var searchEndpoint):
                message = new SearchMessage(id, searchProvider!, searchEndpoint!);
                return true;
            case "mode" when count == 4 &&
                HasCloudField(root, "mode", 1, 32, out var mode):
                message = new ModeMessage(id, mode!);
                return true;
            case "commandList":
                message = new CommandListMessage(id);
                return true;
            case "commandAdd" when TryString(root, "phrase", out var phrase) &&
                phrase is { Length: > 0 and <= 512 } && TryActions(root, out var actions):
                message = new CommandAddMessage(id, phrase, actions);
                return true;
            case "commandSave" when TryString(root, "phrase", out var savePhrase) &&
                savePhrase is { Length: > 0 and <= 512 } &&
                TryString(root, "originalPhrase", out var originalPhrase) && originalPhrase is { Length: <= 512 } &&
                TryPluginActions(root, out var pluginActions):
                string[]? aliases = null;
                if (count == 7)
                {
                    if (!root.TryGetProperty("aliases", out var names) || names.ValueKind != JsonValueKind.Array ||
                        names.EnumerateArray().Any(name => name.ValueKind != JsonValueKind.String ||
                            name.GetString() is not { Length: > 0 and <= 512 }))
                        return false;
                    aliases = names.EnumerateArray().Select(name => name.GetString()!).ToArray();
                }
                message = new CommandSaveMessage(id, originalPhrase.Length == 0 ? null : originalPhrase, savePhrase, pluginActions, aliases);
                return true;
            case "commandRemove" when TryString(root, "phrase", out var removePhrase) &&
                removePhrase is { Length: > 0 and <= 512 }:
                message = new CommandRemoveMessage(id, removePhrase);
                return true;
            default:
                return false;
        }
    }

    private static bool ValidEnvelope(JsonElement root, string channel)
    {
        if (root.ValueKind != JsonValueKind.Object) return false;
        if (!root.TryGetProperty("channel", out var key) ||
            key.ValueKind != JsonValueKind.String || !key.ValueEquals(channel)) return false;
        if (!root.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var number) || number <= 0) return false;
        if (!root.TryGetProperty("type", out var type) ||
            type.ValueKind != JsonValueKind.String) return false;

        return type.GetString() switch
        {
            "ready" or "state" or "voice" or "stop" or "cancel" or "commandList" => root.EnumerateObject().Count() == 3,
            "ask" => root.EnumerateObject().Count() is 4 or 5,
            "speak" or "selectVoice" or "mode" or "commandRemove" => root.EnumerateObject().Count() == 4,
            "decision" or "search" or "commandAdd" => root.EnumerateObject().Count() == 5,
            "commandSave" => root.EnumerateObject().Count() is 6 or 7,
            "cloud" => root.EnumerateObject().Count() == 7,
            _ => false
        };
    }

    private static bool TryPluginActions(JsonElement root, out CommandAction[] actions)
    {
        actions = [];
        if (!root.TryGetProperty("actions", out var value) || value.ValueKind != JsonValueKind.Array
            || value.GetArrayLength() is 0 or > 4)
            return false;

        var parsed = new List<CommandAction>(value.GetArrayLength());
        foreach (var action in value.EnumerateArray())
        {
            if (action.ValueKind != JsonValueKind.Object || action.EnumerateObject().Count() != 3 ||
                !TryString(action, "toolName", out var name) || string.IsNullOrWhiteSpace(name) ||
                !TryString(action, "arguments", out var arguments) ||
                !action.TryGetProperty("openFoundSite", out var open) ||
                open.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return false;

            try
            {
                using var document = JsonDocument.Parse(arguments!, new JsonDocumentOptions
                {
                    MaxDepth = 16,
                    AllowDuplicateProperties = false
                });
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return false;
                parsed.Add(new CommandAction(name, document.RootElement.Clone(), open.GetBoolean()));
            }
            catch (JsonException)
            {
                return false;
            }
        }

        actions = parsed.ToArray();
        return true;
    }

    private static bool TryActions(JsonElement root, out string[] actions)
    {
        actions = [];
        if (!root.TryGetProperty("actions", out var value) || value.ValueKind != JsonValueKind.Array
            || value.GetArrayLength() is 0 or > 4)
            return false;

        var parsed = new List<string>(value.GetArrayLength());
        foreach (var action in value.EnumerateArray())
        {
            if (action.ValueKind != JsonValueKind.String || action.GetString() is not { Length: > 0 and <= 512 } text)
                return false;
            parsed.Add(text);
        }

        actions = parsed.ToArray();
        return true;
    }

    private static bool HasText(JsonElement root, out string? text, int maxLength)
    {
        if (!TryString(root, "text", out text) || text is null) return false;
        return !string.IsNullOrWhiteSpace(text) && text.Length <= maxLength;
    }

    private static bool HasCloudField(JsonElement root, string name, int minLength, int maxLength, out string? text)
    {
        if (!TryString(root, name, out text) || text is null) return false;
        return text.Length >= minLength && text.Length <= maxLength;
    }

    private static bool TryString(JsonElement root, string name, out string? text)
    {
        text = null;
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return false;
        text = value.GetString();
        return text != null;
    }
}
