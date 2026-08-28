# desq-pet MCP Server

桌宠 deskq 的 MCP（Model Context Protocol）Streamable HTTP 服务。把 MCP 工具调用翻译为 deskq Debug API（loopback）调用，供局域网中的 agent（如 Hermes，或任意 MCP client）双向交互：推送通知、播放动作、操作交互/物品、读取桌宠状态与记录。

## 架构

```
MCP client（如 Hermes / OpenClaw，局域网）
   │  POST http://<deskq-host>:12641/mcp
   │  Authorization: Bearer <hermes_token>
   ▼
server.py（Python，由 deskq 以子进程拉起并管理生命周期）
   │  HTTP loopback
   ▼
deskq Debug API（http://127.0.0.1:12580/api）
```

- deskq 启动时自动拉起本服务（`Core/McpSidecar.cs`），退出/崩溃时经 Job Object 回收
- 认证 token 复用 hermes_token，由 deskq 经环境变量注入（本进程不读 config.json）
- deskq 的 Debug API 必须启用（Debug 构建默认开；Release 需 config `debug_api_enabled: true`）

## 安装（一次性）

需要 Windows 侧 Python ≥ 3.10：

```powershell
python -m pip install --user mcp httpx
```

> 注意：`mcp` SDK 2.0 起高层 API 为 `mcp.server.mcpserver.MCPServer`（1.x 的 `mcp.server.fastmcp.FastMCP` 已移除），本服务按 2.0 API 编写。

## 配置

deskq `config.json`：

```json
{
  "mcp_enabled": true,
  "mcp_bind": "0.0.0.0",
  "mcp_port": 12641
}
```

- `mcp_enabled`：null 时默认开启
- `mcp_bind`：默认 `127.0.0.1`（仅本机）；局域网暴露用 `0.0.0.0` 或具体 IP（`+` 也会被当作 `0.0.0.0`）
- 局域网暴露后需在 Windows 防火墙放行 Python 入站（首次连接会弹窗）；本服务不依赖 HTTP.SYS，**不需要** netsh urlacl
- token 与 agent 推送 API 共用，托盘菜单「复制 MCP 连接信息」可复制地址 + token

## Agent 侧配置

```json
{
  "mcpServers": {
    "desq-pet": {
      "url": "http://<deskq-host>:12641/mcp",
      "headers": { "Authorization": "Bearer <token>" }
    }
  }
}
```

## 工具清单（16 个）

| 类别 | 工具 | 说明 |
|---|---|---|
| 推送 | `notify` | 气泡 + 可选表情/TTS，入推送记录（与推送接收端 `/notify` 同管线） |
| 表现 | `say` / `speak` / `show_expression` / `play_animation` | 气泡 / TTS / 心情图标 / 切动画 |
| 交互 | `start_interaction` / `cancel_interaction` | 读条行为开始/打断 |
| 经济 | `use_item` / `buy_item` | 使用食物 / 购买商品 |
| 信号 | `set_flag` | agent → Lua 脚本的布尔状态传递 |
| 读取 | `get_state` / `get_stats` / `list_capabilities` / `read_dialogue` / `read_pushlog` / `get_logs` | 状态总览 / 数值 / 能力清单（emotion/action/interaction/shop 动态枚举）/ 对话记录 / 推送记录 / 日志 |

## 手动运行（调试）

```powershell
$env:DESKQ_MCP_TOKEN = '...'   # 可选
python server.py
```

端点：`POST /mcp`（MCP Streamable HTTP，stateless + JSON 响应），`GET /health`（免认证探活）。

## 环境变量（deskq 注入，手动运行时可自行设置）

| 变量 | 默认 | 说明 |
|---|---|---|
| `DESKQ_MCP_BIND` | `127.0.0.1` | 监听地址；同时作为 `streamable_http_app(host=...)` 参数传入 SDK，避免局域网访问时触发 127.0.0.1-only 的 DNS rebinding 保护（421 Invalid Host） |
| `DESKQ_MCP_PORT` | `12641` | 监听端口 |
| `DESKQ_API_BASE` | `http://127.0.0.1:12580/api` | deskq Debug API 基地址 |
| `DESKQ_MCP_TOKEN` | 空 | Bearer token（空则跳过校验，仅限 loopback） |
