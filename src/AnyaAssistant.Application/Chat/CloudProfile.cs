// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Chat;

/// <summary>Несекретные и производные настройки OpenAI-совместимого облачного профиля.</summary>
public sealed record CloudSettings(string Provider, string Endpoint, string Model, bool HasKey);

/// <summary>Пресеты облачных OpenAI-совместимых API и проверка адреса.</summary>
public static class CloudProfiles
{
    public const string OpenAi = "openai";
    public const string OpenRouter = "openrouter";
    public const string Custom = "custom";

    public const string OpenAiEndpoint = "https://api.openai.com/v1/chat/completions";
    public const string OpenRouterEndpoint = "https://openrouter.ai/api/v1/chat/completions";

    public static string NormalizeModel(string? model)
    {
        string value = model?.Trim() ?? string.Empty;
        if (value.Length is 0 or > 200 || value.Any(char.IsControl))
            throw new InvalidOperationException("Не задана или некорректна модель облака.");
        return value;
    }

    public static string NormalizeProvider(string? provider, string? endpoint = null)
    {
        string value = provider?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length == 0)
        {
            return !string.IsNullOrWhiteSpace(endpoint)
                && endpoint.Contains("openrouter.ai", StringComparison.OrdinalIgnoreCase)
                ? OpenRouter
                : OpenAi;
        }

        return value switch
        {
            OpenAi or OpenRouter or Custom => value,
            _ => throw new InvalidOperationException(
                $"Неизвестный облачный провайдер: {provider}. Допустимо: openai, openrouter, custom.")
        };
    }

    public static string DefaultEndpoint(string provider) => provider switch
    {
        OpenAi => OpenAiEndpoint,
        OpenRouter => OpenRouterEndpoint,
        _ => string.Empty
    };

    public static Uri ResolveEndpoint(string provider, string? configured)
    {
        string raw = !string.IsNullOrWhiteSpace(configured)
            ? configured.Trim()
            : DefaultEndpoint(provider);
        if (raw.Length == 0)
            throw new InvalidOperationException("Для провайдера custom укажите Brain:Cloud:Endpoint.");

        if (!Uri.TryCreate(raw, UriKind.Absolute, out Uri? endpoint))
            throw new InvalidOperationException($"Brain:Cloud:Endpoint должен быть абсолютным URI: {raw}");

        if (endpoint.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(endpoint.UserInfo))
            throw new InvalidOperationException("Для облачной модели нужен HTTPS-адрес без логина и пароля.");

        string path = endpoint.AbsolutePath.TrimEnd('/');
        if (path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new UriBuilder(endpoint)
            {
                Path = path + "/chat/completions"
            };
            return builder.Uri;
        }

        return endpoint;
    }

    /// <summary>Цель в хранилище секретов Windows для эндпоинта.</summary>
    public static string SecretTarget(Uri endpoint) => "AnyaAssistant/" + endpoint.Authority;
}

/// <summary>
/// Порт облачной конфигурации для ChatSession: хранение настроек и секрета,
/// создание облачного мозга без прямой зависимости Application от Brains.
/// </summary>
public interface ICloudRuntime
{
    CloudSettings Load();

    CloudSettings Save(string provider, string? endpoint, string model);

    void SaveKey(string provider, string? endpoint, string apiKey);

    void ClearKey(string provider, string? endpoint);

    IBrain CreateBrain();
}
