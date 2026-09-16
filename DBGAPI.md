# DBGAPI - 调试 API 文档

本地 HTTP 调试接口，供 agent 自动化测试桌宠各项输入输出，无需 GUI 操作。

## 基本信息

- 地址：`http://127.0.0.1:{port}`（默认端口 **12580**，仅监听回环地址）
- 开关：`config.json` 中 `debug_api_enabled`（true/false/null）。`null` 时 Debug 构建默认开，Release 默认关
- 响应格式统一：`{"ok": true, "data": ...}` 或 `{"ok": false, "error": "..."}`
- 请求体均为 JSON，需带 `Content-Type: application/json`（POST 即使无字段也请发 `{}`）
- 中文响应无转义，可直接读取

## 端点一览

### 健康与状态

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/api/health` | 探活，返回 version / uptime_sec |
| GET | `/api/state` | 总览：stats、flags、当前动画 status、**transform={flip_x, flip_y, rotate, scale}**、当前 expression、tts（enabled/voice/configured_voice/strip_pattern）、窗口位置/尺寸/可见/置顶、hermes（enabled/bind/port/listening/requests）、mcp（enabled/bind/port/running/pid）、shop_window（open/tab/selected/selected_inventory/scroll/hint）、inventory_window（open/tab/selected/selected_count/scroll/hint）、chat_window（open/loaded/has_older/scroll/thinking/input_chars/width/height/bubble_max_w/minimized/x/y）与 push_window（open/loaded/has_older/scroll/bubble_max_w/minimized/x/y/width/height） |
| POST | `/api/state/eval` | 立即执行一次 Lua `get_status` 求值，返回 `{evaluated, current, mood, say}` |
| GET | `/api/i18n` | i18n 状态：`lang`（生效语言）/ `configured`（config ui_language）/ `available`（已加载语言层）/ `missing_keys`（查找链全 miss 的 key，空=无漏翻） |
| GET | `/api/logs?limit=N` | 内存环形日志（Lua/LLM/API 错误均在此，容量 200）；debug API 开启时 `focus` 模块记录前台窗口切换（FocusWatch 焦点诊断，排查抢焦点问题） |
| GET | `/api/config` | 脱敏配置（has_api_key 布尔，不返回 key 本体；含 api_mode / conversation / avatar_pack / window_x / window_y / chat_window_x / chat_window_y / chat_window_w / chat_window_h / push_window_x / push_window_y / tts_voice / tts_strip_pattern / user_prompt / ui_theme / hover_card_delay_ms / interaction_llm_ratio / state_sticky / state_jitter / state_say_chance / state_idle_say_chance / state_idle_say_cooldown_sec / autonomy_cooldown_sec / state_switch_cooldown_sec / bubble_duration_scale / bubble_duration_min / bubble_duration_max / expression_duration_sec / debug_api_enabled / debug_api_port / hermes_enabled / hermes_bind / hermes_port / hermes_token_configured / max_bubble_chars / mcp_enabled / mcp_bind / mcp_port / ui_language） |

### 数值与标志

| 方法 | 路径 | 请求体 | 说明 |
|---|---|---|---|
| GET | `/api/stats` | - | 读取 energy/hunger/thirst/mood/favorability/level/exp/money |
| POST | `/api/stats` | `{"energy":10, ...}` | 写入指定字段（0-100 截断；exp 触发升级；level 可写，level 先于 exp 生效） |
| GET | `/api/flags` | - | 全部 flags |
| POST | `/api/flags` | `{"name":"x","value":true}` | 设置 flag |
| DELETE | `/api/flags/{name}` | - | 删除 flag |
| GET | `/api/store` | - | Lua 持久 KV 全部条目（number/string 已解码） |
| POST | `/api/store` | `{"name":"x","value":42}` | 设置持久 KV（value 限 number/string；name ≤64 字符、string ≤4096 字符） |
| DELETE | `/api/store/{name}` | - | 删除持久 KV |

### 动画与表现

| 方法 | 路径 | 请求体 | 说明 |
|---|---|---|---|
| GET | `/api/animations` | - | 可用 status 列表（两段式 category/variant；包含 action/* 与 interaction/*） |
| POST | `/api/animation` | `{"status":"action/standing"}` | 切换动画，返回 `{applied, current}`（验证回落链） |
| POST | `/api/say` | `{"text":"..."}` | 气泡显示 |
| POST | `/api/notify` | `{"text":"...","emotion":"joy","emotion_duration":5,"duration":8,"tts":true}` | 推送统一管线（入 push_log + 气泡/表情/TTS/Lua hermes 事件），与推送接收端 `/notify` 同语义；loopback 免 token，供 MCP sidecar 使用 |
| POST | `/api/tts` | `{"text":"..."}` | TTS 朗读（先经过滤管线：`tts_strip_pattern` 正则 → Lua `filter_tts`） |
| GET | `/api/tts/voices` | - | 当前引擎音色列表 + 当前音色 + 配置音色（edge 引擎返回 zh/en 子集 FriendlyName） |
| POST | `/api/tts/voice` | `{"voice":"Microsoft Zira Desktop"}` | 切换音色并写入 config.json `tts_voice`；`null`/省略恢复系统默认；未知名称 400 |
| POST | `/api/window` | `{"x":100,"y":100,"visible":true,"topmost":true}` | 窗口控制（字段均可选） |
| GET | `/api/overlays` | - | 悬浮窗位置：bubble / expression / status_card / progress，未显示为 `null` |
| GET | `/api/hover-card` | - | 状态卡：visible/bounds/theme/渲染数据 |
| POST | `/api/hover-card` | `{"visible":true}` | 强制显隐悬停状态卡 |
| GET | `/api/hover-card/snapshot` | - | 状态卡离屏渲染 PNG（`image/png`，可存图人工核对样式） |
| GET | `/api/expressions` | - | 可用心情图标列表 [{key, desc, has_icon}]（清单来自 pack avatar_rule.lua，未注册时回落文件扫描） |
| POST | `/api/expression` | `{"key":"joy","duration":3}` | 弹出心情图标（原始尺寸直绘，宠物右上角外侧+per-action 偏移）；duration 省略时用 config `expression_duration_sec`；未知 key 忽略并记日志 |
| GET | `/api/theme` | - | 可用主题列表 + 当前主题 |
| POST | `/api/theme` | `{"name":"default"}` | 切换 UI 主题并写入 config.json `ui_theme`；未知名称 400 |

### 对话（LLM 管线）

| 方法 | 路径 | 请求体 | 说明 |
|---|---|---|---|
| POST | `/api/chat` | `{"text":"你好","mode":"dry"}` | 注入对话。`mode=dry`（默认）跳过 LLM 返回构造 reply；`mode=real` 走真实 LLM（需 api_key） |
| GET | `/api/prompt` | - | 当前 user_prompt 与生效的完整系统提示（含 status 列表） |
| POST | `/api/prompt` | `{"prompt":"..."}` | 设置人设段并写入 config.json `user_prompt`；`null`/省略恢复默认（JSON 格式指令不受影响） |
| GET | `/api/chat/cache` | - | 当前滚动对话缓存 |
| GET | `/api/dialogue?limit=N&before_id=ID` | - | SQLite dialogue_log（默认 50 条，上限 500，before_id 向前分页，返回 id 升序） |

dry 模式走完整后续管线：缓存 + dialogue_log 落库 + 好感/经验 + 气泡 + TTS + status_hint + Lua `chat` 事件，可无 key 验证全链路。

### 经济与交互

| 方法 | 路径 | 请求体 | 说明 |
|---|---|---|---|
| GET | `/api/inventory` | - | 仓库物品 `{id: count}` |
| POST | `/api/inventory` | `{"item":"onigiri","count":3}` | 直接设置库存数量（测试用，0=移除） |
| POST | `/api/inventory/use` | `{"item":"onigiri"}` | 使用仓库食物（消耗 1 并应用 effects） |
| GET | `/api/shop` | - | 已注册商品列表（id/title/kind/price/effects/emotion/desc/has_icon） |
| POST | `/api/shop-window` | `{"action":"open"}` | 商店窗口控制：open/close/tab/select/scroll/move；tab 需 `tab`，select 需 `id`，scroll 需 `delta`，move 需 `x`+`y`；返回窗口状态 |
| POST | `/api/inventory-window` | `{"action":"open"}` | 仓库窗口控制：open/close/tab/select/scroll/move（参数同 shop-window）；返回窗口状态（含 selected_count） |
| POST | `/api/chat-window` | `{"action":"open"}` | 对话窗口（含输入区）控制：open/close/scroll/older/move/minimize/restore/to_bottom/resize/input/send/copy；scroll 需 `delta`，older 向前翻页，move 需 `x`+`y`，minimize/restore 对应任务栏最小化与还原，to_bottom 回到底部（保留已加载历史），resize 需 `width`+`height`，input 需 `text`（写入输入框），send 发送当前输入（可选 `text` 先写入、`mode` dry/real，默认 real），copy 需 `id`（复制该消息全文到剪贴板，返回 copied/chars）；返回窗口状态（loaded/has_older/scroll/thinking/input_chars/width/height/bubble_max_w/minimized/x/y；send 返回 sent/thinking/input_chars） |
| GET | `/api/pushlog?limit=N&before_id=ID` | - | SQLite push_log（agent 推送记录，字段 id/ts/text/emotion/tts，返回 id 升序） |
| POST | `/api/push-window` | `{"action":"open"}` | 推送记录窗口控制（action 同 chat-window，无 resize/input/send；copy/to_bottom 同样可用；state 另含 width/height） |
| POST | `/api/shop/buy` | `{"id":"onigiri"}` | 购买；金钱不足/未知商品 400 |
| GET | `/api/interactions` | - | 已注册交互（按分类）+ 当前进行中项（elapsed/duration/interruptible/progress_position 进度窗位置） |
| POST | `/api/interaction` | `{"category":"work","id":"flyer"}` | 开始交互（读条）；requires 不满足/占用中 400 含原因 |
| POST | `/api/interaction/cancel` | `{}` | 请求打断：`interruptible=true` 按比例结算并附加 penalty；否则 `cancelled:false`；无进行中 400 |

### 菜单与脚本

| 方法 | 路径 | 请求体 | 说明 |
|---|---|---|---|
| GET | `/api/menu` | - | 托盘全部菜单项标题（含 Lua 注册项） |
| POST | `/api/menu` | `{"title":"喂食"}` | 触发指定菜单项点击 |
| GET | `/api/avatar-menu` | - | avatar 右键菜单模型：按「交互类 / 商店 / 对话 / 互动行为」分组，每项含 `text/enabled/reason/children`；不可用项禁用并在 `reason` 中说明 |
| POST | `/api/avatar-menu/click` | `{"path":["互动行为","摸摸头"]}` 或 `{"title":"摸摸头"}` | 触发 avatar 菜单项；优先匹配 `path`，否则按 `title` 命中第一个；禁用项/未找到 400 |
| POST | `/api/lua/event` | `{"name":"startup","args":[...]}` | 触发 Lua 事件（args 支持 string/number/bool） |
| POST | `/api/lua/eval` | `{"code":"return pet.time_now()"}` | debug-only 执行 Lua chunk，返回 `{ok,type,value}`（标量直出，tuple→数组，table→`table[N]` 占位；运行错误 `ok:false`+error） |
| GET | `/api/sysinfo` | - | SystemProbe 缓存快照 `{cpu,ram,ts}`（cpu 第二次采样前为 null） |

## 常用调试序列（curl）

```bash
B=http://127.0.0.1:12580/api

