using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JinglePaws;

/// <summary>Offline test renderer; validates application inputs and outputs real PNG previews.</summary>
internal static class TestSuite
{
    public static int Run(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var failures = new System.Collections.Generic.List<string>();
            void Check(bool ok, string msg) { if (!ok) failures.Add(msg); }

            // Key layout: eight distinct keys, every key maps back to its own drum.
            Check(KitRules.Keys.Length == 8 && KitRules.Keys.Distinct().Count() == 8, "eight unique drum pads");
            for (var d = 0; d < 8; d++)
                Check(KitRules.Index(KitRules.KeyFor(d).ToLowerInvariant()) == d, $"case-insensitive key {d}");
            Check(KitRules.Index("z") == -1 && KitRules.Index("") == -1, "unbound keys ignored");
            Check(KitRules.Velocity("a", true) > KitRules.Velocity("a", false), "shift accent");
            Check(KitRules.GridColumns(720) == 4 && KitRules.GridColumns(344) == 2, "responsive drum pad layout");
            Check(KitRules.FormatTime(0) == "0:00.00" && KitRules.FormatTime(60.009) == "1:00.01", "elapsed time formatting");

            // Every groove must play, overlap itself, and stay inside one bar.
            Check(KitRules.Patterns.Length == KitRules.Grooves.Length, "a named groove per pattern set");
            var letters = new[] { 'H', 'S', 'K', 'T', 'R', 'M', 'F', 'D' };
            foreach (var groove in Enumerable.Range(0, KitRules.Patterns.Length))
            {
                Check(KitRules.Patterns[groove].Length == 8, $"groove {groove} defines eight drum layers");
                for (var d = 0; d < 8; d++)
                {
                    var pattern = KitRules.Patterns[groove][d];
                    Check(pattern.Length == 16, $"groove {groove} layer {d} is one bar of sixteen steps");
                    Check(pattern.All(c => c == '.' || c == letters[d]), $"groove {groove} layer {d} only uses its own drum letter");
                }
                var active = Enumerable.Range(0, 16).Count(s => Enumerable.Range(0, 8).Any(d => KitRules.ShouldAutoPlay(s, d, groove)));
                var hits = Enumerable.Range(0, 16).Sum(s => Enumerable.Range(0, 8).Count(d => KitRules.ShouldAutoPlay(s, d, groove)));
                Check(active >= 8 && hits >= 16, $"groove {groove} plays across the bar");
                Check(Enumerable.Range(0, 16).Any(s => Enumerable.Range(0, 8).Count(d => KitRules.ShouldAutoPlay(s, d, groove)) > 1), $"groove {groove} has simultaneous hits");
                Check(KitRules.ShouldAutoPlay(0, 2, groove), $"groove {groove} starts on the kick");
            }

            // Rendering: the art must load and the canvas must stay mostly transparent.
            var art = new KittenArt();
            Check(art.HasKit, "embedded drum-kit illustration available");
            var raster = new RenderTargetBitmap(760, 670, 96, 96, PixelFormats.Pbgra32);
            art.Measure(new Size(760, 670)); art.Arrange(new Rect(0, 0, 760, 670)); art.UpdateLayout();
            raster.Render(art);
            var stride = 760 * 4;
            var pixels = new byte[stride * 670];
            raster.CopyPixels(pixels, stride, 0);
            var transparent = 0;
            for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] == 0) transparent++;
            Check(transparent > pixels.Length / 4 * .25, "canvas keeps substantial alpha transparency");

            // Window layout at both supported widths.
            var window = new MainWindow(false) { ShowActivated = false };
            window.Show();
            window.Width = 800; window.Height = 804; window.RenderSnapshot(Path.Combine(directory, "preview.png"));
            window.Width = 420; window.Height = 754; window.RenderSnapshot(Path.Combine(directory, "compact.png"));
            window.Close();

            // Audio: exercise the real Windows wave output path rather than a mocked status.
            var synth = new DrumSynth(a => a());
            // Replacement samples: a tiny 22.05 kHz WAV written to a temp folder must be picked up.
            var sampleDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "JinglePawsSamplesTest");
            System.IO.Directory.CreateDirectory(sampleDir);
            foreach (var f in System.IO.Directory.GetFiles(sampleDir, "*.wav")) System.IO.File.Delete(f);
            {
                var samples = new short[2205];
                for (var i = 0; i < samples.Length; i++) samples[i] = (short)(Math.Sin(i * 0.2) * 8000);
                using (var stream = new System.IO.FileStream(System.IO.Path.Combine(sampleDir, "01-hihat.wav"), System.IO.FileMode.Create))
                using (var writer = new System.IO.BinaryWriter(stream))
                {
                    writer.Write(new[] { 'R', 'I', 'F', 'F' }); writer.Write(36 + samples.Length * 2); writer.Write(new[] { 'W', 'A', 'V', 'E' });
                    writer.Write(new[] { 'f', 'm', 't', ' ' }); writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                    writer.Write(22050); writer.Write(22050 * 2); writer.Write((short)2); writer.Write((short)16);
                    writer.Write(new[] { 'd', 'a', 't', 'a' }); writer.Write(samples.Length * 2);
                    foreach (var s in samples) writer.Write(s);
                }
            }
            var loadedSamples = synth.LoadSamples(sampleDir);
            Check(loadedSamples == 1 && synth.SampleVoices == 1, "custom WAV sample replaces its drum");
            // Alias + stereo + 44.1 kHz coverage: "hh.wav" must still map to the hi-hat, and a stereo file must downmix.
            var aliasDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "JinglePawsAliasTest");
            System.IO.Directory.CreateDirectory(aliasDir);
            foreach (var f in System.IO.Directory.GetFiles(aliasDir, "*.wav")) System.IO.File.Delete(f);
            {
                var frames = 4410;
                using (var stream = new System.IO.FileStream(System.IO.Path.Combine(aliasDir, "hh.wav"), System.IO.FileMode.Create))
                using (var writer = new System.IO.BinaryWriter(stream))
                {
                    writer.Write(new[] { 'R', 'I', 'F', 'F' }); writer.Write(36 + frames * 4); writer.Write(new[] { 'W', 'A', 'V', 'E' });
                    writer.Write(new[] { 'f', 'm', 't', ' ' }); writer.Write(16); writer.Write((short)1); writer.Write((short)2);
                    writer.Write(44100); writer.Write(44100 * 4); writer.Write((short)4); writer.Write((short)16);
                    writer.Write(new[] { 'd', 'a', 't', 'a' }); writer.Write(frames * 4);
                    for (var i = 0; i < frames; i++) { writer.Write((short)(Math.Sin(i * 0.1) * 9000)); writer.Write((short)(Math.Sin(i * 0.1) * 9000)); }
                }
            }
            var aliasSynth = new DrumSynth(a => a());
            var aliasLoaded = aliasSynth.LoadSamples(aliasDir);
            Check(aliasLoaded == 1 && aliasSynth.SampleVoices == 1, "alias filename and stereo WAV are accepted");
            aliasSynth.Dispose();
            try { System.IO.Directory.Delete(aliasDir, true); } catch { }
            synth.Start();
            Console.WriteLine("Audio: " + synth.Status + (synth.Detail.Length > 0 ? " | " + synth.Detail : "") + (loadedSamples > 0 ? $" | custom samples: {synth.SampleNames} (from {synth.SampleSource})" : ""));
            if (synth.IsAvailable)
            {
                for (var d = 0; d < 8; d++) synth.Trigger(d, 1);
                System.Threading.Thread.Sleep(700);
                // The fallback path writes real audio to disk; confirm it carries a signal.
                var fallbackDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "JinglePaws");
                if (System.IO.Directory.Exists(fallbackDir))
                {
                    var wavs = System.IO.Directory.GetFiles(fallbackDir, "*.wav").Where(f => !f.EndsWith("probe.wav")).ToArray();
                    if (wavs.Length > 0)
                    {
                        var bytes = System.IO.File.ReadAllBytes(wavs[0]);
                        var peak = 0;
                        for (var i = 44; i + 1 < bytes.Length; i += 2) peak = Math.Max(peak, Math.Abs(BitConverter.ToInt16(bytes, i)));
                        Check(peak > 1000, "fallback audio carries a real waveform");
                        Console.WriteLine($"Fallback WAV: {System.IO.Path.GetFileName(wavs[0])} peak={peak}");
                    }
                }
            }
            synth.Dispose();
            try { System.IO.Directory.Delete(sampleDir, true); } catch { }

            foreach (var f in failures) Console.Error.WriteLine("FAIL: " + f);
            Console.WriteLine($"Input/art tests: {(failures.Count == 0 ? "PASS" : "FAIL")}");
            return failures.Count == 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 2;
        }
    }
}
