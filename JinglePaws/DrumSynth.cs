using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace JinglePaws;

/// <summary>
/// Short percussion voices. Each drum is synthesized in code by default; drop 16-bit
/// WAV files named after the drums into a "sounds" folder next to JinglePaws.exe to
/// replace any of them (see <see cref="LoadSamples"/>). No network or extra codecs needed.
///
/// Two output paths are supported. The fast path writes straight to a waveOut device and
/// gives sample-accurate timing. When a machine refuses direct output (locked-down or
/// virtualised hosts), the fallback renders each hit to a small WAV file and plays it
/// through the system default device, so the cat is never silent.
/// </summary>
public sealed class DrumSynth : IDisposable
{
    private const int Rate = 44100;
    private const int Voices = 16;
    private readonly short[] _mix = new short[1024];
    private readonly Voice[] _voices = new Voice[Voices];
    private readonly ConcurrentQueue<Voice> _queue = new ConcurrentQueue<Voice>();
    private readonly Action<Action> _dispatcher;
    private readonly object _fallbackLock = new();
    private IntPtr _device;
    private Thread? _audio;
    private volatile bool _running;
    private int _nextVoice;
    private int _fallbackCounter;
    private string? _fallbackFolder;
    private bool _disposed;
    // Sample data never changes after Start(), so the audio thread reads it without locking.
    private float[][] _samples = new float[8][];
    private double[] _sampleGain = new double[8];
    private int _sampleVoices;
    private string _sampleSource = "";
    private string _sampleNames = "";

    private sealed class Voice
    {
        public int Drum; public double Phase, Phase2, Phase3, Velocity;
        public int Age, Duration; public double Noise;
        public float[]? Clip; public double ClipGain;
    }

    public bool IsAvailable { get; private set; }
    public bool IsMuted { get; private set; }
    public string Status { get; private set; } = "正在准备鼓组";
    /// <summary>Which output path is in use, or why audio could not start.</summary>
    public string Detail { get; private set; } = "";
    /// <summary>How many of the eight drums are currently using a WAV file instead of synthesis.</summary>
    public int SampleVoices => _sampleVoices;
    /// <summary>Where the replacement WAV files were read from, or "" when all drums are synthesized.</summary>
    public string SampleSource => _sampleSource;
    /// <summary>File names of the loaded replacement WAVs, e.g. "01-hihat.wav, 03-kick.wav".</summary>
    public string SampleNames => _sampleNames;

    /// <summary>Looks for a "sounds" folder beside the executable (and one level up for a
    /// source checkout) and loads any WAV files found. Call once before <see cref="Start"/>.</summary>
    public static string DefaultSampleFolder() => DefaultSampleFolder(out _);

