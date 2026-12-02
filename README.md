# 曳尔沐桌宠

简体中文 · [English](README.en.md) · [日本語](README.ja.md)

![曳尔沐向鉴定师挥手](docs/media/companion.webp)

本项目是一款以《异环》角色曳尔沐为原型的 Windows 2D 桌宠，支持实时文字对话、长期记忆和主动聊天。接入视觉模型后，桌宠可以捕捉已授权应用的窗口画面，根据屏幕内容回答问题。用户可以通过对话设置一次性或重复提醒、调用 MCP 工具查询天气，也可以在配置 Codex 后委派任务、查看进度和获取结果。桌宠支持本地模型和第三方模型 API。

🎬 [下载完整演示视频（MP4，1080p，1 分 38 秒）](https://github.com/nanase0629/elyms-desktop-pet/releases/download/desktop-pet-showcase/elyms-desktop-pet-showcase-1080p.mp4)

## 🧭 功能一览

| 功能 | 用法 |
| --- | --- |
| 💬 实时对话 | 在聊天窗口直接提问，也可以接着回复曳尔沐主动发来的消息。长对话会自动压缩上下文。 |
| 👁️ 屏幕识别 | 将允许观察的应用切到前台，点「看一眼」即可询问窗口中的内容。使用视觉模型时，也可以开启主动看屏。 |
| 📓 手记与用户画像 | 在「陪伴手记」回看对话和未完话题。在「关于你的笔记」查看偏好的来源，或手动修改、删除。 |
| ⏰ 定时提醒 | 在聊天中说「20 分钟后提醒我带相机」或「每 20 分钟提醒我休息一下眼睛」。创建后可在提醒面板暂停或删除。 |
| 🧰 MCP 工具 | 可以问「今天东莞天气怎么样？」或「东京现在几点？」。模型会结合对话决定何时调用工具，也可接入自选的 MCP 服务。 |
| 🤖 Codex 任务 | 配置 Codex 后，可以在聊天中委派任务，随后查询进度并取回结果。 |

## 🎬 功能演示

### 让曳尔沐读一张便签

演示窗口是一张伊波恩古董店的集合便签。允许观察这个窗口后，问「这张便签上约的是几点？」，本地视觉模型读出了 **20:00**。

![窗口识别演示：打开「看一眼」后，曳尔沐在气泡中答出便签上的集合时间 20:00](docs/media/window-vision.gif)

### 从一句聊天到一条偏好

这组界面截图依次展示聊天、陪伴手记和用户画像。聊天里提到「我平时逛店最喜欢拍招牌」，手记保留了当时的对话，在画像中点「查看依据」还能找到这句原话。

![记忆演示：聊天中提到喜欢拍招牌，手记保留对话，用户画像展示这条偏好与来源](docs/media/chat-memory.gif)

<details>
<summary>🎛️ 查看快捷菜单与提醒面板</summary>

点击角色可展开六个快捷按钮。提醒面板中的列表同时显示单次和重复提醒，并提供暂停和删除按钮。

<img src="docs/media/quick-actions.png" alt="角色旁的六个快捷按钮" width="46%"> <img src="docs/media/reminders.png" alt="提醒面板中的单次提醒、重复间隔和管理按钮" width="46%">

</details>

<details>
<summary>🎞️ 查看桌面互动动画</summary>

![三个实机动作并排播放：荡秋千、玩泡泡、坐任务栏](docs/media/interactions.webp)

用鼠标左右移动可以推秋千，也可以拖动角色调整位置。角色大小可在设置中调整。

</details>

## 🚀 在 Windows 上运行

准备 64 位 Windows、.NET Framework 4.8 或 4.8.1，以及带 npm 的 Node.js 24.9 或更高版本。下载仓库 ZIP 并解压，或克隆仓库，然后在项目根目录打开 PowerShell。

```powershell
.\build.ps1
.\dist\Elyms-Frame.exe
```

初次构建会从 npm 下载锁定版本的聊天依赖。只想先看角色和动作，可以运行 `.\build.ps1 -SkipHarnessInstall` 离线编译。点角色打开快捷菜单，从「更多功能」进入「模型设置」。也可以运行 `.\dist\Elyms-Frame.exe --setup` 直接打开设置。

**厂商 API**　选服务商，填写自己的接口地址、模型 ID 和密钥。支持 DeepSeek、OpenAI 兼容服务等。选用视觉模型时勾选图片支持。

**本地模型（可选）**　内置适配器使用 Qwen3-VL-2B-Instruct，需要 64 位 Python 3.10、兼容 CUDA 12.8 的 NVIDIA 驱动和足够显存。完成上面的构建后，在同一目录运行以下命令。最后一行会从 Hugging Face 下载数 GB 权重。

```powershell
py -3.10 -m venv .\dist\local-model\runtime
$py = '.\dist\local-model\runtime\Scripts\python.exe'
& $py -m pip install torch==2.7.1 torchvision==0.22.1 --index-url https://download.pytorch.org/whl/cu128
& $py -m pip install transformers==4.57.6 "accelerate>=1,<2" pillow
& $py -c "from huggingface_hub import snapshot_download; snapshot_download('Qwen/Qwen3-VL-2B-Instruct', local_dir='dist/local-model/qwen3-vl-2b')"
```

在「模型设置」选择「本地部署」。首次推理时，桌宠会启动本机的 `127.0.0.1:11441` 服务。切回厂商 API 可继续使用云端模型。

## 🔒 数据与隐私

配置、手记和画像保存在当前 Windows 用户的 `%LOCALAPPDATA%\ElymsFrame` 下。API 密钥由 Windows DPAPI 按当前用户加密。本地模式的模型推理在电脑上完成；API 模式会把本轮所需的消息、上下文及获准发送的图像交给所选服务商。天气查询会将查询地点发给 Open-Meteo。外部 MCP 和 Codex 任务使用各自配置的服务与工作目录。

## 📄 源码与授权

`src/` 是 C# 桌面应用，`assets/` 是角色动画资源，`harness/` 负责对话和工具调用，`local/` 提供本机视觉模型服务。原创代码与文档文字采用 MIT 许可。曳尔沐及《异环》相关角色设计的权利归原权利人，角色图像与演示图另列于素材说明。[MIT 许可证](LICENSE) · [素材与第三方说明](NOTICE.md)
