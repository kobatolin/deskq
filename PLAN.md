# PLAN - 开发步骤计划

> 当前阶段：**M25.2 avatar 镜像/旋转/缩放 + Lua 暴露已完成（avoid.lua 待做）**

## 决策权收敛重构（已完成）
- [x] 咽喉点：`status_changed` 走 `Animator.StatusChanged`（一切成功切换触发），`mark_status_cooldown` 全删，fsm stop 仅重启 `_autonomy_last_any`
- [x] 共享闸门 `Autonomy.decision_blocked()`；Stats.Changed 1s 去抖 + setter 无变化 guard；EvalStatus 只认 table
- [x] 验收：构建 0 警告 + 调试 API 全链路（手动切换记账/fallback 记账+hold/Fsm 交还/eval 早退/missing_keys 空）

## 每日运势占卜插件（已完成）
- [x] 新建 `assets/avatar/Kitsune/interaction/fortune/`：plugin.lua + `lang/zh-cn.json` + `lang/en.json`
- [x] 读条交互 `fun/fortune`，duration=6s，复用 `action/peeking` 动画，start_emotion="stare"
- [x] 每日限制：`fortune_last_day` 持久 KV + `fortune_daily` flag，跨天时 `pet.on("tick")` 重新置 flag，`require_flag` 让菜单项灰显
- [x] 抽签与奖励：`math.random(100)` 分 5 档，结算走 `pet.add_stat` / `pet.give_item`，台词/表情在 `run` 回调触发
- [x] 双语文案，start_say 按 default/know/friend/love 分层
- [x] 验收：构建 0 警告；Debug API 注册/抽签/重复禁用/missing_keys 全过

## M25.2 avatar 运行时变换（镜像/旋转/缩放）
- [x] `Animator` 新增 `FlipX`/`FlipY`、`RotationDeg`（任意角度）、`Scale`（0.05~10），`Decode` 按需合成；`SetStatus` 自动复位恒等变换
- [x] LuaHost 暴露 `pet.set_flip` / `pet.set_rotate` / `pet.set_scale` / `pet.reset_transform` / `pet.get_transform`
- [x] `/api/state` 加 `transform` 字段；文档同步 LUA-API.md / DBGAPI.md / AGENTS.md
- **验收**：构建 0 警告；health → lua eval scale/rotate/flip/clamp → state 尺寸与 transform 核对 → 切动作自动复位 → taskkill

## M1 骨架（透明窗 + 动画 + 托盘）
- [x] 初始化 .NET WinForms 项目（desq.csproj，net10.0-windows）
- [x] PetWindow：layered window 透明异形窗，per-pixel alpha
- [x] 鼠标拖动移动窗口；拖动时手感验证
- [x] 置顶/隐藏切换
- [x] 拷贝 vup 资源子集（Default/IDEL/MOVE walk）到 assets/avatar
- [x] Animator 重写：两段式 status（category/variant），按需加载，切换释放
- [x] 帧时长解析自文件名 `名字_序号_时长ms.png`，Timer 动态 Interval
- [x] 数字子目录（1,2,3）按序拼接为单段动画
- [x] 回落链：variant → Nomal → Default/Nomal
- [x] PetWindow 150×150 显示，1000×1000 源帧缩放绘制
- [x] TrayService：NotifyIcon 托盘 + 右键菜单（显示/隐藏/置顶/重置位置/两级状态菜单/退出）
- [x] M1 人工验收（动画节奏/切换/内存/拖动/置顶）
- **验收**：Default/Nomal 播放节奏符合帧时长；托盘切换 Default/Happy、IDEL/Boring 正常；内存无累积增长；透明/拖动/置顶正常

## M2 数值 + Lua
- [x] Stats：体力/心情/等级+经验/好感度，tick 定时衰减
- [x] 接入 MoonSharp，LuaHost 递归加载 scripts/**/*.lua
- [x] Lua 沙箱：禁用 os/io/debug，暴露 pet.* API（say/set_status/set_flag/get_flag/get_stats/add_stat/register_menu/on）
- [x] StateMachine：Lua 规则函数 (stats, flags) -> status，回落链由 Animator 保证
- [x] 右键菜单项由 Lua registerMenu 动态注册
- [x] 拖动时暂停 tick
- [x] M2 人工验收（脚本菜单/规则切换/气球提示）

## M3 持久化
- [x] SQLite 接入，表：kv / dialogue_log / schema_version
- [x] Stats 与 flags 自动保存/启动恢复（30s 定时 + 退出时）
- [x] 清理功能（重置数值、清空对话日志）
- [x] 导入导出（db + manifest.json zip，schema 版本校验）
- **验收**：重启后状态恢复，导出包可在干净目录导入运行（已人工确认）

