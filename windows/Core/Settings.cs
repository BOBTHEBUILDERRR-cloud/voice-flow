namespace VoiceFlow;

/// <summary>What the person chose.</summary>
public sealed record Settings
{
    public Hotkey Hotkey { get; init; } = new();
    /// <summary>A Whisper language code, "" for the same as Windows, or "auto" to work it out each time.</summary>
    public string Language { get; init; } = "";
    /// <summary>Part of the microphone's name, or "" for the Windows default.</summary>
    public string Microphone { get; init; } = "";
    public bool LivePreview { get; init; } = true;
    public bool MuteWhileDictating { get; init; }
    public bool SpeakAnswers { get; init; } = true;
    /// <summary>"natural:name" or a Windows voice id. "" is the best available.</summary>
    public string Voice { get; init; } = "";
    public Appearance Appearance { get; init; } = Appearance.System;
    public Accent Accent { get; init; } = Accent.Teal;
    public BarPlace BarPlace { get; init; } = BarPlace.Bottom;
    /// <summary>What to call the person. Only ever used on this PC.</summary>
    public string Name { get; init; } = "";
    public bool Welcomed { get; init; }
    /// <summary>Saying "press enter" at the end sends the message, and "scratch that" undoes the last one.</summary>
    public bool SpokenCommands { get; init; } = true;
    public bool Pro { get; init; }
    public Guid? ActiveMode { get; init; }
    /// <summary>Language to write in, or "" to leave it as it was said. Pro.</summary>
    public string TranslateTo { get; init; } = "";
    public BarLook BarLook { get; init; } = BarLook.Classic;
    public bool Sounds { get; init; } = true;
    public bool ShowIdlePill { get; init; } = true;
    /// <summary>Installs new versions while nobody is using the PC.</summary>
    public bool AutoUpdate { get; init; } = true;
    public Retention Retention { get; init; } = Retention.Forever;
    public AIProvider Provider { get; init; } = AIProvider.None;
    public string ClaudeModel { get; init; } = "claude-opus-5-6";
    /// <summary>Off unless chosen, because it sends dictated text to the AI company.</summary>
    public bool SmartCleanup { get; init; }
    public Dictionary<AppCategory, Tone> Tones { get; init; } = new()
    {
        [AppCategory.Personal] = Tone.Casual, [AppCategory.Work] = Tone.Casual, [AppCategory.Email] = Tone.Formal, [AppCategory.Other] = Tone.Formal,
    };

    public Tone ToneFor(AppCategory c) => Tones.GetValueOrDefault(c, Tone.Formal);
}
