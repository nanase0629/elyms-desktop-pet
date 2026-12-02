# Elyms Desktop Pet

[简体中文](README.md) · English · [日本語](README.ja.md)

![Elyms waving from the desktop](docs/media/companion.webp)

Elyms Desktop Pet is a 2D Windows companion based on Elyms from *Neverness to Everness*. It supports real-time text chat and long-term memory, and Elyms can start conversations on her own. With a vision model, she can capture the window of an app you’ve approved and answer questions about what’s on screen. In chat, you can set one-time or recurring reminders and check the weather through MCP tools. Connect Codex to delegate tasks, check their progress, and retrieve the results. The project supports both local models and third-party model APIs.

🎬 [Download the full demo video (MP4, 1080p, 1 min 38 sec)](https://github.com/nanase0629/elyms-desktop-pet/releases/download/desktop-pet-showcase/elyms-desktop-pet-showcase-1080p.mp4) · On-screen text is in Simplified Chinese.

## 🧭 Features

| Feature | How to use it |
| --- | --- |
| 💬 Real-time chat | Ask a question or reply to a message Elyms started. Long conversations are summarized to keep the context manageable. |
| 👁️ Window capture | Bring an approved app to the foreground and choose **看一眼** (Take a look) to ask about its contents. A vision model also supports optional proactive observation. |
| 📓 Journal and profile | Revisit conversations and unfinished topics in the companion journal. In the profile, you can check where a preference came from, edit it, or delete it. |
| ⏰ Reminders | Ask “Remind me to bring my camera in 20 minutes” or “Remind me to rest my eyes every 20 minutes.” Pause or delete either reminder from the panel. |
| 🧰 MCP tools | Ask “What’s the weather in Dongguan today?” or “What time is it in Tokyo?” The model uses the conversation to decide when to call a tool. You can also connect your own MCP servers. |
| 🤖 Codex tasks | Once Codex is connected, delegate a task in chat, check its progress, and retrieve the result. |

## 🎬 Feature demos

### Reading a note from an approved window

The demo window shows a note about meeting at the antique shop. Asked what time the note gives, the local vision model reads **20:00** and displays it in Elyms’s speech bubble.

![Window capture demo showing Elyms reading the meeting time and replying 20:00](docs/media/window-vision.gif)

### From a conversation to a saved preference

These screenshots follow one remark through chat, the journal, and the user profile. The player mentions liking to photograph shop signs. The journal keeps the exchange, and **查看依据** (View source) in the profile reveals the remark behind the saved preference.

![Chat, journal, and profile screens showing a preference for photographing shop signs and the message it came from](docs/media/chat-memory.gif)

<details>
<summary>🎛️ Quick actions and the reminder panel</summary>

Click Elyms to open six shortcuts. The reminder panel lists both one-time and recurring reminders, with controls to pause or delete each one.

<img src="docs/media/quick-actions.png" alt="Six shortcuts beside Elyms" width="46%"> <img src="docs/media/reminders.png" alt="One-time and recurring reminders with pause and delete controls" width="46%">

</details>

<details>
<summary>🎞️ Desktop interactions in motion</summary>

![Three desktop animations showing Elyms riding a swing, playing with a bubble, and sitting on the taskbar](docs/media/interactions.webp)

Move the pointer side to side to push the swing, or drag Elyms to reposition her. You can adjust her size in settings.

</details>

## 🚀 Run it on Windows

The app interface and character dialogue are primarily in Simplified Chinese.

Use 64-bit Windows with .NET Framework 4.8 or 4.8.1 and Node.js 24.9 or later with npm. Clone the repository or extract its ZIP, then open PowerShell in the project root.

```powershell
.\build.ps1
.\dist\Elyms-Frame.exe
```

The first build installs the locked chat dependencies from npm. For an offline graphics-only build, run `.\build.ps1 -SkipHarnessInstall`. Click Elyms and choose **更多功能 → 模型设置** (More → Model settings), or open settings directly with `.\dist\Elyms-Frame.exe --setup`.

**Provider API.** Choose a provider and enter your own endpoint, model ID and key. DeepSeek and OpenAI-compatible endpoints are among the options. Enable image support if the selected model accepts images.

**Optional local inference.** The included adapter runs Qwen3-VL-2B-Instruct. It requires 64-bit Python 3.10, an NVIDIA GPU with sufficient VRAM and a driver compatible with CUDA 12.8. After building the app, run these commands in the same directory. The final command downloads several GB of model weights from Hugging Face.

```powershell
py -3.10 -m venv .\dist\local-model\runtime
$py = '.\dist\local-model\runtime\Scripts\python.exe'
& $py -m pip install torch==2.7.1 torchvision==0.22.1 --index-url https://download.pytorch.org/whl/cu128
& $py -m pip install transformers==4.57.6 "accelerate>=1,<2" pillow
& $py -c "from huggingface_hub import snapshot_download; snapshot_download('Qwen/Qwen3-VL-2B-Instruct', local_dir='dist/local-model/qwen3-vl-2b')"
```

Select **本地部署** (local mode) in model settings. The first inference request starts the service on `127.0.0.1:11441`. You can switch back to the provider API in the same panel.

## 🔒 Data and privacy

Settings, journal entries and profile notes live under `%LOCALAPPDATA%\ElymsFrame` for the current Windows user. Windows DPAPI protects the saved API key. Local mode runs model inference on your machine. In API mode, the selected provider receives the messages, context and approved images needed for a turn. Weather queries send the requested location to Open-Meteo. External MCP tools and Codex jobs use their configured services and workspace.

## 📄 Source and licensing

`src/` contains the C# desktop app, `assets/` the animation resources, `harness/` the dialogue and tool loop, and `local/` the local vision-model server. The original code and documentation text are MIT-licensed. The game and character designs belong to their respective rights holders. Character artwork and previews are covered separately in the notices. [MIT license](LICENSE) · [Artwork and third-party notices](NOTICE.md)