## M4 LLM + TTS
- [x] config.json：base_url / model / 加密 api_key（DPAPI，CurrentUser）
- [x] LlmClient：OpenAI 兼容 chat/completions，response_format=json_object
- [x] DialogueSchema：{reply, emotion, status_hint, action?}，非 JSON 重试 1 次 + 纯文本兜底
- [x] ChatCache：本地 JSON 滚动窗口缓存（20 条 + 单条 1000 字限制）
- [x] 对话气泡 UI（BubbleService），回复字数限制截断，输入对话框
- [x] ITtsEngine 接口 + SapiTts 实现，朗读 reply
- [x] status_hint 驱动动画（抑制状态机 30s），pet.say 改走气泡
- **验收**：完整对话链路（输入→LLM→气泡显示→TTS 朗读→status/emotion 联动）（已人工确认）

## M4.5 调试 API
- [x] DebugLog 内存环形日志（容量 200），Lua/LLM 错误统一落日志
- [x] DebugApi：HttpListener 127.0.0.1:12580，统一 {ok,data,error} 响应
- [x] 全量端点（health/state/stats/flags/animations/animation/say/tts/chat/cache/dialogue/menu/lua-event/window/state-eval/logs/config）
- [x] chat dry 模式：跳过 LLM 走完整管线，无 key 验证链路
- [x] config.json 增 debug_api_enabled / debug_api_port，Debug 构建默认开
- [x] DBGAPI.md 端点文档
- [x] curl 端到端验收通过（状态机/对话/菜单/动画/日志全链路）

## M4.6 TTS 音色与文本过滤
- [x] SapiTts 音色枚举/切换（GetVoices/SetVoice），config.json `tts_voice`
- [x] 托盘 "TTS 音色" 子菜单 + `GET /api/tts/voices`、`POST /api/tts/voice`
- [x] TTS 文本过滤管线：原文 → config `tts_strip_pattern` 正则 → Lua `filter_tts` → TTS
- [x] pet.char_code 沙箱 API + core.lua filter_tts emoji 过滤示例
- [x] curl 端到端验收通过（枚举/切换/持久化/过滤日志/托盘点击）

## M4.7 自定义 User Prompt
- [x] config.json `user_prompt` 替换系统提示人设段（JSON 格式指令保持硬编码）
- [x] `GET /api/prompt`（含生效完整提示）/ `POST /api/prompt`（空=恢复默认）
- [x] real 模式端到端验证（猫娘人设生效）；max_tokens 300→4096 适配 qwen3 思考链

## M5 悬停状态卡 + 主题系统
- [x] 主题系统：`themes/<name>/theme.css` + PNG 素材，轻量 CSS 子集解析（九宫格/颜色/字体/尺寸）
- [x] default 便贴纸主题（SVG 源 + 生成 PNG：纸底/胶带）
- [x] StatusCardForm：Lv + 体力/心情/好感/经验四条状态条 + 金钱行，悬停 800ms（`hover_card_delay_ms`）触发，Stats.Changed 实时刷新
- [x] `IStatusCardRenderer` 渲染接口隔离，换肤 = 换主题目录；`ui_theme` 配置 + `/api/theme` 切换
- [x] 调试端点：`/api/hover-card`（显隐/数据）、`/api/hover-card/snapshot`（PNG 渲染验证）
- [x] API 端到端验收通过（snapshot 看图/数值刷新/未知主题 400）

## M6 数值/交互/商店/仓库- [x] Stats 新增 `金钱`（无上限不衰减），持久化/Lua/API 全链路
- [x] Inventory 仓库（DB inventory 表，SchemaVersion 1→2），Lua give/take/item_count
- [x] 交互系统：Lua `register_interaction`（requires 道具/等级/状态/flag + effects + 读条）
- [x] 读条进度窗（主题风格），可打断标记 + 按经过时间比例结算 + interrupt_penalty
- [x] 商店：Lua `register_shop_item`（food 入仓库 / gift 直接生效+可触发动画 / tool 前置）
- [x] 托盘动态菜单：打工/休息/娱乐/商店/仓库，库存变更实时刷新
- [x] 调试端点：inventory(/use)/shop(buy)/interactions(/cancel)
- [x] API 端到端验收通过（购买/投喂/打工/打断结算/requires 拦截/持久化）

## M6.1 LLM 状态上下文
- [x] PetStatusContext：当前 status + 数值快照（含上限）注入系统提示
- [x] Lua `pet.register_status_desc`：status 中文描述，候选列表与当前状态行附描述
- [x] status_hint 语义指令（与 reply 情绪一致、无需改变则保持）
- [x] real 对话验证（PoorCondition → 回复贴合"体力不支"）；HttpClient 超时 60s→180s

## M6.2 脚本拆分 + 交互 LLM 导流
- [x] core.lua 拆分为 core/shop/interactions 目录（一行为一文件，头部注释块规范）
- [x] `interaction_llm_ratio`（默认 0.3）+ def `llm_ratio` 覆盖：交互完成随机导流 LLM 生成感想（气泡+TTS+status_hint），失败回落 say
- [x] 导流日志 routed=llm/say；ratio=1/0 两端验证通过（hermes）

