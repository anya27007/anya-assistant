// SPDX-License-Identifier: GPL-3.0-or-later
using System.Text.Json;
using System.Text.RegularExpressions;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Brains.Shared;

namespace AnyaAssistant.Brains.Cloud;

internal sealed class CloudFunctions
{
    private readonly Dictionary<string, ToolDefinition> _functions = new(StringComparer.Ordinal);

    public CloudFunctions(IReadOnlyList<ToolDefinition> tools)
    {
        // Имена плагинов могут содержать точки, а API принимает только [a-zA-Z0-9_-].
        foreach (var tool in tools)
        {
            var name = Regex.Replace(tool.Name, "[^a-zA-Z0-9_-]", "_");
            if (name.Length > 64) name = name[..64];
            var alias = name;
            for (var n = 1; !_functions.TryAdd(alias, tool); n++)
            {
                var suffix = $"_{n}";
                alias = name[..Math.Min(name.Length, 64 - suffix.Length)] + suffix;
            }
        }
    }

    public object Payload(string model, BrainRequest request)
    {
        var messages = BrainProtocol.BuildMessages(request, nativeTools: true).Cast<object>().ToList();
        var remaining = 64_000;
        for (int i = 0; i < request.PreviousToolCalls.Count; i++)
        {
            var call = request.PreviousToolCalls[i];
            var id = call.CallId ?? $"call_{i}";
            var name = _functions.First(pair => pair.Value.Name == call.ToolName).Key;
            var function = new { name, arguments = call.Arguments };
            messages.Add(new { role = "assistant", tool_calls = new[] { new { id, type = "function", function } } });
            var result = BrainProtocol.TruncateResult(request.ToolResults[i]);
            var content = $"{result.Status}: {result.Content}";
            if (content.Length > remaining) content = $"{result.Status}: [результат обрезан]";
            remaining -= content.Length;
            messages.Add(new { role = "tool", tool_call_id = id, content });
        }

        if (request.FinalAnswerOnly) return new { model, messages, temperature = 0.2 };

        var tools = _functions.Select(pair => new
        {
            type = "function",
            function = new
            {
                name = pair.Key,
                description = pair.Value.Description,
                parameters = JsonSerializer.Deserialize<JsonElement>(pair.Value.ParametersJsonSchema == "{}"
                    ? """{"type":"object","properties":{}}""" : pair.Value.ParametersJsonSchema)
            }
        });
        return new { model, messages, tools, tool_choice = "auto", parallel_tool_calls = false, temperature = 0.2 };
    }

    public BrainResponse Parse(JsonElement message)
    {
        var calls = new List<ToolCallRequest>();
        if (message.TryGetProperty("tool_calls", out var items) && items.ValueKind != JsonValueKind.Null)
        {
            if (items.ValueKind != JsonValueKind.Array) throw new JsonException();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || StringField(item, "type") != "function"
                    || !item.TryGetProperty("function", out var function) || function.ValueKind != JsonValueKind.Object
                    || !_functions.TryGetValue(StringField(function, "name"), out var tool))
                    throw new JsonException();
                var id = StringField(item, "id");
                var arguments = StringField(function, "arguments");
                using var args = JsonDocument.Parse(arguments);
                if (args.RootElement.ValueKind != JsonValueKind.Object || calls.Any(c => c.CallId == id))
                    throw new JsonException();
                calls.Add(new ToolCallRequest { CallId = id, ToolName = tool.Name, Arguments = arguments });
            }
        }
        var text = message.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String
            ? content.GetString() ?? "" : "";
        if (calls.Count == 0 && string.IsNullOrWhiteSpace(text)) throw new JsonException();
        return new BrainResponse { Text = text, ToolCalls = calls };
    }

    private static string StringField(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString()! : throw new JsonException();
}
