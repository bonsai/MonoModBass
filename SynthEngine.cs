using System.Runtime.InteropServices;
using System.IO;
using System.Text;

namespace MonoModBass;

public sealed class SynthEngine : IDisposable
{
    private const int SampleRate = 48000, Frames = 1024, Buffers = 4;
    private static readonly object _logLock = new();
    private readonly object _gate = new();
    private readonly float[] _macro = [46, 24, 18, 68];
    private readonly List<Buffer> _buffers = [];
    private readonly WaveOutProc _callback;
    private IntPtr _device; private double _phase, _subPhase, _filter; private int _note = 45; private float _gateLevel;
    public SynthEngine() => _callback = Callback;
    public void SetMacro(string name, float value) { var i = name.ToLowerInvariant() switch { "tone" => 0, "bite" => 1, "motion" => 2, "weight" => 3, _ => -1 }; if (i >= 0) lock (_gate) _macro[i] = value; }
    public void NoteOn(int midi) { lock (_gate) _note = midi; _gateLevel = 1; }
    public void NoteOff(int midi) { lock (_gate) if (midi == _note) _gateLevel = 0; }
    public void Start()
    {
        var sampleRates = new[] { SampleRate, 44100, 32000, 22050 };
        uint lastResult = 0;
        WaveFormat format = new() { nChannels = 2, wBitsPerSample = 16, nBlockAlign = 4, wFormatTag = 1 };
        foreach (var sr in sampleRates)
        {
            format.nSamplesPerSec = (uint)sr;
            format.nAvgBytesPerSec = (uint)(sr * 4);
            LogDiagnostic($"Attempting waveOutOpen sampleRate={sr}");
            lastResult = Native.waveOutOpen(out _device, -1, ref format, _callback, IntPtr.Zero, 0x00030000);
            var sb = new StringBuilder(512);
            var txtRes = Native.waveOutGetErrorText(lastResult, sb, (uint)sb.Capacity);
            var text = txtRes == 0 ? sb.ToString() : $"(no text for {lastResult})";
            LogDiagnostic($"waveOutOpen result={lastResult} text={text}");
            if (lastResult == 0)
            {
                LogDiagnostic($"Opened device: {_device} sampleRate={sr}");
                break;
            }
        }
        Throw(lastResult);
        for (var i = 0; i < Buffers; i++) { var b = new Buffer(Frames); _buffers.Add(b); Native.waveOutPrepareHeader(_device, b.HeaderPtr, Marshal.SizeOf<WaveHeader>()); Render(b.Samples); b.Copy(); Throw(Native.waveOutWrite(_device, b.HeaderPtr, Marshal.SizeOf<WaveHeader>())); }
    }
    private void Callback(IntPtr hwo, uint message, IntPtr instance, IntPtr parameter1, IntPtr parameter2)
    {
        if (message != 0x3BD) return; // WOM_DONE
        var buffer = _buffers.FirstOrDefault(x => x.HeaderPtr == parameter1); if (buffer is null) return;
        Render(buffer.Samples); buffer.Copy(); Native.waveOutWrite(_device, buffer.HeaderPtr, Marshal.SizeOf<WaveHeader>());
    }
    private void Render(short[] output)
    {
        float tone, bite, motion, weight, level; int note;
        lock (_gate) { tone = _macro[0]; bite = _macro[1]; motion = _macro[2]; weight = _macro[3]; level = _gateLevel; note = _note; }
        var frequency = 440.0 * Math.Pow(2, (note - 69) / 12.0); var lfoHz = 0.15 + motion / 100 * 8;
        for (var frame = 0; frame < Frames; frame++)
        {
            _phase = (_phase + frequency / SampleRate) % 1; _subPhase = (_subPhase + frequency / 2 / SampleRate) % 1;
            var lfo = Math.Sin(2 * Math.PI * ((_phase * lfoHz / frequency) % 1)) * motion / 100;
            var saw = (float)(2 * _phase - 1); var square = _phase < .5 ? 1f : -1f; var sub = (float)Math.Sin(2 * Math.PI * _subPhase);
            var input = (saw * .65f + square * .15f + sub * (weight / 100f * .65f)) * level;
            var cutoff = 80 + Math.Pow(tone / 100f, 2) * 7500 + lfo * 900;
            var alpha = (float)(1 - Math.Exp(-2 * Math.PI * Math.Clamp(cutoff, 40, 9000) / SampleRate));
            _filter += alpha * (input - _filter); var driven = (float)Math.Tanh(_filter * (1 + bite / 100f * 5));
            var sample = (short)Math.Clamp(driven * 0.45f * short.MaxValue, short.MinValue, short.MaxValue);
            output[frame * 2] = sample; output[frame * 2 + 1] = sample;
        }
    }
    public void Dispose()
    {
        if (_device != IntPtr.Zero)
        {
            LogDiagnostic($"Disposing device: {_device}");
            Native.waveOutReset(_device);
            foreach (var b in _buffers) { Native.waveOutUnprepareHeader(_device, b.HeaderPtr, Marshal.SizeOf<WaveHeader>()); b.Dispose(); }
            Native.waveOutClose(_device);
            _device = IntPtr.Zero;
        }
    }
    private static void Throw(uint result)
    {
        if (result == 0) return;
        try
        {
            var sb = new System.Text.StringBuilder(512);
            var r = Native.waveOutGetErrorText(result, sb, (uint)sb.Capacity);
            var msg = r == 0 ? sb.ToString() : $"Unknown error {result}";
            throw new InvalidOperationException($"waveOut error: {result} - {msg}");
        }
        catch
        {
            throw new InvalidOperationException($"waveOut error: {result}");
        }
    }