## M7 Edge-TTS 在线音色
- [x] EdgeTts 引擎：voices/list 枚举 + WSS 合成 MP3（Sec-MS-GEC DRM、JS 风格时间戳），MediaPlayer 播放
- [x] `tts_engine` 配置（sapi/edge），音色菜单/API 复用（zh/en 子集 61 个）
- [x] 端到端验证：晓晓/云希合成播放成功；修复 MoonSharp %s 低字节误伤中文（tts_filter 手写空白压缩）

## 后续预留
- Live2D 接入
- ~~在线 TTS 模型 API（Edge-TTS 等）~~（已完成，见 M7）
- 多 provider LLM 抽象

## M8 Hermes 消息网关推送接收
- [x] 调研 Hermes 消息网关：webhook 适配器是接收方，deliver 列表无通用 HTTP/Deskq；agent 可通过 skill 用 terminal/HTTP 工具主动 POST
- [x] deskq 侧：新建 `Core/HermesListener.cs`（loopback-only HttpListener、/health、/notify、token 校验、限速、body 限制）
- [x] 配置：`LlmConfig` 新增 `hermes_enabled`/`hermes_port`/`hermes_token`（DPAPI），首次启动自动生成 token
- [x] UI 线程：`Form.Invoke` 串行处理气泡、表情、TTS、Lua `hermes` 事件
- [x] Lua/菜单：暴露 `pet.hermes_info()` / `pet.copy_to_clipboard`，托盘菜单加「复制 Hermes Token」
- [x] DebugApi：`/api/state`、`/api/config` 增加 hermes 信息
- [x] Hermes 侧：提供 `integrations/hermes/deskq-notify/SKILL.md`
- [x] v2 增强：新增 `hermes_bind` 支持 LAN/`+` 监听；`/health` 返回 `version`/`protocol_version`/`max_text_length`；新增 `GET /manifest` 供 skill 版本协商与缓存更新；`max_bubble_chars` 配置 + 超长自动截断
- **验收**：构建 0 警告；/health 含版本与 max_text_length；/manifest 清单完整；token 校验；超长文字截断；文档同步

## M21 Lua 事件循环 + 自定义状态机框架
- [x] LuaHost 定时器调度器：250ms WinForms Timer 泵（UI 线程）+ `pet.after/every/cancel_timer`（id 回调、≥0.2s clamp、上限 64、先更新表再回调防重入踩自己）
- [x] `scripts/core/events.lua`：Events.on/off/count（priority 升序/once/filter），同一事件只向 C# 注册一次真实 handler
- [x] `scripts/core/fsm.lua`：Fsm.define/start/stop/transition/current/active；状态字段 status/timeout+next/on_enter/on_exit/on_tick+tick_interval/on_event（返回字符串=转移）；persist 经 store 重启恢复；多 FSM 并行
- [x] 让位协议：`_fsm_active` flag → state.lua `get_status` 休眠 + autonomy 主循环早退；**stop 时刷新冷却**（`_last_<status>` + `_autonomy_last_any`，用户明确要求）
- **验收**：构建 0 警告；after/every/自取消/非法回调拒绝 ✓；Events priority/once/filter ✓；FSM timeout 3s 自动转移 ✓、事件转移 ✓、active 期间主状态机休眠（status 11s 不变）✓、stop 冷却刷新日志 ✓、交还恢复 ✓

## M20 Lua 持久 KV（pet.store_*）
- [x] `PetContext.Store`（string→带类型前缀 string）+ `Persistence.SaveState/LoadState` 加 `lua_store` kv 行（与 flags 同生命周期）
- [x] LuaHost：`pet.store_set`（number/string，key ≤64、string ≤4096）/ `store_get`（类型还原，default 回落，未传 default 返回 nil 而非 Void）/ `store_delete`
- [x] 调试端点 `/api/store` GET/POST/DELETE（镜像 `/api/flags`，GET 解码类型）
- **验收**：构建 0 警告；Lua 侧 number/string/default/delete/类型拒绝全过（临时脚本+`/api/logs`）；覆盖写；POST bool 400；**重启后值仍在**；DELETE 清理

## M19 LUA-API.md 插件手册
- [x] 梳理 Lua 能力面：pet.* API 29 个（LuaHost.cs）、C#→Lua 事件 8 类、注册点（action 候选/交互/商品/菜单/Autonomy/描述/钩子）
- [x] 写 LUA-API.md：加载机制/沙箱限制（numeric for、禁 os/io）/API 参考/事件表/注册点字段全表/插件骨架×4/常用配方/能力边界（缺 core API 清单）/测试闭环
- [x] AGENTS.md 文档纪律登记 LUA-API.md

