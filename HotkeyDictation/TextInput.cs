using System.Runtime.InteropServices;

namespace SenseVoiceHotkey;

internal static class TextInput
{
    private const int ChunkChars = 50;

    public static void TypeText(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        var clean = text.Replace("\r", "").Replace("\n", " ");

        for (int offset = 0; offset < clean.Length; offset += ChunkChars)
        {
            int len = Math.Min(ChunkChars, clean.Length - offset);
            var span = clean.AsSpan(offset, len);

            var inputs = new NativeMethods.INPUT[span.Length * 2];
            for (int i = 0; i < span.Length; i++)
            {
                inputs[i * 2] = MakeKey(span[i], up: false);
                inputs[i * 2 + 1] = MakeKey(span[i], up: true);
            }

            NativeMethods.SendInput((uint)inputs.Length, inputs, NativeMethods.INPUT.Size);

            if (offset + ChunkChars < clean.Length)
                Thread.Sleep(5);
        }
    }

    private static NativeMethods.INPUT MakeKey(char c, bool up)
    {
        uint flags = NativeMethods.KEYEVENTF_UNICODE;
        if (up) flags |= NativeMethods.KEYEVENTF_KEYUP;

        return new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.InputUnion
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wScan = c,
                    dwFlags = flags,
                    dwExtraInfo = NativeMethods.OurTag,
                }
            }
        };
    }
}
