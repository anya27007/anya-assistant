using System.Text.Json;

namespace AnyaAssistant.Abstractions.Models;

public sealed record CommandAction(string ToolName, JsonElement Arguments, bool OpenFoundSite = false);
