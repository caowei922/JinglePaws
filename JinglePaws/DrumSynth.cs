using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace JinglePaws;

/// <summary>
/// Short synthesized percussion voices. No audio files, decoders or network needed.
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

    private sealed class Voice
    {
        public int Drum; public double Phase, Phase2, Phase3, Velocity;
        public int Age, Duration; public double Noise;
    }

    public bool IsAvailable { get; private set; }
    public bool IsMuted { get; private set; }
    public string Status { get; private set; } = "正在准备鼓组";
    /// <summary>Which output path is in use, or why audio could not start.</summary>
    public string Detail { get; private set; } = "";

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
        _queue.Enqueue(new Voice { Drum = Math.Clamp(drum, 0, 7), Velocity = Math.Clamp(velocity, 0.05, 1.0) });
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
