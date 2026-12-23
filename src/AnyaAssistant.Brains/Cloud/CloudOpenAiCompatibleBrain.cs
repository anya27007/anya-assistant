using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Brains.Shared;

namespace AnyaAssistant.Brains.Cloud;

public sealed class CloudOpenAiCompatibleBrain : IBrain
{
    private readonly HttpClient _httpClient;
    private readonly Uri _chatCompletionsEndpoint;
    private readonly string _model;
    private readonly string _apiKey;
    private readonly IReadOnlyDictionary<string, string>? _headers;

    public CloudOpenAiCompatibleBrain(
        HttpClient httpClient,
        Uri chatCompletionsEndpoint,
        string model,
        string apiKey,
        IReadOnlyDictionary<string, string>? headers = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _chatCompletionsEndpoint = chatCompletionsEndpoint
            ?? throw new ArgumentNullException(nameof(chatCompletionsEndpoint));

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new ArgumentException("Имя модели не может быть пустым.", nameof(model));
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new ArgumentException("API-ключ не может быть пустым.", nameof(apiKey));
        }

        _model = model;
        _apiKey = apiKey;
        _headers = headers == null
            ? null
            : new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<BrainResponse> ProcessAsync(
        BrainRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.Message))
        {
            throw new ArgumentException("Сообщение пользователя не может быть пустым.", nameof(request));
        }

        var functions = request.AvailableTools.Count == 0 ? null : new CloudFunctions(request.AvailableTools);
        object payload = functions?.Payload(_model, request) ?? new
        {
            model = _model,
            messages = BrainProtocol.BuildMessages(request),
            temperature = 0.2
        };

        try
        {
            return await BrainProtocol.SendAsync(_httpClient, _chatCompletionsEndpoint,
                JsonSerializer.Serialize(payload), _apiKey, cancellationToken, _headers,
                functions == null ? null : functions.Parse);
        }
        catch (HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.Unauthorized
            && _chatCompletionsEndpoint.Host.Equals("openrouter.ai", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "OpenRouter отклонил ключ для генерации (HTTP 401). В настройках облака укажите действующий API-ключ из openrouter.ai/settings/keys. Управляющие ключи (Management Keys) для чата не подходят.", e);
        }
    }
}
