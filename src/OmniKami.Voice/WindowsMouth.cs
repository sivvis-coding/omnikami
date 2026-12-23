namespace OmniKami.Voice;

/// <summary>The voices in Spanish that come with Windows. They need nothing from the internet, and hardly anything from the processor.</summary>
public sealed class WindowsMouth : IMouth
{
    // Where Windows keeps them. The older programs of Windows only look at another place, with fewer voices.
    private const string Shelf = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices";
    private const int Rate = 24000, Of24kHz = 26, PlainText = 16;
    private readonly dynamic _voice;

    /// <summary>Their names, first the ones from Spain. Empty if Windows has none.</summary>
    public static IReadOnlyList<string> Voices() => [.. Tokens().Select(t => t.Name)];

    /// <param name="name">One of <see cref="Voices"/>. The first one if it is no longer there.</param>
    public WindowsMouth(string? name)
    {
        var all = Tokens();
        if (all.Count == 0) throw new VoiceException("Windows no tiene ninguna voz en español. Añade una en Configuración, Hora e idioma, Voz.");
        try
        {
            _voice = New("SAPI.SpVoice");
            _voice.Voice = (all.FirstOrDefault(t => t.Name == name) is { Name: not null } one ? one : all[0]).Token;
        }
        catch (Exception e) { throw Explained(e); }
    }

    public Sound Read(string sentence)
    {
        try
        {
            dynamic memory = New("SAPI.SpMemoryStream");
            memory.Format.Type = Of24kHz;
            _voice.AudioOutputStream = memory;
            _voice.Speak(sentence, PlainText);
            byte[] bytes = memory.GetData();
            var samples = new short[bytes.Length / sizeof(short)];
            Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * sizeof(short));
            return new(Trimmed(samples), Rate);
        }
        catch (Exception e) { throw Explained(e); }
    }

    /// <summary>They stay quiet for almost a second after each sentence, as if there were nothing else to say.</summary>
    internal static short[] Trimmed(short[] samples)
    {
        int last = samples.AsSpan().LastIndexOfAnyExceptInRange((short)-200, (short)200);
        return samples[..Math.Min(samples.Length, last + 1 + Rate / 4)];
    }

    private static List<(string Name, object Token)> Tokens()
    {
        var found = new List<(string Name, object Token)>();
        if (!OperatingSystem.IsWindows()) return found;
        try
        {
            dynamic shelf = New("SAPI.SpObjectTokenCategory");
            shelf.SetId(Shelf, false);
            dynamic tokens = shelf.EnumerateTokens("", "Language=C0A"); // Spain first
            for (int i = 0; i < tokens.Count; i++)
            {
                dynamic token = tokens.Item(i);
                string language = token.GetAttribute("Language"), name = token.GetDescription(0);
                const int spanish = 0x0A;
                if ((Convert.ToInt32(language.Split(';')[0], 16) & 0x3FF) == spanish) found.Add((name.Split(" - ")[0].Replace("Microsoft ", ""), token));
            }
        }
        catch (Exception e) { throw Explained(e); }
        return found;
    }

    private static dynamic New(string name) => Activator.CreateInstance(Type.GetTypeFromProgID(name, throwOnError: true)!)!;
    private static VoiceException Explained(Exception e) => e as VoiceException ?? new($"Windows no me deja usar su voz. Detalle técnico: {e.Message}");

    public void Dispose() { } // Windows lets go of it by itself
}
