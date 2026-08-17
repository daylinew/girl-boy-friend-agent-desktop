# Girl / Boy Friend Agent Desktop

一个面向 Windows 的开源桌面陪伴 Agent。它支持透明桌宠、动作轮换、聊天气泡、OpenAI 兼容 LLM、天气查询、本地提醒、主动搭话，以及由社区维护的 PNG 角色包。

> 本仓库不包含作者的私人角色图片或 API 密钥。未安装角色包时，程序会显示代码生成的矢量占位角色。

## 功能

- 聊天框默认隐藏，单击桌宠显示或收起，回复直接显示为气泡
- 自定义“她的昵称”“我的昵称”和人物性格/角色定义
- 自定义本地聊天气泡轮播间隔（5–600 秒）
- 可配置 OpenAI 兼容接口、模型与 API 密钥
- DeepSeek 默认示例：`https://api.deepseek.com` + `deepseek-v4-flash`
- 天气工具：通过 Open-Meteo 查询实时天气和当日预报
- 提醒工具：可以说“20 分钟后提醒我喝水”，提醒会保存在本机
- 主动搭话：可设置 5–180 分钟的间隔
- 时间段动作：早安、午餐、伸展、下班、少加班和睡眠提醒
- JSON 角色包清单，支持社区提交新的动作 PNG

## 快速开始

启动后单击桌宠即可打开聊天框；发送消息期间不会显示额外的“思考中”占位气泡。拖动桌宠可以移动位置，滚轮可以缩放，右键菜单也能显示或隐藏聊天框。

### 构建

Windows 10/11 上打开 PowerShell：

```powershell
git clone https://github.com/daylinew/girl-boy-friend-agent-desktop.git
cd girl-boy-friend-agent-desktop
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

生成文件位于 `artifacts/FriendAgentDesktop.exe`。也可以用 Visual Studio 打开 `FriendAgentDesktop.csproj` 构建。

### 配置 LLM

1. 启动程序，右键桌宠并选择“AI 设置…”。
2. 填写 API 地址、模型和默认天气城市。
3. 设置“她的昵称”“我的昵称”和“人物性格与角色定义”。
4. 填写该 API 地址对应的密钥并保存。

密钥使用 Windows DPAPI 加密，只能由当前 Windows 用户解密。切换 API 地址时必须重新输入对应密钥，防止旧密钥被发送到另一个服务。也可在首次启动前临时设置 `FRIEND_AGENT_API_KEY` 环境变量；程序导入后会立即清除进程中的变量。

`config/agent.example.json` 仅作为配置字段参考，不会自动读取，也绝不能在其中添加密钥。

## 生成并安装动作 PNG

完整提示词见 [docs/ASSET_PROMPT.md](docs/ASSET_PROMPT.md)。角色包必须包含以下八个透明背景 PNG：

| 文件名 | 动作 |
|---|---|
| `idle.png` | 默认待机 |
| `morning.png` | 早安问候 |
| `cheer.png` | 举拳或竖拇指加油 |
| `lunch.png` | 提醒吃饭 |
| `stretch.png` | 喝水伸展 |
| `go-home.png` | 准备下班 |
| `overtime.png` | 假装生气、叉腰提醒少加班 |
| `sleepy.png` | 困倦、提醒早点睡 |

复制 `community-packs/_template/manifest.json` 到一个新目录，与八张 PNG 放在一起。测试方法：

```powershell
$env:FRIEND_AGENT_CHARACTER_PACK = "D:\path\to\your-pack\manifest.json"
.\artifacts\FriendAgentDesktop.exe
```

也可以把角色包放到程序旁边的 `character-pack/manifest.json`。

## 向社区提交角色包

1. 新建 `community-packs/<pack-id>/`。
2. 添加 `manifest.json` 和八张 PNG。
3. 确认图片由你创作、生成或获得了允许再分发的许可证。
4. 在清单中写明作者、版本和许可证。
5. 运行 `powershell -File .\scripts\audit-repository.ps1`。
6. 提交 Pull Request，并附上使用的生成提示词、生成工具和必要的授权说明。

详见 [CONTRIBUTING.md](CONTRIBUTING.md)。角色包路径只允许访问包目录内的 `.png` 文件，程序会拒绝缺失动作和目录穿越路径。

## 隐私与安全

- 不要把 API key、`.env`、`agent-settings.dat` 或其它凭据提交到仓库。
- 不要从私人桌面宠物目录直接执行 `git add -A`。
- 若密钥曾出现在聊天、截图或 Git 历史中，应立即在服务商控制台撤销并重新生成。
- 自定义 API 地址会接收你的对话和密钥；只使用你信任的 HTTPS 服务。
- 天气数据由 [Open-Meteo](https://open-meteo.com/) 提供。

## 开源协议

代码使用 [MIT License](LICENSE)。社区角色包可以使用兼容的开放许可证，并必须在各自的 `manifest.json` 中注明。
