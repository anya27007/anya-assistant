using System.Net.Http.Headers;
using System.Text;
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

    public CloudOpenAiCompatibleBrain(
        HttpClient httpClient,
        Uri chatCompletionsEndpoint,
        string model,
        string apiKey)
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

        var payload = new
        {
            model = _model,
            messages = new[]
            {
                new
                {
                    role = "system",
                    content = BrainProtocol.BuildSystemPrompt(request.AvailableTools)
                },
                new
                {
                    role = "user",
                    content = request.Message
                }
            },
            temperature = 0.2
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, _chatCompletionsEndpoint);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        message.Content = new StringContent(
            JsonSerializer.Serialize(payload),
            Encoding.UTF8,
            "application/json");

        using var response = await _httpClient.SendAsync(message, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(
            responseStream,
            cancellationToken: cancellationToken);

        var modelContent = document.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        return BrainProtocol.ParseResponse(modelContent);
    }
}
