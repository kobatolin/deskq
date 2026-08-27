# deskq-notify

> **注意**：若你的 agent（如 Hermes）支持 MCP client（推荐），请改用标准 MCP 服务 `integrations/mcp/desq-pet/`（双向：可读桌宠状态、可操作动作/交互）。本 skill 仍适用于 cron/脚本等哑客户端的纯推送场景。

让 agent（例如 Hermes 或 OpenClaw）把需要通知你的消息推送到桌宠（desq）。桌宠会弹出气泡、显示表情、朗读文字，并触发 Lua 事件 `hermes`。

## 版本协商

本 skill 应该定期或在推送前调用 `/health` 获取服务端版本：

```bash
curl -s http://<desq-host>:12640/health
```

返回：

```json
{
  "ok": true,
  "service": "desq-hermes",
  "version": "1.0.0.0",
  "protocol_version": 1,
  "auth_required": true,
  "max_text_length": 200
}
```

如果 `version` 或 `protocol_version` 与本 skill 保存的期望值不一致，请求 `/manifest` 拉取最新清单并更新本地缓存：

```bash
curl -s http://<desq-host>:12640/manifest -H "X-Deskq-Token: <token>"
```

`/manifest` 返回：

```json
{
  "version": "1.0.0.0",
  "protocol_version": 1,
  "max_text_length": 200,
  "emotions": ["joy", "love", "happiness", ...],
  "actions": ["action/standing", "action/sitting", ...],
  "interactions": { "休息": [...], "打工": [...], "娱乐": [...] }
}
```

**注意**：服务端会按 `max_text_length` 自动截断超长推送文字，client 应主动遵守该限制。

## 网络暴露

默认只监听 `127.0.0.1`。若 agent（如 Hermes）位于局域网其他机器，需把 desq 的 `config.json` 改为：

```json
{
  "hermes_bind": "+",
  "hermes_port": 12640
}
```

`+` 表示监听所有网卡。Windows 下非 loopback 绑定需要 URL ACL（以管理员身份运行）：

```powershell
netsh http add urlacl url=http://+:12640/ user="NT AUTHORITY\INTERACTIVE"
```

绑定到具体 IP（如 `192.168.1.5`）不需要 `+`，但仍需上述命令把 `+` 替换为具体 IP。完成后重启 desq。

## 端点

```text
POST http://<desq-host>:12640/notify
Content-Type: application/json
X-Deskq-Token: <从桌宠托盘菜单复制的 token>
```

## 请求体

```json
{
  "text": "任务完成啦~",
  "emotion": "happiness",
  "emotion_duration": 5,
  "duration": 8,
  "tts": true,
  "source": "cron:daily-report"
}
```

| 字段 | 必填 | 说明 |
|---|---|---|
| `text` | 是 | 气泡显示的文字，长度不得超过服务端 `max_text_length` |
| `emotion` | 否 | 表情 key（如 happiness、love、joy），需在 avatar pack 中已注册 |
| `emotion_duration` | 否 | 表情图标显示秒数，省略用 config `expression_duration_sec` |
| `duration` | 否 | 气泡停留秒数，省略按字数自动计算 |
| `tts` | 否 | `true` 时朗读 `text`（需 TTS 已配置） |
| `source` | 否 | 来源标记，不影响显示，会随 Lua `hermes` 事件透传 |

## 响应

```json
{"ok": true}
```

错误示例：

```json
{"ok": false, "error": "Token 无效"}
```

## curl 示例

```bash
curl -X POST http://127.0.0.1:12640/notify \
  -H "Content-Type: application/json" \
  -H "X-Deskq-Token: <token>" \
  -d '{"text":"后台任务完成","emotion":"joy","tts":true}'
```

Windows 用户用 PowerShell 复制后可粘贴到 skill 配置中；token 本身不含特殊字符，可直接使用。

## 安装

1. 确保 desq 正在运行，并已启用 agent 推送（默认开启，端口 12640）。
2. 右键托盘图标 → 选择「复制 Hermes Token」菜单，把 token 粘贴进本 skill 的 `X-Deskq-Token` 位置。
3. 若 agent 在局域网其他机器，按上文修改 `hermes_bind` 并添加 URL ACL。
4. 将本 skill 目录复制到 `~/.hermes/skills/deskq-notify/`。
5. 在任意聊天输入 `/reload` 或重启 gateway。

## 安全说明

- 端点默认仅监听 `127.0.0.1`；改 `hermes_bind` 为 `+` 或具体 IP 后暴露到局域网，务必启用 token 校验。
- Token 由 desq 用 Windows DPAPI 加密保存，首次启动自动生成；未配置 token 时会跳过校验（仅限 loopback，生产环境建议保留自动 token）。
- 单 IP 限速 30 次/分钟，body 上限 64KB。