# 1. 状态机链路：压低体力 → 求值 → 确认进入 PoorCondition
curl -s -X POST $B/stats -H "Content-Type: application/json" -d '{"energy":10}'
curl -s -X POST $B/state/eval -H "Content-Type: application/json" -d '{}'
curl -s $B/state

# 2. 对话管线（无 key）：dry 对话 → 查日志
curl -s -X POST $B/chat -H "Content-Type: application/json" -d '{"text":"你好","mode":"dry"}'
curl -s "$B/dialogue?limit=2"

# 3. 脚本菜单：触发"喂食" → 体力上升
curl -s -X POST $B/menu -H "Content-Type: application/json" -d '{"title":"喂食"}'
curl -s $B/stats

# 4. 排查 Lua 错误
curl -s "$B/logs?limit=50"
```

## 错误码

- `400` 请求体缺失/字段缺失/mode 非法
- `404` 路径不存在
- `500` 内部异常（同时写入 `/api/logs`）

## Agent 推送接收端（Hermes）

独立监听 `http://127.0.0.1:12640`，面向 agent 的通用推送 API：接收任意 agent / cron / 后台任务的文字通知推送。

### 端点

| 方法 | 路径 | 请求体/说明 |
|---|---|---|
| GET | `/health` | 探活，返回 `{ok, service:"desq-hermes", version, protocol_version, auth_required, max_text_length}` |
| GET | `/manifest` | 返回 `{version, protocol_version, max_text_length, bind, port, endpoints, emotions, actions, interactions}`，供 skill 版本协商与缓存更新，受 token 保护 |
| POST | `/notify` | `{text, emotion?, emotion_duration?, duration?, tts?, source?}`。token 在 `X-Deskq-Token` 或 `Authorization: Bearer` 头中 |

### 示例

```bash
# 探活
curl -s http://127.0.0.1:12640/health

# 拉取清单（版本协商）
curl -s http://127.0.0.1:12640/manifest \
  -H "X-Deskq-Token: <token>"

# 推送（token 从桌宠托盘「复制 Hermes Token」菜单获取）
curl -s -X POST http://127.0.0.1:12640/notify \
  -H "Content-Type: application/json" \
  -H "X-Deskq-Token: <token>" \
  -d '{"text":"任务完成","emotion":"joy","tts":true}'
```

### 错误码

- `400` JSON 非法或缺少 `text`
- `401` Token 无效或缺失（配置了 token 时）
- `404` 路径不存在
- `413` 请求体超过 64KB
- `429` 单 IP 超过 30 次/分钟
- `500` 内部异常（写入 `/api/logs`）

## MCP 服务（agent 双向接口）

标准 MCP（Streamable HTTP）服务，由 deskq 拉起的 Python sidecar 提供（`integrations/mcp/desq-pet/server.py`），默认 `http://127.0.0.1:12641/mcp`，认证复用 hermes_token（`Authorization: Bearer`），16 个工具映射本调试 API。安装、配置与工具清单见 `integrations/mcp/desq-pet/README.md`；`GET /health` 免认证探活。
