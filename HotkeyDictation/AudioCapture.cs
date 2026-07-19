using System.Runtime.InteropServices;

namespace SenseVoiceHotkey;

internal static class AudioCapture
{
    private const int SampleRate = 16000;
    private const ushort BitsPerSample = 16;
    private const ushort Channels = 1;
    private const int BufferCount = 4;
    private const int BufferSize = 8192;

    private static readonly NativeMethods.WaveInCallback _callback = WaveInProc;
    private static IntPtr _hWaveIn = IntPtr.Zero;
    private static MemoryStream? _audioData;
    private static readonly object _lock = new();
    private static volatile bool _running;
    private static IntPtr[]? _buffers;
    private static IntPtr[]? _hdrs;

    public static void Start()
    {
        lock (_lock)
        {
            if (_running) return;
            _audioData = new MemoryStream();
            _running = true;
        }

        var fmt = new NativeMethods.WAVEFORMATEX
        {
            wFormatTag = NativeMethods.WAVE_FORMAT_PCM,
            nChannels = Channels,
            nSamplesPerSec = SampleRate,
            wBitsPerSample = BitsPerSample,
            nBlockAlign = (ushort)(Channels * BitsPerSample / 8),
            nAvgBytesPerSec = (uint)(SampleRate * Channels * BitsPerSample / 8),
            cbSize = 0
        };

        uint result = NativeMethods.waveInOpen(
            out _hWaveIn,
            NativeMethods.WAVE_MAPPER,
            ref fmt,
            _callback,
            IntPtr.Zero,
            NativeMethods.CALLBACK_FUNCTION);

        if (result != 0)
            throw new InvalidOperationException($"waveInOpen 失败: {result}");

        try
        {
            _buffers = new IntPtr[BufferCount];
            _hdrs = new IntPtr[BufferCount];

            for (int i = 0; i < BufferCount; i++)
            {
                _buffers[i] = Marshal.AllocHGlobal(BufferSize);
                var hdr = new NativeMethods.WAVEHDR
                {
                    lpData = _buffers[i],
                    dwBufferLength = BufferSize,
                    dwBytesRecorded = 0,
                    dwUser = IntPtr.Zero,
                    dwFlags = 0,
                    dwLoops = 0,
                    lpNext = IntPtr.Zero,
                    reserved = IntPtr.Zero
                };

                int hdrSize = Marshal.SizeOf<NativeMethods.WAVEHDR>();
                _hdrs[i] = Marshal.AllocHGlobal(hdrSize);
                Marshal.StructureToPtr(hdr, _hdrs[i], false);

                result = NativeMethods.waveInPrepareHeader(_hWaveIn, _hdrs[i], hdrSize);
                if (result != 0) throw new InvalidOperationException($"waveInPrepareHeader 失败: {result}");

                result = NativeMethods.waveInAddBuffer(_hWaveIn, _hdrs[i], hdrSize);
                if (result != 0) throw new InvalidOperationException($"waveInAddBuffer 失败: {result}");
            }

            result = NativeMethods.waveInStart(_hWaveIn);
            if (result != 0) throw new InvalidOperationException($"waveInStart 失败: {result}");
        }
        catch
        {
            Cleanup();
            throw;
        }
    }

    public static byte[]? Stop()
    {
        lock (_lock)
        {
            if (!_running) return null;
            _running = false;
        }

        NativeMethods.waveInStop(_hWaveIn);
        NativeMethods.waveInReset(_hWaveIn);

        for (int i = 0; i < BufferCount; i++)
        {
            if (_hdrs != null && _hdrs[i] != IntPtr.Zero)
            {
                NativeMethods.waveInUnprepareHeader(_hWaveIn, _hdrs[i], Marshal.SizeOf<NativeMethods.WAVEHDR>());
                Marshal.FreeHGlobal(_hdrs[i]);
                _hdrs[i] = IntPtr.Zero;
            }
            if (_buffers != null && _buffers[i] != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffers[i]);
                _buffers[i] = IntPtr.Zero;
            }
        }

        NativeMethods.waveInClose(_hWaveIn);
        _hWaveIn = IntPtr.Zero;

        byte[]? result = null;
        lock (_lock)
        {
            if (_audioData != null && _audioData.Length > 0)
            {
                result = CreateWavFile(_audioData);
            }
            _audioData?.Dispose();
            _audioData = null;
        }
        return result;
    }

    public static void Cleanup()
    {
        try
        {
            if (_hWaveIn != IntPtr.Zero)
            {
                NativeMethods.waveInStop(_hWaveIn);
                NativeMethods.waveInReset(_hWaveIn);
                for (int i = 0; i < BufferCount; i++)
                {
                    if (_hdrs != null && _hdrs[i] != IntPtr.Zero)
                    {
                        NativeMethods.waveInUnprepareHeader(_hWaveIn, _hdrs[i], Marshal.SizeOf<NativeMethods.WAVEHDR>());
                        Marshal.FreeHGlobal(_hdrs[i]);
                    }
                    if (_buffers != null && _buffers[i] != IntPtr.Zero)
                        Marshal.FreeHGlobal(_buffers[i]);
                }
                NativeMethods.waveInClose(_hWaveIn);
                _hWaveIn = IntPtr.Zero;
            }
        }
        catch { }

        lock (_lock)
        {
            _running = false;
            _audioData?.Dispose();
            _audioData = null;
        }
    }

    private static void WaveInProc(IntPtr hwi, uint uMsg, IntPtr dwInstance, IntPtr dwParam1, IntPtr dwParam2)
    {
        if (uMsg != NativeMethods.WIM_DATA) return;

        if (!_running) return;

        var hdr = Marshal.PtrToStructure<NativeMethods.WAVEHDR>(dwParam1);

        if (hdr.dwBytesRecorded > 0)
        {
            byte[] buf = new byte[hdr.dwBytesRecorded];
            Marshal.Copy(hdr.lpData, buf, 0, (int)hdr.dwBytesRecorded);

            lock (_lock)
            {
                _audioData?.Write(buf, 0, (int)hdr.dwBytesRecorded);
            }
        }

        NativeMethods.waveInAddBuffer(hwi, dwParam1, Marshal.SizeOf<NativeMethods.WAVEHDR>());
    }

    private static byte[] CreateWavFile(MemoryStream rawPcm)
    {
        byte[] samples = rawPcm.ToArray();
        int dataSize = samples.Length;

        var wav = new MemoryStream(44 + dataSize);
        var bw = new BinaryWriter(wav);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataSize);
        bw.Write("WAVE"u8);

        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write(Channels);
        bw.Write(SampleRate);
        bw.Write(SampleRate * Channels * BitsPerSample / 8);
        bw.Write((short)(Channels * BitsPerSample / 8));
        bw.Write(BitsPerSample);

        bw.Write("data"u8);
        bw.Write(dataSize);
        bw.Write(samples);

        bw.Flush();
        return wav.ToArray();
    }
}