## M18 对话窗口（输入区 + 多行 + 思考中占位 + 可缩放）
- [x] `ChatLogWindow` 重构：去 sealed、主题选择器走 `prefix`（chatlog/chat）、布局按当前 Size 动态计算（theme 绝对值解释为参考尺寸下的边距）、钩子 `ExtraTailMsgs`/`TryHandleMouseDown`/`OnAfterLogAppended`、`Relayout`/`StickToBottom` 保护方法、无时间戳消息跳过 ts 行、OnResize 重算 Region
- [x] 新 `Ui/ChatWindow`（继承 ChatLogWindow，prefix=chat，标题「对话」）：底部输入区 = 无边框多行 TextBox（自绘圆角底框）+ 自绘「发送」按钮（busy 置灰）+ 快捷键提示行；**八向拖动缩放**（WM_NCHITTEST 交 Windows 原生处理，WM_GETMINMAXINFO 最小 360×480）
- [x] 发送键位 config `chat_send_shortcut`：`enter`（默认，Enter 发送/Ctrl+Enter 换行）/ `ctrl_enter`（反向）；多行输入经 AcceptsReturn
- [x] 发送管线重构：`ApplyChatResult` 拆 `AppendUserMessage` + `ApplyAssistantReply`；`SubmitChatAsync`（用户消息立即入库即时显示 → `ChatThinkingChanged(true)` → LLM → 回复落地）；**思考中占位**仅窗口内左气泡（400ms 点点动画，不入库），失败显示临时错误气泡（不入库）；avatar 气泡不再显示「思考中」
- [x] 菜单合并：托盘/avatar 的「对话」+「对话记录」合并为一个「对话」入口开新窗；InputDialog 仅剩设置 API Key 用途
- [x] 调试 API：`/api/chat-window` action 扩为 open/close/scroll/older/move/resize/input/send（send 支持 `mode:"dry"` 免 token 全管线，600ms 时延让占位可见）；`state.chat_window` 加 thinking/input_chars/width/height；`/api/config` 加 chat_send_shortcut
- **验收**：构建 0 警告；open（默认 480×720）/move/resize（560×760）/input/send dry 全过；busy 期间 send 被拒（sent=false）；思考中占位与回复气泡截图核对（副屏）；用户/助手多行气泡正常入库；托盘菜单合并确认；推送记录窗回归无异常

## M17 商店/仓库面板物品描述
- [x] 布局重排（`ItemGridWindow` + theme.css）：preview 180→140、icon 150→110（缩小上移）、信息行步进 24→22、按钮下边距 20→12（新旋钮 `buy.margin-bottom`）；描述区为按钮上方固定 3 行槽位（不随信息行数漂移）
- [x] 描述渲染约定：**每行最多 10 个汉字空间**（全角=1/半角=0.5 单位计），**最多 3 行**，超出第 3 行截断加「…」；避头点规则（行首标点挤压回上一行）；样式 12px hint 棕色居中（新选择器 `.shop.desc.color`，回落 hint-color）
- [x] 数据流：`ShopItemDef.Description` + `register_shop_item` 读 `desc` 字段 + `GridEntry.Desc`；`/api/shop` 返回加 `desc`
- [x] 18 个物品 plugin.lua 全部补 `desc`（food×9/gift×4/tool×5，每条 ≤30 汉字单位，贴合各物品 say 语气）
- [x] 调试 API 四类窗口（shop/inventory/chat/push）加 `move` action（x/y 必填），验证时窗口挪副屏居中不挡主屏
- **验收**：构建 0 警告；`/api/shop` 18 件 desc 齐全；商店窗（饭团 3 行描述/价格行/购买按钮下移）与仓库窗（使用按钮/×N 徽标）截图核对通过；副屏（2752,-285 竖屏）截图无遮挡

## M16 MCP Streamable HTTP 服务（Python sidecar，全套双向工具）
- [x] 调研定论：Hermes 原生支持 MCP client 且跑在局域网服务器 → 做 HTTP 服务而非 stdio；官方 C# SDK 的 HTTP 托管须引入 ASP.NET Core（部署降级），故采用 Python sidecar 翻译层，C# 零新框架依赖
- [x] `integrations/mcp/desq-pet/server.py`：mcp SDK 2.0 `MCPServer`（1.x 的 mcp.server.fastmcp 已移除）+ streamable_http_app(json_response, stateless_http)；纯 ASGI 中间件做 Bearer 校验 + 免认证 /health；16 个工具（notify/say/speak/show_expression/play_animation/start_interaction/cancel_interaction/use_item/buy_item/set_flag/get_state/get_stats/list_capabilities/read_dialogue/read_pushlog/get_logs）全部映射现有 Debug API
- [x] deskq 侧：`PetWindow.HandleNotify` 抽出统一推送管线（HermesListener 与新增 `POST /api/notify` 共用，loopback 免 token）；`Core/McpSidecar.cs` spawn python 子进程（py → python 回退），环境变量注入 bind/port/api_base/token（复用 hermes_token），stdout/stderr 接 DebugLog；**KILL_ON_JOB_CLOSE Job Object 防 taskkill/崩溃孤儿**
- [x] 配置 `mcp_enabled`（null 默认开）/`mcp_bind`（127.0.0.1，`+`→0.0.0.0）/`mcp_port`（12641）；sidecar 依赖 Debug API 作上游（Release 需 debug_api_enabled: true）
- [x] Lua `pet.hermes_info()` 加 mcp_bind/mcp_port/mcp_enabled；托盘「复制 MCP 连接信息」
- [x] DebugApi `/api/state.mcp`（enabled/bind/port/running/pid）+ `/api/config` mcp 字段
- **验收**：构建 0 警告；initialize 握手 + 16 工具 list（docstring 描述/schema 正确）；notify→push_log 入库；play_animation→state 确认；get_stats/read_dialogue/list_capabilities 读回；错误 token 401、未知商品 isError 映射；taskkill /F 后 sidecar 经 Job Object 回收、端口释放
- **坑**：Microsoft Store Python 真实进程名是 python3.13.exe（python 是别名），Get-Process python 杀不到；端口被孤儿占用时 sidecar bind 失败仅记日志（v1 不自动重启）

