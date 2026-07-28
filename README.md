# SenseVoice 热键听写

一键语音转文字工具。按住 **Ctrl+Win** 录音，松开后自动转写并输入当前文本框。

基于 SenseVoiceSmall GGUF 模型，纯本地离线运行，无需联网。

## 功能特点

- **热键触发** — 按住 Ctrl+Win 开始录音，松开即转写
- **本地离线** — 不依赖任何网络服务，数据不出本机
- **低延迟** — GGUF q8 量化，3 秒语音约 0.67 秒完成转写（CPU）
- **无运行时依赖** — Self-Contained 单文件 exe，无需安装 .NET
- **自动输入** — 转写结果直接 SendInput 到当前光标位置

## 系统要求

| 项目 | 要求 |
|------|------|
| 操作系统 | Windows 10 或 Windows 11（64 位） |
| CPU | 支持 AVX2（大部分 Intel/AMD 处理器） |
| 内存 | 建议 4 GB 以上 |
| 硬盘 | 约 300 MB 可用空间 |
| 运行时 | 无需预装 .NET（Self-Contained） |

不支持 Windows 7 / 8 / 32 位 / Linux / macOS。

## 下载

前往 [Releases 页面](https://github.com/2356384519/-SenseVoiceSmall-GGUF/releases) 下载最新版 `SenseVoiceHotkey-v1.0.zip`。

## 使用方法

1. 下载 `SenseVoiceHotkey-v1.0.zip`
2. 解压到任意目录（建议英文路径）
3. 双击运行 `SenseVoiceHotkey.exe`
4. 系统托盘出现麦克风图标后，按住 **Ctrl+Win** 开始录音
5. 松开按键，自动转写并输入当前文本框

> 首次运行可能被 Windows Defender / Smartscreen 拦截，点击"仍要运行"即可。程序使用全局键盘钩子，属于正常行为。

## 从源码构建

### 前提条件

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 或更高版本
- Visual Studio 2022+（或 VS Code + C# 扩展）

### 构建步骤

```bash
git clone https://github.com/2356384519/-SenseVoiceSmall-GGUF.git
cd SenseVoiceSmall-GGUF/HotkeyDictation
dotnet publish -c Release -o publish
```

构建产物在 `publish/` 目录。运行前需在同目录放置：

| 文件 | 说明 | 下载 |
|------|------|------|
| `llama-funasr-sensevoice.exe` | GGUF 推理引擎 | [Releases](https://github.com/2356384519/-SenseVoiceSmall-GGUF/releases) |
| `sensevoice-small-q8.gguf` | 语音模型（248 MB） | [HuggingFace](https://huggingface.co/FunAudioLLM/SenseVoiceSmall/resolve/main/model.pt) |
| `fsmn-vad.gguf` | VAD 模型（1.7 MB） | [HuggingFace](https://huggingface.co/FunAudioLLM/SenseVoiceSmall/resolve/main/model.pt) |
| `start.wav` / `stop.wav` | 提示音 | 可自行替换 |

## 项目结构

```
SenseVoiceHotkey/
├── SenseVoiceHotkey.exe        主程序（Self-Contained）
├── llama-funasr-sensevoice.exe GGUF 推理引擎
├── sensevoice-small-q8.gguf   语音模型
├── fsmn-vad.gguf              语音活动检测模型
├── start.wav                  开始录音提示音
└── stop.wav                   停止录音提示音
```

源码目录：

```
HotkeyDictation/
├── Program.cs          入口、托盘菜单、热键事件
├── KeyboardHook.cs     全局键盘钩子（Ctrl+Win 检测）
├── AudioCapture.cs     waveIn API 录音
├── Transcriber.cs      调用 GGUF 引擎转写
├── TextInput.cs        SendInput 逐字符输出
├── NativeMethods.cs    P/Invoke 声明
└── HotkeyDictation.csproj  项目文件
```

## 常见问题

### 杀毒软件报警

`SenseVoiceHotkey.exe` 使用全局键盘钩子（`SetWindowsHookEx`），部分杀毒软件会误报。这是正常行为，程序不会记录或上传任何按键信息。可以在杀毒软件中添加到排除列表。

### 松手后没有文字输入

1. 检查托盘图标是否正常运行
2. 尝试右键托盘菜单 → "重置卡键"
3. 检查麦克风权限是否开启
4. 查看 Windows 音量设置中麦克风是否静音

### 如何更换提示音

将 `start.wav` 和 `stop.wav` 替换为同名的 WAV 文件（16-bit PCM，任意采样率），放在 exe 同级目录即可。

## License

MPL-2.0
