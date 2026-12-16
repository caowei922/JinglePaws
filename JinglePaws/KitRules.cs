using System;
using System.Collections.Generic;
using System.Linq;

namespace JinglePaws;

/// <summary>Shared, platform-neutral input and rhythm rules. Keys are WPF-independent strings.</summary>
public static class KitRules
{
    /// <summary>Drum order: hi-hat, snare, kick, high tom, crash, mid tom, floor tom, ride.</summary>
    public const string Keys = "ASDFHJKL";

    public static readonly (string Name, string Short, string Hint)[] Kits =
    {
        ("踩镲", "HH", "HH"), ("军鼓", "SD", "SD"), ("底鼓", "KD", "KD"), ("嗵鼓 1", "HT", "T1"),
        ("吊镲", "CR", "CR"), ("嗵鼓 2", "MT", "T2"), ("落地嗵", "FT", "FT"), ("叮叮镲", "RD", "RD")
    };

    public static int Index(string key)
    {
        if (string.IsNullOrEmpty(key) || key.Length != 1) return -1;
        return Keys.IndexOf(char.ToUpperInvariant(key[0]));
    }

    /// <summary>
    /// Where each drum sits inside the 760x670 illustration, in the same order as <see cref="Keys"/>.
    /// The artwork draws and the mouse hit regions both read these, so they can never drift apart.
    /// </summary>
    public static readonly (double X, double Y, double Rx, double Ry)[] Positions =
    {
        (96, 255, 77, 34),    // hi-hat
        (344, 274, 71, 51),   // snare
        (383, 385, 113, 100), // kick
        (208, 207, 69, 40),   // high tom
        (122, 176, 83, 33),   // crash
        (459, 169, 66, 35),   // mid tom
        (582, 304, 77, 41),   // floor tom
        (650, 188, 86, 42)    // ride bell
    };

    public static string KeyFor(int drum) => Keys[drum].ToString();

    /// <summary>Shift gives a full-power accent; a plain press is a comfortable 78 percent.</summary>
    public static double Velocity(string key, bool shift) => shift ? 1.0 : 0.78;

    public static readonly string[] Grooves = { "JINGLE PAWS", "RUM PUM PUM", "SLEIGH BELLS" };

    /// <summary>
    /// One sixteenth-note step per character. Layers follow the drum order above, so every
    /// groove has exactly eight lines: HH, SD, KD, HT, CR, MT, FT, RD.
    /// </summary>
    public static readonly string[][] Patterns =
    {
        new[]
        {
            "H.H.H.H.H.H.H.H.", // hi-hat, steady eighth notes
            "....S.......S...", // snare on the back beat
            "K...K...K...K...", // kick, four on the floor
            "..T.T..T.T..T.T.", // high tom off-beats
            "..R.R...R.R...R.", // crash accents on the off-beats
            "......M...M...M.", // mid tom fill
            "..F...F...F...F.", // floor tom pickup
            "........D......."  // ride bell accent
        },
        new[]
        {
            "H.H.H.H.H.H.H.H.",
            "....S.......S...",
            "K..K..K...K..K..",
            ".......T........",
            "............R...",
            "....M....M....M.",
            "..F.......F.....",
            "..............D."
        },
        new[]
        {
            "H.H.H.H.H.H.H.H.",
            "....S.......S...",
            "K...K.....K...K.",
            "......T...T.....",
            "....R...R...R...",
            "..M...M...M.....",
            ".......F......F.",
            "..........D....."
        }
    };

    public const double StepSeconds = 60.0 / 96.0 / 4.0;

    public static bool ShouldAutoPlay(int step, int drum, int style)
    {
        if (style < 0 || style >= Patterns.Length) return false;
        var layer = Patterns[style][drum];
        if (step < 0 || step >= layer.Length) return false;
        var c = layer[step];
        // Each layer spells its own drum with a distinct letter, so a pattern stays readable.
        return c != '.' && c == DrumLetter(drum);
    }

    private static char DrumLetter(int drum) => drum switch
    {
        0 => 'H', 1 => 'S', 2 => 'K', 3 => 'T', 4 => 'R', 5 => 'M', 6 => 'F', 7 => 'D',
        _ => '.'
    };

    /// <summary>Human-readable note for a step, used by the help text and the web demo.</summary>
    public static string[] GrooveNote { get; } = { "叮当爪", "小鼓手", "雪橇铃" };

    public static int GridColumns(double width) => width < 440 ? 2 : 4;

    public static string FormatTime(double seconds)
    {
        var ticks = Math.Max(0, (int)Math.Round(seconds * 100));
        return $"{ticks / 6000}:{ticks / 100 % 60:00}.{ticks % 100:00}";
    }
}