## M15 推送记录（push_log + 推送记录窗口）
- [x] `Persistence`：新表 `push_log(id/ts/text/emotion/tts)`（CREATE IF NOT EXISTS 零迁移）；`AppendPushLog`（65535 硬上限 + `PushLogAppended` 事件）、`ReadPushLog(limit, beforeId)`（id 升序）、`ClearPushLog`
- [x] `HermesListener`：`/notify` 在 token/限速/JSON 全部校验通过后入库（只记成功推送）
- [x] `ChatLogWindow` 泛化为 `LogSource` 数据源注入（标题/取页/映射/订阅）：对话记录行为不变；推送记录全部左侧气泡、时间戳后附 `· emotion · TTS` 标记、空状态「还没有推送记录」
- [x] 入口：托盘「对话」区 + avatar「对话」组加「推送记录」；「数据」菜单加「清空推送记录」；`PetWindow.OpenPushLogWindow` 单例
- [x] 调试端点 `GET /api/pushlog?limit&before_id`、`POST /api/push-window`（open/close/scroll/older，与 chat-window 共用 HandleLogWindow）、`/api/state` 增 `push_window`
- **验收**：构建 0 警告；真发 /notify（DPAPI 解密 token）入库字段正确；实时刷新 3→4；插 60 条测翻页 50→64 has_older 收尾 false；清空 → 空状态；对话窗回归（含 380 字长回复气泡完整渲染）；截图核对标记格式

## M14 对话记录查看（ChatLogWindow）
- [x] `Persistence.ReadDialogue(limit, beforeId)` 分页（返回 id 升序）+ `DialogueAppended` 事件（追加/清空均触发）；`AppendDialogue` 加 65535 字符硬上限（气泡 max_bubble_chars 仅截显示文本，日志全文存储）
- [x] `Ui/ChatLogWindow` 480×640 竖窗聊天气泡风：assistant 左/user 右、时间戳小字、气泡 ≤70% 宽自动换行（MeasureString 布局缓存、只画可见区）；首载 50 条贴底、滚顶自动翻页（pendingAdjust 保持视口不跳）、新消息贴底跟随、空状态「还没有对话记录」；样式走 theme.css `chatlog.*`
- [x] 入口：托盘「对话」旁 + avatar 菜单「对话」组加「对话记录」；`PetWindow.OpenChatLogWindow` 单例
- [x] 调试端点 `POST /api/chat-window`（open/close/scroll/older），`/api/state` 增 `chat_window`（open/loaded/has_older/scroll），`/api/dialogue` 增 `before_id` 参数
- **验收**：构建 0 警告；dry chat 造数 → 开窗加载/贴底（scroll=4985）；实时刷新（40→42 条且保持贴底）；翻页 50→100→150→151 has_older 收尾 false 且视口不跳；before_id 过滤正确；清空日志 → 空状态；截图核对气泡左右布局/换行/时间戳
- **坑**：`ReadDialogue` 原有 `rows.Reverse()`（返回升序），窗口端误判为倒序又反转一次导致消息顺序倒置——已修并修正注释

## M13 仓库界面（InventoryWindow）
- [x] 抽取 `Ui/ItemGridWindow` 抽象基类：窗口骨架/Tab/网格/滚动/详情面板/命中体系全部上移；**主题选择器前缀参数化**（`.inventory.*` 缺失回落 `.shop.*`，但 logo/buy 图为窗口专属素材不回落）；ShopWindow 重构为子类（公开 API 与行为不变）
- [x] `Ui/InventoryWindow`：Tab 食物/道具；数据源 Inventory join ShopItemDef；徽标 `×N`；面板按钮「使用」GDI 自绘（**仅 food 显示，tool 隐藏**）；用后数量-1，减到 0 条目从网格消失、选中自动落空；空仓库提示「仓库空空如也」；标题区画「仓库」文字
- [x] 两窗订阅 `Inventory.Changed` 自动刷新（商店窗「仓库: ×N」同步收益）
- [x] 入口：avatar 右键新增「仓库」组（打开仓库 + 各物品 ×N 快捷使用，tool 禁用附原因）；托盘「仓库」菜单顶部插「打开仓库」；`PetWindow.OpenInventoryWindow/CloseInventoryWindow` 单例
- [x] 调试端点 `POST /api/inventory-window`（open/close/tab/select/scroll），`/api/state` 增 `inventory_window`（open/tab/selected/selected_count/scroll/hint），`/api/inventory/use` 后刷新窗口
- **验收**：构建 0 警告；select(food)→selected_count 正确、use 后递减、耗尽后 selected 落空；select 不存在物品 400；截图确认 ×N 徽标、「仓库」标题、tool 无按钮、food GDI「使用」按钮；商店窗回归（购买图按钮/价格/仓库数量全正常）

