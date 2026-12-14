// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.UiBridge.Messages;

namespace AnyaAssistant.UiBridge.Handlers;

internal sealed class VoiceHandler(Voice voice) : IBridgeHandler
{
    public bool IsExclusive => true;

    public bool CanHandle(BridgeMessage message) => message is VoiceMessage;

    public async Task<object> HandleAsync(BridgeMessage message, BridgeHandlerContext context)
    {
        if (!voice.Available) throw new InvalidOperationException("Модель Vosk не установлена.");
        var microphone = new Microphone();
        context.SetCapture(microphone);
        byte[] audio;
        try
        {
            audio = await microphone.CaptureAsync(level => context.Emit("level", level), context.CancellationToken);
        }
        finally
        {
            context.SetCapture(null);
        }

        context.Emit("recognizing", true);
        return new { text = audio.Length < 4000 ? "" : voice.Transcribe(audio) };
    }
}
