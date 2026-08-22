# deskq-notify

让 Hermes Agent 把需要通知你的消息推送到桌宠（desq）。桌宠会弹出气泡、显示表情、朗读文字，并触发 Lua 事件 `hermes`。

## 何时使用

- cron 任务完成后汇报结果
- 后台任务 `/background` 完成时主动提醒
- 用户说"有进展了通知我的桌宠"
- 任何 agent 认为需要即时弹出提醒的场景

## 端点

```text
POST http://127.0.0.1:12640/notify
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
| `text` | 是 | 气泡显示的文字 |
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

1. 确保 desq 正在运行，并已启用 Hermes 推送（默认开启，端口 12640）。
2. 右键托盘图标 → 选择「复制 Hermes Token」菜单，把 token 粘贴进本 skill 的 `X-Deskq-Token` 位置。
3. 将本 skill 目录复制到 `~/.hermes/skills/deskq-notify/`。
4. 在任意聊天输入 `/reload` 或重启 gateway。

## 安全说明

- 端点仅监听 `127.0.0.1`，不会暴露到局域网/公网。
- Token 由 desq 用 Windows DPAPI 加密保存，首次启动自动生成；未配置 token 时会跳过校验（仅限 loopback，生产环境建议保留自动 token）。
- 单 IP 限速 30 次/分钟，body 上限 64KB。