## M12 商店界面（ShopWindow）
- [x] `Ui/ShopWindow.cs`：1280×640 自绘交互窗口（参照 ref/shop_icon_ui 预览图），与悬浮窗不同**需要焦点**；布局/颜色/素材全部来自 theme.css `shop.*` 选择器（Themes 体系复用）
- [x] 分类 Tab（食物/礼物/道具）切换 + 5 列网格 + MouseWheel 滚动（clip + clamp + 滚动条指示）+ 右侧详情面板（大图/名称/价格/effects 摘要/仓库数量/内联提示）+ 购买按钮图（pressed 高亮位移、金钱不足 disabled-alpha）
- [x] 物品图标落地 `assets/item/<kind>/<id>/icon.png`（9 件全配），UI 素材 shop_logo/shop_buy.png 入 `themes/default/`
- [x] 补齐 9 件商品：新增 lollipop(food 5金)/bubbletea(food 15金)/keyboard(tool 150金)/comic(tool 50金)，tool 为收藏道具
- [x] 入口：avatar 右键菜单「商店」组顶部「打开商店」+ 托盘菜单「打开商店」（menu="tray"）；窗口单例 `PetWindow.OpenShopWindow/CloseShopWindow`
- [x] 调试端点 `POST /api/shop-window`（open/close/tab/select/scroll），`/api/state` 增 `shop_window`，`/api/shop/buy` 成功后刷新窗口显示
- **验收**：构建 0 警告；9 件商品 has_icon 全 true；open/tab/select/scroll（clamp 0↔70 经临时 grid 高度验证）/close 链路全通；截图核对渲染与预览图一致（图标阴影、选中描边、详情面板、金钱面板）

## M11 物品插件化（assets/item）
- [x] 新建 `assets/item/<kind>/<id>/` 目录结构（food/gift/tool 分组），`scripts/shop/` 5 件商品迁移为 `plugin.lua` 并删除原目录
- [x] `pet.register_shop_item` 扩展：`emotion`（使用时心情图标，gift 购买即触发）、`on_buy`（购买成功回调，所有 kind）、`on_use`（使用回调，gift 购买时立即）
- [x] `LuaHost` 记录当前加载文件路径：校验物品 id/kind 与目录名一致（不一致 WARN），探测同目录 `icon.png` 填入 `ShopItemDef.IconPath`
- [x] `ShopService` 新增 `EmotionShower`；Buy 全 kind 成功后调 `OnBuy`，gift 分支追加 emotion+`OnUse`；`UseItem` 追加 emotion+`OnUse`
- [x] `/api/shop` 暴露 `emotion`、`has_icon`；onigiri 附 1×1 占位 icon.png
- **验收**：构建 0 警告；5 件商品从 assets/item 加载且 kind 分组正确、无校验 WARN；buy onigiri 见 `on_buy` 日志且入仓、use onigiri energy+15 且见 `on_use` 日志；buy flower（gift）立即生效 mood+5；buy gamepad 见 `on_buy` 日志

## M10 稳定性（全局冷却 + 单实例 + 购买台词）
- [x] 状态机切换全局冷却：`LlmConfig.StateSwitchCooldownSec`（默认 60s，0=关闭），`StateMachine.Evaluate` 切换前判 `_lastSwitchAt`；冷却中记 skip 日志并跳过切换，mood/say 不受影响；手动切换不经过也不刷新冷却
- [x] 启动单实例检查：`Program.cs` 命名 Mutex `desq-single-instance`（本地会话），重复运行弹「desq 已在运行」后退出，防止双开抢 Debug API 端口与双写 SQLite
- [x] 商店购买 food/tool 不再使用 `def.Say`（进食/使用台词留给 `UseItem`），购买统一提示「买到了…已放入仓库」
- **验收**：构建 0 警告；`/api/config` 含 `state_switch_cooldown_sec`；改 stats 连造两次切换，第二次日志 `skip ... (global cooldown, remain Ns)`；双开第二个实例仅阻塞在提示框（26MB 未初始化）；购买入仓/使用消耗正常

## M9 体验修复（右键菜单 + 拖动跟随 + 焦点）
- [x] 拖动 avatar 时所有悬浮窗跟随：气泡、心情图标、悬停状态卡、交互读条进度窗统一订阅 `PetWindow.Move`，位置实时重算并 clamp 到当前屏幕工作区
- [x] 修复输入焦点被抢：统一给 `BubbleForm` / `IconForm` / `StatusCardForm` / `ProgressForm` 加 `ShowWithoutActivation` 与 `WS_EX_NOACTIVATE`，根杀表情/气泡/进度在对话框输入时抢前台焦点
- [x] avatar 右键菜单：新增 `Core/AvatarMenuService`，按「交互类 / 商店 / 对话 / 互动行为」分组；不可用项禁用并附原因；`pet.register_menu` 扩展支持 `menu="tray"|"avatar"|"both"`；`复制 Hermes Token` 标为仅托盘
- [x] DebugApi：新增 `GET /api/overlays`（悬浮窗 bounds）与 `GET /api/avatar-menu`、`POST /api/avatar-menu/click`
- **验收**：构建 0 警告；拖动时 `/api/overlays` 各 bounds 跟随；对话框打开时触发表情/气泡前台不变；`/api/avatar-menu` 可见四类分组与禁用原因；点击 API 可触发交互/商店/互动行为

