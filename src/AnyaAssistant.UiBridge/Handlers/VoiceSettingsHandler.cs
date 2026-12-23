// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class VoiceSettingsHandler : IBridgeHandler
{
    private readonly Voice _voice;
    private readonly Speaker _speaker;
    private readonly string _path;
    private readonly string _models;
    private string? _warning;

    public VoiceSettingsHandler(Voice voice, Speaker speaker, string dataDirectory)
    {
        _voice = voice;
        _speaker = speaker;
        _path = Path.Combine(dataDirectory, "voice.json");
        _models = Path.Combine(dataDirectory, "models");
        var saved = new VoiceSettings();
        if (File.Exists(_path))
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(_path), new JsonDocumentOptions { AllowDuplicateProperties = false });
                saved = VoiceSettings.Parse(json.RootElement) ?? throw new JsonException();
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                _warning = "Не удалось прочитать voice.json. Применены настройки по умолчанию.";
            }
        }
        Apply(new VoiceCatalog(_models), saved);
    }

    public bool IsExclusive => true;
    public bool CanHandle(BridgeMessage message) => message is VoiceSettingsMessage;

    public Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context) =>
        Task.FromResult(Execute((VoiceSettingsMessage)message, context.CancellationToken));

    private object Execute(VoiceSettingsMessage message, CancellationToken token)
    {
        var catalog = new VoiceCatalog(_models);
        var microphones = Microphone.List();
        token.ThrowIfCancellationRequested();
        if (message.Settings is { } settings)
        {
            var selected = catalog.SpeakerModel(settings.Speaker);
            if (selected == null && settings.Speaker.Length > 0)
                throw new InvalidOperationException("Выбранный голос недоступен. Обновите список голосов.");
            if (message.Preview)
            {
                var (audio, rate) = _speaker.Generate(null, token, selected, settings);
                return new { audio, rate };
            }
            if (settings.Recognizer.Length > 0 && catalog.Recognizer(settings.Recognizer) == null)
                throw new InvalidOperationException("Модель распознавания не найдена. Обновите список.");
            if (settings.Microphone.Length > 0 && !microphones.ContainsKey(settings.Microphone))
                throw new InvalidOperationException("Выбранный микрофон недоступен. Обновите список.");
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(settings, JsonSerializerOptions.Web));
            File.Move(_path + ".tmp", _path, true);
            Apply(catalog, settings);
            _warning = null;
        }
        return new
        {
            _voice.Settings,
            defaults = new VoiceSettings(),
            microphones = microphones.Keys,
            catalog.Recognizers,
            catalog.Speakers,
            modelsDirectory = _models,
            warning = _warning
        };
    }

    private void Apply(VoiceCatalog catalog, VoiceSettings settings)
    {
        _voice.Configure(catalog.Recognizer(settings.Recognizer)?.Directory, settings);
        _speaker.Configure(catalog.SpeakerModel(settings.Speaker), settings);
    }
}
