// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class VoiceHandler(Voice voice) : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is VoiceMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        if (!voice.Available) throw new InvalidOperationException("Модель sherpa-onnx не установлена.");
        var microphone = new Microphone(voice.Settings);
        context.SetCapture(microphone);
        try
        {
            var token = context.CancellationToken;
            var frames = microphone.CaptureAsync(level => context.Emit("level", level), token);
            var text = await RecognizeAsync(frames, context.Emit, token);
            return new { text };
        }
        catch (NAudio.MmException error)
        {
            throw new InvalidOperationException("Проверьте микрофон и доступ к нему в Windows.", error);
        }
        finally
        {
            context.SetCapture(null);
        }

    }

    internal async Task<string> RecognizeAsync(IAsyncEnumerable<float[]> frames,
        Action<string, object> emit, CancellationToken token)
    {
        // Запускаем захват до первой загрузки модели, чтобы не потерять начало фразы.
        await using var input = frames.GetAsyncEnumerator(token);
        if (!await input.MoveNextAsync().ConfigureAwait(false)) return "";
        using var stream = voice.OpenStream();
        var previous = "";
        var count = 0;
        do
        {
            token.ThrowIfCancellationRequested();
            var frame = input.Current;
            count += frame.Length;
            var text = voice.Accept(stream, frame);
            if (text != previous)
            {
                previous = text;
                emit("partial", text);
            }
            if (text.Length > 0 && voice.IsEndpoint(stream)) break;
        } while (await input.MoveNextAsync().ConfigureAwait(false));
        token.ThrowIfCancellationRequested();
        emit("recognizing", true);
        return count < 2000 ? "" : voice.Finish(stream);
    }
}