## M23 i18n 全量改造（嵌入 zh-cn/en + 语言包插件化）
- [x] `Core/I18n`：三层来源（嵌入/插件目录/补丁包）+ 回落链（当前→en→zh-cn）+ missing-key 审计
- [x] `config.json ui_language`（null=跟随 OS）+ `GET /api/i18n`
- [x] C# UI/prompt/日志/API 文案全部入 `lang/zh-cn.json`、`lang/en.json`（嵌入资源）
- [x] Lua：`pet.t`/`pet.t_list`；注册 API 文案字段可省略走约定键；插件 `lang/` 目录 bare key 自动加前缀合并；补丁包完整 key 可覆盖任意插件文案
- [x] 全部存量插件（8 action + 8 interaction + 16 item + avatar pack 表情）双语化
- [x] 验收：双语冒烟 + ja 补丁包覆盖验证，missing_keys 全空

## M23.1 avatar 人设与人格台词入 pack lang
- [x] `assets/avatar/<pack>/lang/` 支持 `prompt.persona`（人设）与 `"global"` 段（人格台词供 core 脚本引用）
- [x] LLM 人设拼装：内置 → avatar → user_prompt（段落分隔）
- [x] 菜单人格台词/启动问候迁入 Kitsune pack lang；key 英文化（act_cute / pat_head）

## M23.2 体验收尾（TTS 语言过滤 + 商店窗纯样式 + 进度窗自适应）
- [x] TTS GetVoices 随 ui_language 过滤（回落全量），Edge 默认音色按语言
- [x] 商店/仓库 logo 与购买按钮改纯 GDI 样式绘制（删除 shop_logo/shop_buy.png 素材依赖）
- [x] 交互进度窗两行布局 + 宽度随内容自适应（英文修复）

## M24 代码注释英文化
- C#（30 文件）与 scripts/core（8 个 lua）注释全量翻英文；插件 plugin.lua（item 19 + avatar 19）双语注释（中文块+英文逐行对照）
- 约定：框架层注释一律英文；插件内容层注释双语（中文在前）
- 仓库窗 theme 对齐商店窗加高至 664（`inventory` 基础选择器）
- 验收：中文扫描（.cs/core lua）为空、构建 0 错误、API 冒烟通过

## M25 Lua 侧位置/系统信息/自动避让
- M25.1（已完成）：C# 暴露 pet.get_pos/set_pos/screen/screens/is_dragging/foreground_window/sys_info；Core/SystemProbe（cpu=GetSystemTimes 差值、ram=GlobalMemoryStatusEx，缓存快照）；POST /api/lua/eval + GET /api/sysinfo 调试端点；温度传感器明确搁置（WMI 台式机常无数据、LHM 需提权）
- M25.2（待做）：scripts/core/avoid.lua 自动避让前台窗口（pet.every 轮询 + 最小脱离位移 + 冷却 + 拖拽让位），avoid_* 配置键随之落地

## M26 移除 legacy vup 模式
- 删除 `assets/avatar/{Default,IDEL,MOVE}` 资源与 bin 输出副本；不再追踪 PNG 资源
- AvatarPaths.Resolve 改为 pack-only：配置 pack 缺失/为空时自动使用 `assets/avatar` 下第一个 pack；无 pack 时报错
- PetWindow 与 Animator 删去 `_isPackMode`/`displaySize=150` 分支；pack 加载无条件化；窗口尺寸永远跟随帧原大
- Animator 回落链 `variant → category/Nomal`，移除全局 `Default/Nomal` 终值
- 删除 `scripts/core/status_desc.lua`，清除 lang 中 legacy status_desc key
- 文档 GUIDE/AGENTS 同步为 pack-only 描述

