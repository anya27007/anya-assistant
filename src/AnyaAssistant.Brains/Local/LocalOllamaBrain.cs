using System.Net.Http;
using System.Text.Json;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using AnyaAssistant.Brains.Shared;

namespace AnyaAssistant.Brains.Local;

public sealed class LocalOllamaBrain : IBrain
{
    private readonly HttpClient _httpClient;
    private readonly string _model;
    private readonly Uri _endpoint;

    public LocalOllamaBrain(
        HttpClient httpClient,
        string model,
        Uri? endpoint = null)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new ArgumentException("Имя модели не может быть пустым.", nameof(model));
        }

        _model = model;
        _endpoint = endpoint ?? new Uri("http://localhost:11434/");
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
            stream = false,
            think = _model.StartsWith("gpt-oss", StringComparison.OrdinalIgnoreCase) ? (object)"low" : null,
            keep_alive = "45m",
            format = "json",
            messages = BrainProtocol.BuildMessages(request)
        };

        return await BrainProtocol.SendAsync(_httpClient, new Uri(_endpoint, "api/chat"),
            JsonSerializer.Serialize(payload), null, cancellationToken);
    }
}
