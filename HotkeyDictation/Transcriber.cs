using System.Diagnostics;

namespace SenseVoiceHotkey;

internal static class Transcriber
{
    private static readonly string ExeDir = Path.GetDirectoryName(Environment.ProcessPath)!;

    private static readonly string GgufExe = Path.Combine(ExeDir, "llama-funasr-sensevoice.exe");
    private static readonly string GgufModel = Path.Combine(ExeDir, "sensevoice-small-q8.gguf");
    private static readonly string GgufVad = Path.Combine(ExeDir, "fsmn-vad.gguf");

    public static string? Transcribe(byte[] wavData)
    {
        if (!File.Exists(GgufExe))
            throw new FileNotFoundException($"GGUF 二进制不存在: {GgufExe}");
        if (!File.Exists(GgufModel))
            throw new FileNotFoundException($"GGUF 模型不存在: {GgufModel}");
        if (!File.Exists(GgufVad))
            throw new FileNotFoundException($"VAD 模型不存在: {GgufVad}");

        string tempFile = Path.Combine(Path.GetTempPath(), $"sv_{Guid.NewGuid():N}.wav");
        try
        {
            File.WriteAllBytes(tempFile, wavData);

            var psi = new ProcessStartInfo(GgufExe, $"-m \"{GgufModel}\" --vad \"{GgufVad}\" -a \"{tempFile}\"")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };

            using var proc = Process.Start(psi);
            if (proc == null) return null;

            string stdout = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();

            return stdout.Split('\n')[0].Trim();
        }
        finally
        {
            try { File.Delete(tempFile); }
            catch { }
        }
    }
}
