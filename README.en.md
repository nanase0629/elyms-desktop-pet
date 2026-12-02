# Elyms Desktop Pet

[简体中文](README.md) · English · [日本語](README.ja.md)

![Elyms waving from the desktop](docs/media/companion.webp)

Elyms Desktop Pet is a 2D Windows companion based on Elyms from *Neverness to Everness*. It supports real-time text chat and long-term memory, and Elyms can start conversations on her own. With a vision model, she can capture the window of an app you’ve approved and answer questions about what’s on screen. In chat, you can set one-time or recurring reminders and check the weather through MCP tools. Connect Codex to delegate tasks, check their progress, and retrieve the results. The project supports both local models and third-party model APIs.

## Spend a little time with her

![Three motions rendered by the pet: riding a swing, playing with a bubble and sitting on the taskbar](docs/media/interactions.webp)

- **Play on the desktop.** Drag Elyms to pick her up. Move the pointer side to side to push the swing. She can wander nearby, lean against the screen edge, or sit on the taskbar. Her size is adjustable.
- **Pick up a conversation.** Open chat or reply to her latest speech bubble. Long conversations are condensed for context. The companion journal keeps conversation snippets and unfinished topics. You can edit or delete preferences in her notes about you.
- **Ask her to take a look.** Choose which applications she may observe. Bring one to the foreground and ask about its window using an image-capable model. You can enable proactive observation or switch to quiet mode.
- **Set reminders and use tools.** Ask her to remind you to look into the distance every twenty minutes. Pause or delete it from the reminder panel. She can also call time, weather and configured MCP tools. An optional Codex integration lets her delegate a task, check its progress and fetch the result.

<img src="docs/media/quick-actions.png" alt="Six shortcuts beside the character" width="46%"> <img src="docs/media/reminders.png" alt="Sample one-off and recurring reminders in the reminder panel" width="46%">

Click Elyms to open the shortcuts on the left. The panel on the right shows how a reminder added through chat appears alongside recurring events.

## Run it on Windows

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

## Where your data goes

Settings, journal entries and profile notes live under `%LOCALAPPDATA%\ElymsFrame` for the current Windows user. Windows DPAPI protects the saved API key. Local mode runs model inference on your machine. In API mode, the selected provider receives the messages, context and approved images needed for a turn. Weather queries send the requested location to Open-Meteo. External MCP tools and Codex jobs use their configured services and workspace.

## Source and licensing

`src/` contains the C# desktop app, `assets/` the animation resources, `harness/` the dialogue and tool loop, and `local/` the local vision-model server. The original code and documentation text are MIT-licensed. The game and character designs belong to their respective rights holders. Character artwork and previews are covered separately in the notices. [MIT license](LICENSE) · [Artwork and third-party notices](NOTICE.md)
