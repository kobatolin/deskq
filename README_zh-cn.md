# deskq

![License](https://img.shields.io/badge/license-MIT-blue)
![Platform](https://img.shields.io/badge/platform-Windows-blue)
![.NET](https://img.shields.io/badge/.NET-10-blue)

[English](README.md)

一个 Windows 桌面宠物，使用 C# WinForms 编写，由 Lua 脚本驱动的状态机控制行为，并采用 PNG 序列帧动画。

它可以在桌面上待命，根据数值和时段自动切换状态，接入 OpenAI 兼容的 LLM 进行对话，通过 SAPI 或 Edge-TTS 朗读回复，并通过面向 agent 的推送 API（随 Hermes 开发，OpenClaw 等 agent 同样可用）或 MCP 接收本地 agent 的推送通知。

## Vibe Coding 说明

本项目采用 AI 辅助的 "vibe coding" 方式开发。需求、测试与验收由人类主导；项目**没有单元测试**，验收标准是构建 0 警告且 Debug API 冒烟测试通过。仓库内的 `PLAN.md`、`TODO.md` 和 `ISSUE.md` 保留了开发过程档案。

## 功能特性

- 透明分层 WinForms 窗口：可拖动、可置顶/取消置顶、系统托盘菜单，不抢夺输入焦点。
- 序列帧动画：RGBA PNG，文件名编码帧时长；按需加载、切换时释放。
- 数值系统：体力、饱食、水分、心情、好感度、等级、经验、金钱。
- Lua 脚本驱动状态机：每个 avatar pack 在 `action/<name>/plugin.lua` 中注册候选动作；评分、心情、台词与冷却均由插件控制。
- 交互行为：打工 / 休息 / 娱乐等读条行为，可打断，按经过时间比例结算奖励与惩罚。
- 商店与仓库：物品插件位于 `assets/item/<kind>/<id>/`（food / gift / tool）。
- LLM 对话：支持 OpenAI 兼容端点，两种 API 模式（`chat` 与 `responses`），JSON 回复，本地对话缓存，对话记录与推送记录窗口。
- TTS：本地 SAPI 引擎或在线 Edge-TTS 神经音色，按界面语言过滤音色列表，并支持 Lua TTS 文本过滤钩子。
- Lua 扩展框架：定时器、持久 KV、自定义 FSM、位置/屏幕/系统信息探测、菜单/动作/交互/物品注册。
- 国际化：内置 `zh-cn` 与 `en`，可通过输出目录下的 `lang/<code>.json` 补丁语言包扩展。
- 主题换肤：`themes/<name>/theme.css` + PNG 九宫格素材。
- Agent 推送 API：默认监听 `127.0.0.1:12640`；随 Hermes 开发，OpenClaw 等其他 agent 同样适用。
- MCP Streamable HTTP 侧载：默认监听 `127.0.0.1:12641`。
- Debug HTTP API：默认监听 `127.0.0.1:12580`，用于自动化测试与 agent 集成。

## 技术栈

- C# / WinForms / WPF（目标框架 .NET 10）
- Lua 运行时：[MoonSharp](https://www.moonsharp.org/)
- 持久化：`Microsoft.Data.Sqlite`（SQLite）
- TTS：`System.Speech`（SAPI）与 Edge-TTS 在线端点
- LLM：OpenAI 兼容端点（可配置 `base_url`、`model`、`api_key`）

## 第三方库

| 库 | 版本 | 用途 | 许可证 |
|---|---|---|---|
| MoonSharp | 2.0.0 | Lua 脚本运行时 | MIT |
| Microsoft.Data.Sqlite | 10.0.11 | SQLite 访问 | MIT |
| System.Speech | 10.0.11 | SAPI 语音合成 | MIT |
| `mcp`（Python，可选） | 2.x | MCP 侧载服务 | MIT |
| `httpx`（Python，可选） | latest | 侧载服务 HTTP 客户端 | BSD-like |

其余依赖均为 .NET 10 运行时或 Windows BCL。Edge-TTS 是微软在线服务，不以内嵌库形式存在。

## 运行环境

- Windows 10 / Windows 11
- .NET 10 SDK（仅构建需要）
- 可选：Python 3.10+ 用于 MCP 侧载（`pip install mcp httpx`）

## 构建与运行

```powershell
git clone https://github.com/kobatolin/deskq.git
cd deskq
dotnet build desq.csproj
dotnet run --project desq.csproj
```

单文件自包含发布：

```powershell
dotnet publish desq.csproj -r win-x64 -c Release --self-contained
```

可执行文件位于 `bin\Debug\net10.0-windows\desq.exe`（发布版在 `publish\` 目录）。

## 快速配置

发布包附带了一份干净的离线模板 `config.template.json`，与可执行文件在同一目录。将其复制/重命名为 `config.json` 即可使用安全的默认配置：

```json
{
  "base_url": "http://localhost:8642/v1",
  "model": "hermes-agent",
  "api_mode": "responses",
  "conversation": "desq",
  "api_key_enc": "",
  "tts_enabled": true,
  "tts_engine": "sapi",
  "ui_theme": "default",
  "ui_language": null,
  "avatar_pack": "Kitsune",
  "debug_api_enabled": false,
  "hermes_enabled": false,
  "mcp_enabled": false
}
```

- `api_key` 经 Windows DPAPI 加密后存为 `api_key_enc`，请勿直接写入明文 key。
- `api_mode` 可为 `chat`（无状态）或 `responses`（服务端维护会话，由 Hermes 提供）。
- `tts_engine` 可为 `sapi`（本地）或 `edge`（在线）。
- 所有联网监听功能（`debug_api_enabled`、`hermes_enabled`、`mcp_enabled`）默认均为 `false`，需要 Debug API、Agent 推送或 MCP 时再手动开启。

## 扩展

- **Avatar Pack**：在 `assets/avatar/<pack>/` 下放置 `avatar_rule.lua`、`action/`、`interaction/`、`expression/`。
- **动作 / 交互**：在对应目录下创建 `plugin.lua`，通过 `pet.*` API 注册候选动作或交互。
- **物品**：创建 `assets/item/<kind>/<id>/plugin.lua`，其中 `<kind>` 为 `food`、`gift` 或 `tool`。

完整插件 API 约定见 [LUA-API.md](LUA-API.md)。

## 文档索引

- [GUIDE.md](GUIDE.md)：项目目标与设计决策。
- [LUA-API.md](LUA-API.md)：Lua 插件 API 与事件契约。
- [DBGAPI.md](DBGAPI.md)：Debug HTTP 端点，用于自动化与冒烟测试。
- [AGENTS.md](AGENTS.md)：开发者工作流说明。
- [integrations/mcp/desq-pet/README.md](integrations/mcp/desq-pet/README.md)：MCP 侧载配置。

## 许可证

源代码采用 [MIT 许可证](LICENSE)。

默认 avatar pack "Kitsune" 的角色形象为作者原创人设，PNG 序列帧由该人设经 img2img AI 生成。仓库中的 item icon 用 txt2img AI 生成。