    /// <summary>Same as <see cref="DefaultSampleFolder()"/> but also reports whether that folder
    /// already existed, so a first run can create it without second-guessing the lookup.</summary>
    public static string DefaultSampleFolder(out bool exists)
    {
        exists = false;
        var candidates = new List<string>();
        try
        {
            var exe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrEmpty(exe))
            {
                var dir = Path.GetDirectoryName(exe);
                if (dir is not null)
                {
                    candidates.Add(Path.Combine(dir, "sounds"));
                    candidates.Add(Path.Combine(dir, "..", "sounds"));
                }
            }
        }
        catch { /* process inspection is optional */ }
        // Last resort: a single-file bundle extracts itself to a temp folder, so fall back to app data.
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JinglePaws", "sounds");
        candidates.Add(appData);
        foreach (var path in candidates)
        {
            var full = Path.GetFullPath(path);
            if (Directory.Exists(full)) { exists = true; return full; }
        }
        // Nothing exists yet: prefer the folder beside the real executable, else app data.
        return Path.GetFullPath(candidates.Count > 0 ? candidates[0] : appData);
    }

    /// <summary>
    /// Replaces any drum whose WAV file is found in <paramref name="folder"/>. Files are
    /// matched by the English names in <see cref="KitRules.Kits"/> (HH, SD, KD, HT, CR,
    /// MT, FT, RD, e.g. "hh.wav" or "01-hihat.wav"); Chinese names also work. A missing or
    /// unreadable file simply keeps the synthesized voice for that drum.
    /// Returns how many drums were replaced.
    /// </summary>
    public int LoadSamples(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return 0;
        var loaded = new float[8][];
        var found = 0;
        var names = new List<string>();
        for (var drum = 0; drum < 8; drum++)
        {
            var file = FindSampleFile(folder, drum);
            if (file is null) continue;
            if (!TryReadWav(file, out var clip, out var rate) || clip.Length == 0) continue;
            loaded[drum] = clip;
            found++;
            names.Add(Path.GetFileName(file));
            // Remember the original rate so non-44.1 kHz recordings keep their pitch.
            _sampleGain[drum] = rate / (double)Rate;
        }
        _samples = loaded;
        _sampleVoices = found;
        _sampleSource = found > 0 ? folder : "";
        _sampleNames = string.Join(", ", names);
        return found;
    }

    private static readonly string[] DefaultNames =
    {
        "01-hihat", "02-snare", "03-kick", "04-high-tom", "05-crash", "06-mid-tom", "07-floor-tom", "08-ride"
    };

    private static string? FindSampleFile(string folder, int drum)
    {
        // Short code first (HH, SD...), then numbered English name, then the Chinese drum name.
        var candidates = new List<string> { KitRules.Kits[drum].Short, DefaultNames[drum], KitRules.Kits[drum].Name };
        foreach (var name in candidates)
        {
            var exact = Path.Combine(folder, name + ".wav");
            if (File.Exists(exact)) return exact;
        }
        // Case-insensitive scan covers "HH.WAV", "03-Kick.wav" and similar edits on any OS.
        foreach (var name in candidates)
            foreach (var file in Directory.EnumerateFiles(folder, "*.wav"))
                if (string.Equals(Path.GetFileNameWithoutExtension(file), name, StringComparison.OrdinalIgnoreCase)) return file;
        return null;
    }

    /// <summary>Reads a PCM (8/16/24/32-bit) or 32-bit float WAV file into mono samples in [-1, 1].</summary>
    private static bool TryReadWav(string path, out float[] samples, out int rate)
    {
        samples = Array.Empty<float>();
        rate = Rate;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44 || bytes[0] != 'R' || bytes[1] != 'I' || bytes[2] != 'F' || bytes[3] != 'F' || bytes[8] != 'W' || bytes[9] != 'A' || bytes[10] != 'V' || bytes[11] != 'E') return false;
            int format = 1, channels = 1, bits = 16, offset = 12, dataOffset = -1, dataLength = 0;
            while (offset + 8 <= bytes.Length)
            {
                var id = System.Text.Encoding.ASCII.GetString(bytes, offset, 4);
                var size = BitConverter.ToInt32(bytes, offset + 4);
                var body = offset + 8;
                if (id == "fmt " && body + 16 <= bytes.Length)
                {
                    format = BitConverter.ToInt16(bytes, body);
                    channels = BitConverter.ToInt16(bytes, body + 2);
                    rate = BitConverter.ToInt32(bytes, body + 4);
                    bits = BitConverter.ToInt16(bytes, body + 14);
                    if (format == 0xFFFE && body + 26 <= bytes.Length) format = BitConverter.ToInt16(bytes, body + 24);
                }
                else if (id == "data") { dataOffset = body; dataLength = Math.Min(size, bytes.Length - body); break; }
                offset = body + size + (size & 1);
            }
            if (dataOffset < 0 || channels < 1 || rate < 4000 || rate > 192000 || dataLength <= 0) return false;
            var bytesPerSample = bits / 8;
            if (format != 1 && format != 3) return false;
            if (format == 1 && bytesPerSample != 1 && bytesPerSample != 2 && bytesPerSample != 3 && bytesPerSample != 4) return false;
            if (format == 3 && bits != 32) return false;
            var frames = dataLength / (bytesPerSample * channels);
            if (frames <= 0) return false;
            // Cap very long files so a misplaced track cannot exhaust memory; 10 s is plenty for a drum hit.
            frames = Math.Min(frames, rate * 10);
            samples = new float[frames];
            for (var f = 0; f < frames; f++)
            {
                double sum = 0;
                for (var c = 0; c < channels; c++)
                {
                    var p = dataOffset + (f * channels + c) * bytesPerSample;
                    double value;
                    if (format == 3) value = BitConverter.ToSingle(bytes, p);
                    else if (bytesPerSample == 1) value = (bytes[p] - 128) / 128.0;
                    else if (bytesPerSample == 2) value = BitConverter.ToInt16(bytes, p) / 32768.0;
                    else if (bytesPerSample == 3) value = ((bytes[p] | (bytes[p + 1] << 8) | ((sbyte)bytes[p + 2] << 16))) / 8388608.0;
                    else value = BitConverter.ToInt32(bytes, p) / 2147483648.0;
                    sum += value;
                }
                samples[f] = (float)(sum / channels);
            }
            return true;
        }
        catch { return false; }
    }

    public DrumSynth(Action<Action> dispatcher) => _dispatcher = dispatcher;

    public void Start()
    {
        try
        {
            if (TryStartDirect()) return;
            if (TryStartFallback()) return;
            throw new InvalidOperationException("没有可用的音频输出设备");
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            Status = "音频未启用 · 仍可按键演奏";
            Detail = ex.Message;
            Report();
        }
    }

    /// <summary>The preferred path: write samples straight to a waveOut device.</summary>
    private bool TryStartDirect()
    {
        var format = new WaveFormat
        {
            Size = (short)Marshal.SizeOf<WaveFormat>(), Format = 1, Channels = 1,
            Rate = Rate, AverageBytes = Rate * 2, BlockAlign = 2, Bits = 16
        };
        // The default mapper is tried first, then every enumerated device: on some
        // machines the mapper points at a disabled endpoint while a real device works.
        var attempts = new List<int> { -1 };
        var count = waveOutGetNumDevs();
        for (var id = 0; id < count; id++) attempts.Add(id);
        foreach (var deviceId in attempts)
        {
            var candidate = format;
            if (waveOutOpen(out _device, deviceId, ref candidate, IntPtr.Zero, IntPtr.Zero, 0) != 0) continue;
            _running = true;
            _audio = new Thread(AudioLoop) { IsBackground = true, Name = "JinglePaws Synth" };
            _audio.Start();
            IsAvailable = true;
            Status = "鼓组已就绪";
            Detail = deviceId < 0 ? "默认音频设备" : $"音频设备 {deviceId}";
            Report();
            return true;
        }
        _device = IntPtr.Zero;
        return false;
    }

    /// <summary>The safety net: render a hit to WAV and let the system play it.</summary>
    private bool TryStartFallback()
    {
        try
        {
            var folder = Path.Combine(Path.GetTempPath(), "JinglePaws");
            Directory.CreateDirectory(folder);
            _fallbackFolder = folder;
            // Prove the path works before claiming audio is ready.
            var probe = Path.Combine(folder, "probe.wav");
            WriteWav(probe, new short[Rate / 20]);
            if (!PlaySoundWav(probe, async: true)) return false;
            _running = true;
            _audio = new Thread(FallbackLoop) { IsBackground = true, Name = "JinglePaws Fallback" };
            _audio.Start();
            IsAvailable = true;
            Status = "鼓组已就绪";
            Detail = "系统播放设备";
            Report();
            return true;
        }
        catch
        {
            _fallbackFolder = null;
            return false;
        }
    }

    public void Trigger(int drum, double velocity)
    {
        if (!IsAvailable || IsMuted) return;
        var index = Math.Clamp(drum, 0, 7);
        var v = new Voice { Drum = index, Velocity = Math.Clamp(velocity, 0.05, 1.0) };
        var clip = _samples[index];
        if (clip is not null) { v.Clip = clip; v.ClipGain = _sampleGain[index]; v.Duration = clip.Length; }
        _queue.Enqueue(v);
        Report();
    }

    public void ToggleMute()
    {
        IsMuted = !IsMuted;
        if (IsMuted) { for (var i = 0; i < Voices; i++) _voices[i] = new Voice(); }
        Report();
    }

    private void Report() => _dispatcher(() => Changed?.Invoke());
    public event Action? Changed;

    /// <summary>Direct-output loop: mixes every active voice and streams it to the device.</summary>
    private void AudioLoop()
    {
        while (_running)
        {
            while (_queue.TryDequeue(out var incoming))
            {
                _voices[_nextVoice % Voices] = incoming;
                _nextVoice++;
            }
            for (var i = 0; i < _mix.Length; i++)
            {
                var total = 0.0;
                for (var v = 0; v < _voices.Length; v++)
                {
                    var voice = _voices[v];
                    if (voice.Duration == 0) continue;
                    total += Sample(voice);
                    voice.Age++;
                    if (voice.Age >= voice.Duration) voice.Duration = 0;
                }
                // Soft ceiling: single hits stay bright, busy bars stay clean.
                _mix[i] = (short)(Math.Tanh(total * 0.72) * 24900);
            }
            if (_running) waveOutWrite(_device, _mix, (uint)(_mix.Length * 2));
            else break;
        }
    }

    /// <summary>Fallback loop: renders queued hits into WAV files and plays them.</summary>
    private void FallbackLoop()
    {
        while (_running)
        {
            while (_queue.TryDequeue(out var incoming)) PlayFallbackVoice(incoming);
            Thread.Sleep(15);
        }
    }

    /// <summary>Renders one hit offline and plays it through the system default device.</summary>
    private void PlayFallbackVoice(Voice voice)
    {
        var folder = _fallbackFolder;
        if (folder is null) return;
        try
        {
            var frames = Math.Max(1, (int)(Rate * 0.9));
            if (voice.Clip is not null) frames = Math.Min(voice.Clip.Length, Rate * 10);
            var buffer = new short[frames];
            for (var i = 0; i < frames; i++)
            {
                // Sample sets the voice duration on its first call, so it must always run.
                var value = Sample(voice);
                voice.Age++;
                if (voice.Duration > 0 && voice.Age >= voice.Duration) voice.Duration = 0;
                buffer[i] = (short)(Math.Tanh(value * 0.72) * 24900);
            }
            lock (_fallbackLock)
            {
                var name = $"hit-{Environment.CurrentManagedThreadId}-{Interlocked.Increment(ref _fallbackCounter)}.wav";
                var path = Path.Combine(folder, name);
                WriteWav(path, buffer);
                PlaySoundWav(path, async: true);
            }
        }
        catch { /* audio is a nicety; never let it break the pet */ }
    }

    /// <summary>Writes a 16-bit mono PCM WAV file.</summary>
    private static void WriteWav(string path, short[] samples)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
        using var writer = new BinaryWriter(stream);
        var dataSize = samples.Length * 2;
        writer.Write(new[] { 'R', 'I', 'F', 'F' });
        writer.Write(36 + dataSize);
        writer.Write(new[] { 'W', 'A', 'V', 'E' });
        writer.Write(new[] { 'f', 'm', 't', ' ' });
        writer.Write(16);
        writer.Write((short)1);          // PCM
        writer.Write((short)1);          // mono
        writer.Write(Rate);
        writer.Write(Rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(new[] { 'd', 'a', 't', 'a' });
        writer.Write(dataSize);
        foreach (var s in samples) writer.Write(s);
        writer.Flush();
    }

    /// <summary>Asks the shell to play a WAV file; asynchronous so the UI never stalls.</summary>
    private static bool PlaySoundWav(string path, bool async)
    {
        const uint SND_FILENAME = 0x00020000;
        const uint SND_ASYNC = 0x00010000;
        const uint SND_NODEFAULT = 0x00000002;
        return PlaySound(path, IntPtr.Zero, SND_FILENAME | SND_NODEFAULT | (async ? SND_ASYNC : 0));
    }

    private static double Sample(Voice v)
    {
        if (v.Clip is not null)
        {
            // Linear interpolation between samples so 44.1/48 kHz recordings play at true pitch.
            var pos = v.Age * v.ClipGain;
            var i = (int)pos;
            if (i >= v.Clip.Length - 1) return v.Clip[v.Clip.Length - 1] * v.Velocity;
            var frac = pos - i;
            return (v.Clip[i] + (v.Clip[i + 1] - v.Clip[i]) * frac) * v.Velocity;
        }
        var t = v.Age / (double)Rate;
        var noise = v.Noise = v.Noise * 0.31 + (Random.Shared.NextDouble() * 2 - 1) * 0.69;
        double s = 0;
        switch (v.Drum)
        {
            case 0: // Closed hi-hat: metallic inharmonic partials + a short brush of noise.
                if (v.Age == 0) v.Duration = 6500;
                s = noise * Math.Exp(-t * 67) * 0.57 + (Math.Sin(v.Phase) + 0.45 * Math.Sin(v.Phase2 * 1.41)) * Math.Exp(-t * 55) * 0.14;
                v.Phase += 3520 * Math.Tau / Rate; v.Phase2 += 5270 * Math.Tau / Rate;
                break;
            case 1: // Snare: pitched membrane plus filtered wires.
                if (v.Age == 0) v.Duration = 14500;
                var snareBody = Math.Sin(v.Phase) * Math.Exp(-t * 26) * 0.63 + Math.Sin(v.Phase * 1.49) * Math.Exp(-t * 38) * 0.27;
                var wires = noise * Math.Exp(-t * 22) * 0.58;
                s = snareBody + wires;
                v.Phase += (148 + 56 * Math.Exp(-t * 55)) * Math.Tau / Rate;
                break;
            case 2: // Kick: fast downward pitch sweep and a subtle beater click.
                if (v.Age == 0) v.Duration = 18000;
                s = Math.Sin(v.Phase) * Math.Exp(-t * 13) * 0.98 + noise * Math.Exp(-t * 120) * 0.13;
                v.Phase += (49 + 102 * Math.Exp(-t * 38)) * Math.Tau / Rate;
                break;
            case 3: // High tom.
                if (v.Age == 0) v.Duration = 17000;
                s = Math.Sin(v.Phase) * Math.Exp(-t * 16) * 0.77 + noise * Math.Exp(-t * 66) * 0.15;
                v.Phase += (176 + 70 * Math.Exp(-t * 33)) * Math.Tau / Rate;
                break;
            case 4: // Crash: broadband wash with a slow shimmering decay.
                if (v.Age == 0) v.Duration = 49000;
                s = (noise * 0.63 + Math.Sin(v.Phase) * 0.11 + Math.Sin(v.Phase2) * 0.08) * Math.Exp(-t * 6.4) * (1 + Math.Sin(v.Phase3) * 0.09);
                v.Phase += 2850 * Math.Tau / Rate; v.Phase2 += 4610 * Math.Tau / Rate; v.Phase3 += 14 * Math.Tau / Rate;
                break;
            case 5: // Mid tom.
                if (v.Age == 0) v.Duration = 19000;
                s = Math.Sin(v.Phase) * Math.Exp(-t * 15) * 0.81 + noise * Math.Exp(-t * 60) * 0.15;
                v.Phase += (133 + 62 * Math.Exp(-t * 31)) * Math.Tau / Rate;
                break;
            case 6: // Floor tom: longer, lower, with a little shell resonance.
                if (v.Age == 0) v.Duration = 23000;
                s = Math.Sin(v.Phase) * Math.Exp(-t * 12) * 0.86 + Math.Sin(v.Phase * 1.53) * Math.Exp(-t * 27) * 0.14 + noise * Math.Exp(-t * 67) * 0.11;
                v.Phase += (94 + 53 * Math.Exp(-t * 29)) * Math.Tau / Rate;
                break;
            case 7: // Ride: glassy ping over a subdued metallic tail.
                if (v.Age == 0) v.Duration = 25000;
                s = (Math.Sin(v.Phase) * 0.22 + Math.Sin(v.Phase2) * 0.15 + Math.Sin(v.Phase3) * 0.10 + noise * 0.19) * Math.Exp(-t * 10);
                v.Phase += 3800 * Math.Tau / Rate; v.Phase2 += 5205 * Math.Tau / Rate; v.Phase3 += 7190 * Math.Tau / Rate;
                break;
        }
        return s * v.Velocity;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true; _running = false;
        if (_device != IntPtr.Zero)
        {
            waveOutReset(_device);
            waveOutClose(_device);
            _device = IntPtr.Zero;
        }
        _audio?.Join(350);
        try
        {
            if (_fallbackFolder is not null && Directory.Exists(_fallbackFolder))
                foreach (var file in Directory.GetFiles(_fallbackFolder, "*.wav")) File.Delete(file);
        }
        catch { /* temp cleanup is best effort */ }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormat { public short Size, Format, Channels; public int Rate, AverageBytes; public short BlockAlign, Bits; }
    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr handle, int deviceId, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr handle, short[] data, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr handle);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr handle);
    [DllImport("winmm.dll")] private static extern int waveOutGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern bool PlaySound(string path, IntPtr handle, uint flags);
}
