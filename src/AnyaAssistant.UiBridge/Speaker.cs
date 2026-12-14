using System.Runtime.InteropServices;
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
            voice.Speak(text, 16); // SVSFIsNotXML
            return (byte[])memory.GetData();
        }
        finally
        {
            while (objects.TryPop(out var item)) Marshal.FinalReleaseComObject(item);
        }
    }
}
