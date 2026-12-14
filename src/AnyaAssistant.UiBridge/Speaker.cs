using System.Runtime.InteropServices;
using System.Xml.Linq;
using NAudio.Dsp;
using System.Runtime.Versioning;

namespace AnyaAssistant.UiBridge;

[SupportedOSPlatform("windows")]
public static class Speaker
{
    // SAPI выводит речь в память, чтобы Web Audio измерял громкость воспроизводимого звука.
    public static byte[] Render(string text)
    {
        var objects = new Stack<object>();
        dynamic Create(string id)
        {
            var obj = Activator.CreateInstance(Type.GetTypeFromProgID(id, true)!)!;
            objects.Push(obj);
            return obj;
        }
        try
        {
            dynamic voice = Create("SAPI.SpVoice");
            dynamic token = Create("SAPI.SpObjectToken");
            token.SetId(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens\MSTTS_V110_ruRU_IrinaM");
            voice.Voice = token;
            dynamic memory = Create("SAPI.SpMemoryStream");
            memory.Format.Type = 22; // 22050 Hz, 16-bit mono
            voice.AudioOutputStream = memory;
            // Разметку задаёт только приложение. XElement экранирует текст ответа.
            var pitch = new XElement("pitch", new XAttribute("absmiddle", 2), text);
            const int sapiXml = 8 | 128; // SVSFIsXML | SVSFParseSapi
            voice.Speak(pitch.ToString(SaveOptions.DisableFormatting), sapiXml);
            return VoiceStyle.Apply((byte[])memory.GetData());
        }
        finally
        {
            while (objects.TryPop(out var item)) Marshal.FinalReleaseComObject(item);
        }
    }
}

internal static class VoiceStyle
{
    // SAPI выдаёт моно PCM16. Небольшое ускорение заодно поднимает форманты.
    private const int SampleRate = 22050;
    private const double Speed = 1.10;

    internal static byte[] Apply(byte[] audio)
    {
        var samples = MemoryMarshal.Cast<byte, short>(audio.AsSpan());
        var output = new byte[(int)(samples.Length / Speed) * sizeof(short)];
        var result = MemoryMarshal.Cast<byte, short>(output.AsSpan());
        // Лёгкий акцент на согласных, без усиления верхних свистящих частот.
        var presence = BiQuadFilter.PeakingEQ(SampleRate, 2650, 1.1f, 2f);
        var lowPass = BiQuadFilter.LowPassFilter(SampleRate, 9300, .707f);
        for (var i = 0; i < samples.Length; i++)
        {
            float filtered = lowPass.Transform(presence.Transform(samples[i]));
            samples[i] = (short)Math.Clamp(filtered, short.MinValue, short.MaxValue);
        }
        for (var i = 0; i < result.Length; i++)
        {
            var position = i * Speed;
            var left = (int)position;
            var right = Math.Min(left + 1, samples.Length - 1);
            result[i] = (short)(samples[left] + (samples[right] - samples[left]) * (position - left));
        }
        return output;
    }
}
