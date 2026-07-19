using System.Diagnostics;

namespace SenseVoiceHotkey;

internal static class Program
{
    private static NotifyIcon? _trayIcon;

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\SenseVoiceHotkeySingleton", out bool acquired);
        if (!acquired)
        {
            System.Windows.Forms.MessageBox.Show("SenseVoiceHotkey 已在运行中。\n请查看系统托盘图标。",
                "SenseVoice 热键听写", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        _trayIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "SenseVoice 热键听写 — Ctrl+Win",
            Visible = true,
            ContextMenuStrip = CreateMenu(),
        };

        var modelDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "models", "sensevoice");

        var ggufExe = Path.Combine(modelDir, "llama-funasr-sensevoice.exe");
        var ggufModel = Path.Combine(modelDir, "sensevoice-small-q8.gguf");

        if (!File.Exists(ggufExe) || !File.Exists(ggufModel))
        {
            System.Windows.Forms.MessageBox.Show(
                $"未找到 SenseVoice GGUF 模型文件:\n{modelDir}\n\n请先下载模型。",
                "缺少模型", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        try
        {
            KeyboardHook.Install();
        }
        catch (Exception ex)
        {
            System.Windows.Forms.MessageBox.Show($"键盘钩子安装失败:\n{ex.Message}",
                "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        PreloadSounds();

        KeyboardHook.ChordActivated += () =>
        {
            PlayStartSound();
            try { AudioCapture.Start(); } catch { }
        };

        KeyboardHook.ChordDeactivated += () =>
        {
            PlayStopSound();
            byte[]? wav = null;
            try { wav = AudioCapture.Stop(); }
            catch { }

            if (wav == null || wav.Length <= 4400)
            {
                KeyboardHook.MarkProcessingDone();
                return;
            }

            Task.Run(() =>
            {
                try
                {
                    string? text = Transcriber.Transcribe(wav);
                    if (!string.IsNullOrWhiteSpace(text))
                        TextInput.TypeText(text.Trim());
                }
                catch { }
                finally
                {
                    KeyboardHook.MarkProcessingDone();
                }
            });
        };

        Application.ApplicationExit += (_, _) =>
        {
            KeyboardHook.Uninstall();
            AudioCapture.Cleanup();
            _trayIcon?.Dispose();
        };

        Application.Run();
    }

    private static Icon CreateTrayIcon()
    {
        int size = 32;
        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(System.Drawing.Color.Transparent);

        string fontFamily = "Segoe Fluent Icons";
        using (var testFont = new Font(fontFamily, 1f))
        {
            if (!testFont.Name.Equals(fontFamily, StringComparison.OrdinalIgnoreCase))
                fontFamily = "Segoe MDL2 Assets";
        }

        using var font = new Font(fontFamily, 22f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(System.Drawing.Color.White);
        using var fmt = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };
        g.DrawString("\uE720", font, brush, new RectangleF(0, 0, size, size), fmt);

        var hIcon = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static string? _startWav;
    private static string? _stopWav;

    private static void PreloadSounds()
    {
        var dir = Path.GetDirectoryName(Environment.ProcessPath)!;
        var start = Path.Combine(dir, "start.wav");
        var stop = Path.Combine(dir, "stop.wav");
        if (File.Exists(start)) _startWav = start;
        if (File.Exists(stop)) _stopWav = stop;
    }

    private static void PlayStartSound()
    {
        PlayWav(_startWav);
    }

    private static void PlayStopSound()
    {
        PlayWav(_stopWav);
    }

    private static void PlayWav(string? path)
    {
        if (path == null) return;
        NativeMethods.PlaySound(null, IntPtr.Zero, 0); // stop current
        NativeMethods.PlaySound(path, IntPtr.Zero, NativeMethods.SND_ASYNC | NativeMethods.SND_FILENAME);
    }

    private static void ShowTip(string text, ToolTipIcon icon)
    {
        _trayIcon?.ShowBalloonTip(2000, "SenseVoice 热键听写", text, icon);
    }

    private static ContextMenuStrip CreateMenu()
    {
        var menu = new ContextMenuStrip();
        var readyItem = new ToolStripMenuItem("SenseVoice 热键听写 — 就绪");
        readyItem.Enabled = false;
        menu.Items.Add(readyItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("重置卡键", null, (_, _) => KeyboardHook.ResetStuckKeys());
        menu.Items.Add("重启", null, (_, _) =>
        {
            var exe = Environment.ProcessPath ?? Application.ExecutablePath;
            Application.Exit();
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => Application.Exit());
        return menu;
    }
}
