using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AudioRoute.LoopbackTone;

internal static class Program
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine($"LoopbackTone PID={Environment.ProcessId}");

        var seconds = GetDouble(args, "--seconds", 60);
        var frequency = GetDouble(args, "--freq", 440);
        var volume = GetDouble(args, "--volume", 0.25);
        var deviceName = GetArg(args, "--device-name");
        var freqEnd = GetDouble(args, "--freq-end", frequency);
        var sweep = HasFlag(args, "--sweep");

        MMDevice? device = null;
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            if (deviceName is not null)
            {
                var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
                for (var i = 0; i < collection.Count; i++)
                {
                    var candidate = collection[i];
                    string name;
                    try { name = candidate.FriendlyName; } catch { name = string.Empty; }
                    if (name.Contains(deviceName, StringComparison.OrdinalIgnoreCase) || candidate.ID.Contains(deviceName, StringComparison.OrdinalIgnoreCase))
                    {
                        device = candidate;
                        break;
                    }
                    candidate.Dispose();
                }
            }

            device ??= enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Console);
            Console.WriteLine($"Playing {frequency:0.#} Hz for {seconds:0.#}s on: {SafeName(device)} (id={device.ID})");

            var provider = new SineProvider(frequency, sweep ? freqEnd : frequency, seconds, volume);
            var player = new WasapiPlayerBuilder()
                .WithDevice(device)
                .WithLatency(80)
                .Build();
            player.Init(provider);
            player.Play();

            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                await Task.Delay(100);
            }

            player.Stop();
            await player.DisposeAsync();
            Console.WriteLine("Stopped.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"LoopbackTone error: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
        finally
        {
            try { device?.Dispose(); } catch { }
        }
    }

    private static string SafeName(MMDevice d)
    {
        try { return d.FriendlyName; } catch { return "Unknown"; }
    }

    private static string? GetArg(string[] args, string name)
    {
        for (var i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }

    private static double GetDouble(string[] args, string name, double fallback)
    {
        var raw = GetArg(args, name);
        return raw is not null && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
    }

    private static bool HasFlag(string[] args, string name)
        => args.Any(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    private sealed class SineProvider : IWaveProvider
    {
        private readonly double _freqStart;
        private readonly double _freqEnd;
        private readonly double _duration;
        private readonly float _amplitude;
        private readonly long _totalFrames;
        private long _frame;

        public SineProvider(double freqStart, double freqEnd, double durationSeconds, double amplitude)
        {
            _freqStart = freqStart;
            _freqEnd = freqEnd;
            _duration = Math.Max(0.05, durationSeconds);
            _amplitude = (float)Math.Clamp(amplitude, 0.0, 1.0);
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
            _totalFrames = (long)(48000 * _duration);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public int Read(Span<byte> buffer)
        {
            const int bytesPerFrame = 8; // 2 channels * 4 bytes float
            var frames = buffer.Length / bytesPerFrame;
            for (var i = 0; i < frames; i++)
            {
                var frameIndex = _frame + i;
                var dst = buffer.Slice(i * bytesPerFrame, bytesPerFrame);
                float sample;
                if (frameIndex >= _totalFrames)
                {
                    // Output silence after the requested duration; the player is stopped by Main.
                    sample = 0f;
                }
                else
                {
                    var t = frameIndex / 48000.0;
                    var freq = _freqStart + (_freqEnd - _freqStart) * (frameIndex / (double)_totalFrames);
                    // Smooth fade in/out to avoid clicks.
                    var fade = Math.Min(1.0, Math.Min(t / 0.03, (_duration - t) / 0.05));
                    fade = Math.Clamp(fade, 0.0, 1.0);
                    sample = (float)(Math.Sin(2 * Math.PI * freq * t) * _amplitude * fade);
                }

                var floats = MemoryMarshal.Cast<byte, float>(dst);
                floats[0] = sample;
                floats[1] = sample;
            }

            _frame += frames;
            return frames * bytesPerFrame;
        }
    }
}