## M27 数值扩展：饥饿/口渴 + 体力逻辑三分
- stats 4 项 → 6 项：新增 `hunger`（饱食）/`thirst`（水分），**越高越好**（0..100、tick 衰减 hunger×0.8/thirst×1.2、进食/饮水恢复、默认 80），旧存档缺键取默认值（kv stats JSON 无 schema 升级）
- 拆分：energy 只管疲劳（睡眠恢复/工作游戏消耗/sitting·sleeping·P0_sleep 等疲劳态）；hunger 由进食恢复（8 个食物 effects、eating 交互与 FOODS、P1_eat 阈值改 hunger<45、托盘喂食）；thirst 由饮品恢复（coffee/bubbletea effects 改 thirst、drinking_tea 候选加口渴权重、新增 self/drink 交互复用 action/drinking_tea 画面 + P1_drink 自治规则镜像 P1_eat 含 `_autonomy_parched` 抱怨路径）；feelinghigh 要求三项均高、feelingbad 任一极低触发；tick 好感自然增长追加 hunger/thirst>=40 门槛、working 活动附加饥渴消耗、P5_work 追加饥渴>=30 门槛
- C#：Stats 属性+Apply+Snapshot×2、Persistence.LoadState、StatsPost、Shop/Interaction EffectOrder、ResetStats、LlmClient stats_line（+2 占位符）、状态卡 StatusCardData/StickyNoteRenderer +2 bar、theme.css card 192→240 + `.bar.hunger/.bar.thirst` 配色
- i18n：stat.hunger/stat.thirst（zh 饱食/水分、en Food/Water）+ prompt.stats_line；drinking_tea lang 补 drink 交互文案（title/start_say.*/end_say.*/interrupt_say/parched_say/drink_say.*）
- **验收**：构建 0 警告；/api/stats 含新键可写；use onigiri→hunger+15、use coffee→thirst+8；P1_drink 自动喝 bubbletea/coffee 走 action/drinking_tea 画面、无饮品时 parched 抱怨置 flag；P1_eat hunger 驱动回归；低 thirst 时状态机自动选 drinking_tea；重启持久化回读正确；missing_keys 空；状态卡 6 bar 截图核对

## M28 对话窗口：气泡随宽自适应 + 气泡复制按钮
- 气泡 `max-width`(320) 按「参考尺寸边距」约定换算为恒定侧边距 128（参考列表宽 448-320），窗口每加宽 1px 气泡跟随 1px：`BubbleMaxWidth=max(120, ListRect.Width-侧边距)`；仅宽度变化时 Relayout 重测量
- 复制按钮常显：持久消息（Id≠0）气泡下方内角落 14px 纯 GDI 图标（assistant 右下/user 左下），点击 Clipboard.SetText + 800ms 高亮反馈；`.{prefix}.bubble.copy` 选择器；命中区随 OnPaint 重建，按下跳过窗口拖动
- 调试：`HandleLogWindow` 加 copy action（两窗通用，`{"action":"copy","id":N}`）；state 加 `bubble_max_w`；ApiRequest.OptLong；i18n `api.copy_needs_id`/`api.msg_not_loaded`
- **验收**：resize 480→700 时 bubble_max_w 320→540、360 最小时 200 无异常；截图核对宽气泡+按钮；copy 后 Get-Clipboard 一致；未知 id 400；推送窗回归

## M29 对话/推送记录窗：去置顶 + 任务栏图标 + 最小化 + 记住关闭位置
- ChatLogWindow 基类两窗生效：删 `TopMost=true`、`ShowInTaskbar=true`、Icon=嵌入 icon_256x256.ico；Alt+Tab/任务栏点击最小化还原为系统行为
- 自绘最小化按钮（关闭 X 左侧，`.{prefix}.min` 选择器回落 close），点击 `WindowState=Minimized`
- 位置记忆：`config.json` 新增 `chat_window_x/y`、`push_window_x/y`；`FormClosing` 保存（覆盖 Application.Exit），最小化时取 `RestoreBounds.Location`（否则 -32000）；打开时多屏 sanity 检查（同 avatar 50×50 相交）后传 `startLocation`；只记位置不记尺寸
- 调试：`HandleLogWindow` 加 minimize/restore；state 加 `minimized/x/y`；`/api/config` 可见新键
- **验收**：move→close→open 坐标还原；最小化态 close 存 RestoreBounds；推送窗同套；config.json 磁盘值正确；missing_keys 空

## M30 对话窗：尺寸记忆 + 滚动条拖动 + 缩放滚动修复 + 回到底部按钮
- 尺寸记忆（仅对话窗）：`chat_window_w/h` 入 config，`FormClosing` 随位置一起存（最小化态取 `RestoreBounds.Size`），打开传 `startSize`（clamp ≥360×480）；`SaveWindowPos`→`SaveWindowRect`
- 滚动条可拖动（基类两窗）：thumb 拖拽（`_scrollGrabOffset` 比例映射）+ track 点击翻页；命中优先级 close/min/copy/send → to-bottom → 滚动条 → 窗口拖动
- 修 M28 回归「改宽度跳顶」（已记 ISSUE.md）：OnResize 在 Relayout 后用失效高度 clamp 把 `_scroll` 钳到 0 → 改为 `_pendingResize`（贴底/比例）在 OnPaint 重测后恢复；仅高度变化分支保留 clamp
- 「回到底部」图标按钮钉在滚动轨道正下方（轨道缩短让位）：纯 GDI 双下箭头+底线，`.{prefix}.scroll.bottom` 选择器，点击 `StickToBottom` 保留已翻页历史；调试 `to_bottom` action 两窗通用
- **验收**：构建 0 警告；尺寸/位置 close→open 全还原且落盘；贴底 resize 双向精确保持；中部按比例恢复（误差 1px）；to_bottom 推送窗生效；截图核对图标渲染；copy/minimize/restore 回归；missing_keys 空
