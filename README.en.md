# Elyms Desktop Pet

[简体中文](README.md) · English · [日本語](README.ja.md)

![Elyms waving from the desktop](docs/media/companion.webp)

Elyms Desktop Pet is a 2D Windows companion based on Elyms from *Neverness to Everness*. It supports real-time text chat and long-term memory, and Elyms can start conversations on her own. With a vision model, she can capture the window of an app you’ve approved and answer questions about what’s on screen. In chat, you can set one-time or recurring reminders and check the weather through MCP tools. Connect Codex to delegate tasks, check their progress, and retrieve the results. The project supports both local models and third-party model APIs.

🎬 [Download the full demo video (MP4, 1080p, 1 min 38 sec)](https://github.com/nanase0629/elyms-desktop-pet/releases/download/desktop-pet-showcase/elyms-desktop-pet-showcase-1080p.mp4) · On-screen text is in Simplified Chinese.

## 📥 Download for Windows

**[Download v5.18.0 for Windows x64 (ZIP)](https://github.com/nanase0629/elyms-desktop-pet/releases/download/v5.18.0/Elyms-Desktop-Pet-5.18.0-Windows-x64.zip)**

Right-click the ZIP, choose **Extract All**, then double-click **Elyms-Frame.exe** in the extracted folder. The package runs on 64-bit Windows 10/11 with .NET Framework 4.8 or 4.8.1 and includes Node.js and the chat dependencies.

Click Elyms to open her shortcuts. Keyboard and mouse reactions and calendar animations work immediately. For AI chat, choose **更多功能 → 模型与工具 → 模型设置** and enter your own provider details, or install the optional local model described below. The interface and dialogue are primarily in Simplified Chinese.

### Conversation memory in v5.18.0

Elyms keeps recent exchanges in order, so a follow-up like “expand on that example” has a clear reference. She summarizes older conversations and keeps searchable excerpts on your PC, with your words and her replies attributed separately. You can pick up a conversation after a restart and delete an exchange from the companion journal.

### Private WeChat chat

Open **更多功能 → 聊天与陪伴 → 微信私聊** and scan the QR code with your own WeChat account. While the PC and pet are online, ClawBot relays your text to the desktop chat and sends back its reply and tool results. Both share the same model, conversation, journal and enabled tools. For example, set a water reminder from your phone and ask about it on your desktop. You can also ask about an active desktop selection or send “帮我看一眼电脑屏幕” to inspect an authorized foreground window with a vision model. Window and folder pickers open on the PC. The pet reconnects after a restart. You can unlink it in the same panel.

### WeChat group and Moments drafts

Open **聊天与陪伴 → 微信草稿** to draft a group reply, a Moments post or a comment. Paste the message you want Elyms to respond to, or leave the topic empty for an original post. Edit the draft and choose **复制并打开微信**. In WeChat, select the character’s account and the intended conversation or post, then paste and send. Drafting uses the selected material and Elyms’s persona and works independently of ClawBot pairing.

### New in v5.13.0

- **Keyboard and mouse reactions.** Enable 键鼠同步 under 外观与位置. Elyms types, clicks and scrolls along with you. Her eyes follow a nearby pointer and her head turns gently when it moves farther away.
- **Fons shop.** Click the shopping bag to preview interface skins, character actions and bundles. Unlocks can be used individually, and previously purchased items count toward the bundle price.
- **Calendar and Christmas set.** Add birthdays, anniversaries and other dates with yearly Gregorian or Chinese lunar recurrence. The calendar includes eight occasion animations. The Christmas set adds wrapping the lights, lighting the tree together and a two-frame photo saved to the journal.

<img src="docs/media/keyboard-gaze.gif" alt="Keyboard, mouse and gaze reactions" width="34%"> <img src="docs/media/fons-shop.png" alt="A Fons shop bundle showing previews and credit for an owned item" width="62%">

## 🧭 Features

| Feature | How to use it |
| --- | --- |
| 💬 Real-time chat | Ask a question or reply to a message Elyms started. Long conversations are summarized to keep the context manageable. |
| 👁️ Window capture | Bring an approved app to the foreground and choose **看一眼** (Take a look) to ask about its contents. A vision model also supports optional proactive observation. |
| 📓 Journal and profile | Revisit conversations and unfinished topics in the companion journal. In the profile, you can check where a preference came from, edit it, or delete it. |
| ⏰ Reminders | Ask “Remind me to bring my camera in 20 minutes” or “Remind me to rest my eyes every 20 minutes.” Pause or delete either reminder from the panel. |
| 🧰 MCP tools | Ask “What’s the weather in Dongguan today?” or “What time is it in Tokyo?” The model uses the conversation to decide when to call a tool. You can also connect your own MCP servers. |
| 🤖 Codex tasks | Once Codex is connected, delegate a task in chat, check its progress, and retrieve the result. |

### Follow-ups, region chat, and feedback

- **Follow up on plans.** Mention a plan, postpone it, or say it is done in chat. Once the agreed time arrives, Elyms can ask once when the conversation allows. Review or remove plans under **陪伴手记 → 约定与跟进**.
- **Discuss a region.** Press `Ctrl+Shift+F8` in an approved window, drag over the preview, then ask follow-up questions about the same snapshot. You can also use **更多功能 → 屏幕观察 → 框选对话**. Only the crop goes to the selected vision model. Clear it or close chat to end the session.
- **Rate a message.** Right-click a proactive message or use the companion menu for the latest one. Mark the tone as fitting, ask to hear less about its topic, or pause unsolicited chat for 30 minutes. Scheduled reminders still run.

### Fons and optional commissions

With automatic screen observation enabled, the configured vision model checks the contents of approved foreground windows. Two matching observations confirm time spent studying, working, creating or planning. Every five accumulated minutes earn 10 local Fons. Leftover time carries over. Switching windows, locking the screen or going idle breaks the interval.

Open **更多功能 → 聊天与陪伴 → 伊波恩的小金库** for the balance, today's activity breakdown and the pause control. Elyms can propose an optional commission based on a confirmed activity. Accept it and spend another 15 minutes in its category to earn 30 bonus Fons. The wallet stores totals and activity categories locally and is separate from the game account.

## 🎬 Feature demos

### Reading a note from an approved window

The demo window shows a note about meeting at the antique shop. Asked what time the note gives, the local vision model reads **20:00** and displays it in Elyms’s speech bubble.

![Window capture demo showing Elyms reading the meeting time and replying 20:00](docs/media/window-vision.gif)

### From a conversation to a saved preference

These screenshots follow one remark through chat, the journal, and the user profile. The player mentions liking to photograph shop signs. The journal keeps the exchange, and **查看依据** (View source) in the profile reveals the remark behind the saved preference.

![Chat, journal, and profile screens showing a preference for photographing shop signs and the message it came from](docs/media/chat-memory.gif)

<details>
<summary>🎛️ Quick actions and the reminder panel</summary>

Click Elyms to open nine default shortcuts. The wallet button opens the Fons wallet directly. Use **＋** to find menu commands, add or remove buttons, and save their order for the next launch. The reminder panel lists both one-time and recurring reminders, with controls to pause or delete each one.

<img src="docs/media/quick-actions.png" alt="Elyms’s shortcut panel with wallet and customization buttons" width="46%"> <img src="docs/media/reminders.png" alt="One-time and recurring reminders with pause and delete controls" width="46%">

</details>

<details>
<summary>🎞️ Desktop interactions in motion</summary>

![Three desktop animations showing Elyms riding a swing, playing with a bubble, and sitting on the taskbar](docs/media/interactions.webp)

Move the pointer side to side to push the swing, or drag Elyms to reposition her. You can adjust her size in settings.

</details>

## 🛠️ Build from source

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