    private void LogDiagnostic(string message)
    {
        try
        {
            lock (_logLock)
            {
                var logs = Path.Combine(AppContext.BaseDirectory, "logs");
                Directory.CreateDirectory(logs);
                var path = Path.Combine(logs, "diagnostic.log");
                File.AppendAllText(path, DateTime.Now.ToString("o") + " " + message + Environment.NewLine, Encoding.UTF8);
            }
        }
        catch
        {
            // Swallow logging errors
        }
    }
    private sealed class Buffer : IDisposable
    {
        public short[] Samples { get; } private readonly GCHandle _data; private readonly GCHandle _header; public IntPtr HeaderPtr => _header.AddrOfPinnedObject();
        public Buffer(int frames) { Samples = new short[frames * 2]; _data = GCHandle.Alloc(Samples, GCHandleType.Pinned); var h = new WaveHeader { lpData = _data.AddrOfPinnedObject(), dwBufferLength = (uint)(Samples.Length * sizeof(short)) }; _header = GCHandle.Alloc(h, GCHandleType.Pinned); }
        // Samples is pinned and shared with winmm, so no header copy is required.
        // In particular, do not clear dwFlags here: waveOutPrepareHeader sets WHDR_PREPARED.
        public void Copy() { }
        public void Dispose() { if (_header.IsAllocated) _header.Free(); if (_data.IsAllocated) _data.Free(); }
    }
    [StructLayout(LayoutKind.Sequential)] private struct WaveFormat { public ushort wFormatTag, nChannels; public uint nSamplesPerSec, nAvgBytesPerSec; public ushort nBlockAlign, wBitsPerSample, cbSize; }
    [StructLayout(LayoutKind.Sequential)] private struct WaveHeader { public IntPtr lpData; public uint dwBufferLength, dwBytesRecorded; public IntPtr dwUser; public uint dwFlags, dwLoops; public IntPtr lpNext, reserved; }
    private delegate void WaveOutProc(IntPtr hwo, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2);
    private static class Native
    {
        [DllImport("winmm.dll")] public static extern uint waveOutOpen(out IntPtr h, int id, ref WaveFormat f, WaveOutProc cb, IntPtr i, uint flags);
        [DllImport("winmm.dll")] public static extern uint waveOutPrepareHeader(IntPtr h, IntPtr p, int s);
        [DllImport("winmm.dll")] public static extern uint waveOutUnprepareHeader(IntPtr h, IntPtr p, int s);
        [DllImport("winmm.dll")] public static extern uint waveOutWrite(IntPtr h, IntPtr p, int s);
        [DllImport("winmm.dll")] public static extern uint waveOutReset(IntPtr h);
        [DllImport("winmm.dll")] public static extern uint waveOutClose(IntPtr h);
        [DllImport("winmm.dll", CharSet = CharSet.Auto)] public static extern uint waveOutGetErrorText(uint err, System.Text.StringBuilder buf, uint size);
    }
}
