# 曳尔沐桌宠

简体中文 · [English](README.en.md) · [日本語](README.ja.md)

![曳尔沐向鉴定师挥手](docs/media/companion.webp)

本项目是一款以《异环》角色曳尔沐为原型的 Windows 2D 桌宠，支持实时文字对话、长期记忆和主动聊天。接入视觉模型后，桌宠可以捕捉已授权应用的窗口画面，根据屏幕内容回答问题。用户可以通过对话设置一次性或重复提醒、调用 MCP 工具查询天气，也可以在配置 Codex 后委派任务、查看进度和获取结果。桌宠支持本地模型和第三方模型 API。

## 先陪她玩一会儿

![实机渲染的三个动作并排播放：荡秋千、玩泡泡、坐任务栏](docs/media/interactions.webp)

- **桌面互动**　拖动可以拎起她，左右移动鼠标可以推秋千。她还会在桌面小范围走动、靠着屏幕边缘休息。角色大小可以自行调整。
- **聊天与记忆**　主动打开聊天，或直接接她刚刚在气泡里说的话。长对话会压缩成上下文。陪伴手记能翻看聊天片段和未完话题，「关于你的笔记」可以修订或删除她记下的偏好。
- **看一眼**　选好允许观察的应用，切到其中一个窗口，再让她看看。使用支持图片的模型时，她可以结合窗口内容回答；也可以开启主动看屏或让她安静一会儿。
- **提醒与工具**　试着对她说「每二十分钟提醒我看看远处」。提醒面板可以暂停或删除事项。她也能调用时间、天气和自选的 MCP 工具；配置好 Codex 后，还可以委派任务、查进度和取结果。

<img src="docs/media/quick-actions.png" alt="点角色后展开六个快捷按钮" width="46%"> <img src="docs/media/reminders.png" alt="定时提醒列表，含一次性与重复提醒" width="46%">

左图是点击角色后的快捷菜单，右图是演示用的提醒列表。可以在聊天时添加事项，也可以从桌宠旁边直接打开面板。

## 在 Windows 上运行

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

## 数据会去哪里

配置、手记和画像保存在当前 Windows 用户的 `%LOCALAPPDATA%\ElymsFrame` 下。API 密钥由 Windows DPAPI 按当前用户加密。本地模式的模型推理在电脑上完成；API 模式会把本轮所需的消息、上下文及获准发送的图像交给所选服务商。天气查询会将查询地点发给 Open-Meteo。外部 MCP 和 Codex 任务使用各自配置的服务与工作目录。

## 源码与授权

`src/` 是 C# 桌面应用，`assets/` 是角色动画资源，`harness/` 负责对话和工具调用，`local/` 提供本机视觉模型服务。原创代码与文档文字采用 MIT 许可。曳尔沐及《异环》相关角色设计的权利归原权利人，角色图像与演示图另列于素材说明。[MIT 许可证](LICENSE) · [素材与第三方说明](NOTICE.md)
