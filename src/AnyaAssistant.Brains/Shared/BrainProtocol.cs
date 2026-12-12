using System.Text.Json;
using AnyaAssistant.Abstractions.Models;

namespace AnyaAssistant.Brains.Shared;

internal static class BrainProtocol
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string BuildSystemPrompt(IReadOnlyList<ToolDefinition> tools)
    {
        var toolsJson = JsonSerializer.Serialize(tools);

        return """
            You are the reasoning engine for the Anya desktop assistant.
            Return exactly one JSON object and no Markdown fences.
            The JSON object must have this shape:
            {
              "text": "A concise user-facing response",
              "toolCalls": [
                {
                  "toolName": "Exact tool name from the available tools",
                  "arguments": "{\"example\":\"value\"}"
                }
              ]
            }
            If no tool is needed, return an empty toolCalls array.
            Never invent tool names. Use only tools listed below.
            Never claim that an action has been executed. You only propose tool calls.
            Tool calls must contain JSON arguments matching the tool schema.
            Available tools:
            """ + Environment.NewLine + toolsJson;
    }

    public static BrainResponse ParseResponse(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return new BrainResponse
            {
                Text = "Модель вернула пустой ответ."
            };
        }

        try
        {
            var response = JsonSerializer.Deserialize<BrainResponse>(content, JsonOptions);
            return response ?? new BrainResponse { Text = content };
        }
        catch (JsonException)
        {
            return new BrainResponse { Text = content };
        }
    }
}
