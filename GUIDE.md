# GUIDE - 桌宠项目目标

## 项目概述
Windows 平台桌面宠物，支持 TTS 语音、接入 OpenAI 兼容 LLM endpoint 进行对话，具备数值养成系统与 Lua 脚本扩展能力。

## 技术栈
- **语言/框架**: C# + WinForms (.NET 8)
- **Lua 嵌入**: MoonSharp
- **持久化**: SQLite
- **TTS**: System.Speech (SAPI) 本地引擎 + Edge-TTS 在线神经音色（`tts_engine` 配置 sapi/edge，edge-tts 协议免 key），抽象 ITtsEngine 接口
- **LLM**: OpenAI 兼容 endpoint（可配置 base_url，兼容 hermes/openclaw）
- **发布**: `dotnet publish -r win-x64 --self-contained` 单文件

## 主要功能
- 桌面透明异形窗口：可拖动位置、可置顶/隐藏、右键功能菜单
- 数值系统：`体力` / `心情` / `等级+经验` / `好感度` / `金钱`；energy/mood/favorability 内部按 double 计算，显示时 floor 为 int
- 交互系统：打工/休息/娱乐，Lua `register_interaction` 注册（requires 道具/等级/状态/flag 前置），读条执行，可标记 `interruptible`——打断按经过时间比例结算并附加 `interrupt_penalty`
- 商店/仓库：Lua `register_shop_item` 注册（food 入仓库投喂 / gift 购买即生效可触发动画 / tool 作前置），仓库持久化于 SQLite inventory 表
- 交互对话：支持 `start_say`/`start_emotion`（开始时本地即时触发）、`end_say`/`end_emotion`（完成时按 `interaction_llm_ratio` 可能走 LLM，失败回落本地）、`interrupt_say`/`interrupt_emotion`（打断时本地即时触发）；旧 `say` 字段等价于 `end_say`
- 脚本组织：`scripts/` 按目录分域（`core/` 框架、`shop/` 商品）；每个动作/交互是一个插件包，放在 `assets/avatar/<pack>/action/<name>/plugin.lua` 或 `assets/avatar/<pack>/interaction/<name>/plugin.lua`，与美术资源同目录；一行为一文件，**每个脚本文件头部必须有注释块**（用途/内容/依赖）
- 状态机：数值 + flag 组合驱动不同 status；每个 `action/<name>/plugin.lua` 通过 `register_action_candidate` 向核心状态机注册候选（score/mood/say/cooldown）；`get_status` 只从 `action/*` 中按 sticky+jitter+冷却 选最高分；mood 变化弹心情图标，say 由 C# StateMachine 在状态切换/停留闲聊时按配置概率弹气泡
- tick 衰减：C# 每 30s 触发 `tick` 事件，Lua `tick_enhanced.lua` 接管非线性衰减、时段倍率、当前状态活动修正、好感度自然增长；避免与 C# 硬编码衰减叠加
- 动画：两段式状态 `<category>/<variant>`（如 `Default/Nomal`），直接映射 avatar 目录结构
- Avatar pack：config.json `avatar_pack`（默认 Kitsune，空值回落 legacy 根 assets/avatar）。pack 根约定：`action/<动作>/` 状态机可随机选择的主体帧 + `plugin.lua`（注册该动作的状态描述/心情图标偏移/状态机候选/comfort 等 autonomy 选项），`interaction/<动作>/` 只能由交互/商店/autonomy 显式触发的主体帧 + `plugin.lua`（注册 `register_interaction`、状态描述/偏移、autonomy 规则/选项），`action/<动作>/diff/<表情>/` 面部表情差分（预留），`expression/*.png` 心情图标（`序号_名字.png`），`avatar_rule.lua` pack 级资源清单/hook（仅注册默认状态与表情清单）
- 显示尺寸：pack 模式不缩放（窗口随帧原大，如 386×386）；legacy 模式缩放到 150
- 心情图标：原始尺寸直绘独立小窗（无气泡壳），默认锚宠物右上角外侧，按 `pet.register_expression_offset(action, dx, dy)` 逐动作补偿（主体在帧内偏移时收敛间距），3s 自动消失；来源：状态机 mood / LLM emotion 字段 / Lua `pet.show_expression` / `POST /api/expression`
- 资源：VPet 风格 PNG 序列帧（1000×1000 RGBA），帧时长编码在文件名 `名字_序号_时长ms.png`
- 帧加载：按需加载当前动画（全量预载约需 11GB 内存，不可行），解码缩放至显示尺寸缓存，切换动画释放旧帧
- Lua 扩展：递归加载 `scripts/` 核心框架 + pack 根 `avatar_rule.lua` + `assets/avatar/<pack>/action/**/*.lua` + `assets/avatar/<pack>/interaction/**/*.lua`；`register_action_candidate` / `Autonomy.register_rule` / `Autonomy.register_option` 提供插件化扩展点
- Lua 扩展：递归加载 `scripts/` 核心框架 + pack 根 `avatar_rule.lua` + `assets/avatar/<pack>/action/**/*.lua` + `assets/avatar/<pack>/interaction/**/*.lua`；`register_action_candidate` / `Autonomy.register_rule` / `Autonomy.register_option` 提供插件化扩展点
- 持久化：SQLite，可清理、可导入导出（带 schema 版本）
- LLM 对话：JSON 格式输出（reply/emotion/status_hint/action），字数限制，本地 JSON 缓存对话；系统提示人设段可由 config.json `user_prompt` 自定义
- LLM 双模式（config.json `api_mode`）：`chat`（默认，chat/completions 无状态，每次全量发本地 20 条历史）；`responses`（hermes API Server /v1/responses，会话由服务端按 `conversation` 名维持——SQLite 持久化重启不丢，客户端每次只发 instructions+新输入，404 自动回落 chat 模式并记日志；本地 ChatCache 仍记录作审计/降级）
- Hermes 消息网关推送：`Core/HermesListener` 在 `127.0.0.1:12640` 监听 `POST /notify`，把 Hermes agent/cron/后台任务的文字通知转成桌宠气泡 + 表情 + TTS，并触发 Lua `hermes` 事件；token 用 DPAPI 加密，托盘菜单可复制
- LLM 上下文：请求携带当前动画 status（Lua `register_status_desc` 可提供中文描述）+ 数值快照（体力/心情/好感 100 上限、经验/等级/金钱），status_hint 候选列表附描述；emotion 候选来自 avatar_rule.lua 注册的表达式清单
- LLM 字段容错：status_hint/emotion 经 `MatchKey` 匹配（剥离括号描述后缀），防模型照抄 "key(描述)"（见 ISSUE.md）
- TTS：SAPI 朗读 LLM 回复，抽象 ITtsEngine 接口；音色可选（config.json `tts_voice` / 托盘 / API）
- TTS 文本过滤管线：原文 → config `tts_strip_pattern` 正则 → Lua `filter_tts(text)`（示例实现 emoji 剔除）→ TTS
- 悬停状态卡：悬停 `hover_card_delay_ms`（默认 800ms）显示 Lv + 体力/心情/好感/经验状态条；便贴纸主题
- 显示时长配置：对话气泡 `bubble_duration_scale/_min/_max`（默认 字数/5×1.0，clamp 3~12s）；心情图标 `expression_duration_sec`（默认 3s，Lua/API 调用点传参优先）；`max_bubble_chars`（默认 200，超长自动截断并记日志）
- UI 主题系统：`themes/<name>/theme.css` + PNG 素材（轻量 CSS 子集 + 九宫格），`ui_theme` 配置可换肤，渲染接口 `IStatusCardRenderer` 预留扩展
- 右下角系统托盘

## 关键设计决策
1. 状态机规则在 Lua 中，输出两段式 status `category/variant`；回落链：`variant → Nomal → Default/Nomal`
2. LLM 输出强制 JSON schema，解析失败重试 1 次，再失败正则兜底提取纯文本（hermes agent 实测可严格遵守 JSON 指令）
3. API key 使用 Windows DPAPI (ProtectedData) 加密存储
4. 动画帧时长逐帧解析自文件名（默认 125ms），数字子目录按序拼接为单段动画
5. Lua 沙箱禁用 os/io，仅暴露 pet.* API；取字符码用 `pet.char_code`（MoonSharp `string.byte` 对非 Latin-1 字符不可靠，见 ISSUE.md）
6. 远端会话模式：hermes 的 system prompt 经 Responses API `instructions` 字段传入（叠加在 agent 核心提示之上），会话名 `conversation` 配置默认 `desq`，改名即开新会话
7. avatar 初始状态由 pack 的 `avatar_rule.lua` 经 `pet.set_default_status` 注册（而非硬编码）；每个 `action/<name>/plugin.lua` 与 `interaction/<name>/plugin.lua` 自行注册状态描述/心情偏移/候选/交互，新增动作只需新增目录
8. 状态机评分制：每个 `action/<name>/plugin.lua` 通过 `register_action_candidate` 注册候选，候选 score 函数累加 stats/flags 系数 + 时段权重 + 冷却惩罚 → 核心框架再加 sticky 当前状态加成 + jitter 随机抖动 → 取最高分；台词池按好感度分层（default/know/friend/love），由 C# 在状态切换/闲聊冷却时按概率触发，避免 Lua 纯函数中产生副作用
9. tick 衰减交棒 Lua：C# 仅触发 30s 一次的 `tick` 事件，由 `tick_enhanced.lua` 完成非线性衰减、时段倍率、活动修正、好感度自然增长；energy/mood/favorability 内部用 double，只在显示/API 层 floor 为 int
10. Lua 运行环境：本工程 MoonSharp 实例中 `ipairs`/`pairs` 在函数内会报 "attempt to call a nil value"（numeric for 正常），脚本内统一用 numeric for（见 ISSUE.md）
11. 自主决策：`autonomy.lua` 提供引擎，监听 `tick` 事件；具体规则/选项由各个 `interaction/<name>/plugin.lua` / `action/<name>/plugin.lua` 通过 `Autonomy.register_rule` / `Autonomy.register_option`（flag=`comfort`/`bored`/`work`）注册；优先级按 `priority` 排序；交互完成后清空 StateMachine 抑制，让状态机立即切回 `action/*`，避免停在交互图片上
12. Hermes 消息推送：deskq 作为被动接收端，`Core/HermesListener` 默认监听 `127.0.0.1:12640`，config `hermes_bind` 可改为 `+` 或具体 IP 以暴露到局域网（Windows 需 URL ACL）；`/health` 返回版本与 `max_text_length`，`/manifest` 返回表情/动作/交互清单，供 skill 版本协商与本地缓存更新；`/notify` 校验 token、限速、body 大小限制；UI 线程统一用 `Form.Invoke` 串行处理，避免与状态机/动画/气泡并发冲突
13. 右键菜单与悬浮窗跟随：avatar 上右键弹出 `AvatarMenuService` 菜单，按「交互类 / 商店 / 对话 / 互动行为」分组，数据实时来自 `InteractionService` / `ShopService` / 托盘脚本菜单注册表；气泡、心情图标、悬停状态卡、交互读条窗都订阅 `PetWindow.Move` 实现拖动跟随；所有辅助悬浮窗都设置 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`，防止在对话框输入时抢焦点
14. 物品插件化：`assets/item/<kind>/<id>/plugin.lua`（kind ∈ food/gift/tool，与目录分组一致）+ 可选 `icon.png`；`pet.register_shop_item` 扩展 `emotion`（使用时心情图标）与 `on_buy`/`on_use` 回调；id/kind 与目录名不一致记 WARN；新增物品 = 新建目录，零 core 改动
15. 商店界面主题化自绘：`Ui/ShopWindow`（1280×640）参照 ref/shop_icon_ui 预览图实现，是项目第一个**需要焦点**的交互窗口（悬浮窗均为 NOACTIVATE）；布局/颜色/素材全部走 theme.css `shop.*` 选择器（与状态卡共用 Themes 体系，随 `ui_theme` 换肤）；物品图标复用 `ShopItemDef.IconPath`；分类 Tab + 滚轮滚动 + 右侧详情面板 + 购买按钮（pressed/disabled 态）均为 GDI+ 自绘
16. 物品网格窗口基类：商店窗与仓库窗（`Ui/InventoryWindow`）共享 `Ui/ItemGridWindow` 基类，主题选择器按前缀读取、缺失回落 `shop.*`（logo/buy 图等带文字的窗口专属素材不回落）；仓库窗徽标为数量 ×N、按钮为「使用」（仅 food 显示，tool 隐藏）、条目用完即从网格消失；两窗订阅 `Inventory.Changed` 自动刷新
17. 对话记录查看：`Ui/ChatLogWindow` 竖窗聊天气泡风（assistant 左/user 右）；`dialogue_log` 全文存储（硬上限 65535 字符，气泡的 max_bubble_chars 仅截断显示文本），`ReadDialogue` 按 beforeId 分页、固定返回 id 升序；窗口首载 50 条贴底、滚顶自动翻页（保持视口不跳）、订阅 `DialogueAppended` 实时刷新
18. 推送记录：hermes `/notify` 校验通过后入库 `push_log(id/ts/text/emotion/tts)`（只记成功推送）；日志查看窗口数据源泛化为 `LogSource`（标题/取页/映射/订阅注入），对话记录与推送记录共用 `ChatLogWindow` 实现；推送记录全部左侧气泡、时间戳后附 emotion/TTS 标记
19. MCP 服务：agent 双向接口走标准 MCP（Streamable HTTP），但以 **Python sidecar**（`integrations/mcp/desq-pet/server.py`，mcp SDK 2.0 MCPServer）而非 C# 进程内实现——官方 C# SDK 的 HTTP 托管须引入 ASP.NET Core 运行时（部署降级），sidecar 把 16 个工具翻译到现有 Debug API，C# 零新框架依赖；deskq 经 `McpSidecar` 拉起子进程并注入环境变量（bind/port/api_base/token，token 复用 hermes_token），Job Object 保证随主进程回收；推送统一管线 `PetWindow.HandleNotify` 供 hermes `/notify` 与 MCP 共用；原 12640 `/notify` 保留给 cron/哑客户端
20. 对话窗口：`Ui/ChatWindow` 继承 `ChatLogWindow` 复用日志渲染/分页/主题，主题选择器按 `prefix` 区分（chatlog=推送记录/chat=对话），theme 中布局绝对值解释为「参考尺寸边距」使窗口可八向拖缩放（WM_NCHITTEST 原生处理）；输入区用真实多行 TextBox（无边框盖在自绘底框上）而非全自绘，换取 IME/选中/剪贴板正确性；发送管线用户消息**先入库即时显示**再请求 LLM（`ApplyChatResult` 拆为 AppendUserMessage/ApplyAssistantReply），「思考中」占位为窗口内伪消息（不入库、400ms 点点动画），发送键位 `chat_send_shortcut` 可配（enter/ctrl_enter）
21. Lua 持久 KV 走**独立 `pet.store_*` API** 而非把 `pet.set_num` 改持久——nums 的存量语义是冷却时间戳等临时态（`_last_*`/`_autonomy_*`），改语义会让 hold 锁/计时跨重启残留；store 值带类型前缀（`n:`/`s:`）存 `PetContext.Store`，与 flags 共用 SaveState/LoadState 生命周期（30s 定时+退出），key ≤64 字符、string ≤4096 防滥用
22. Lua 事件循环/自定义状态机：定时器用 **LuaHost 内置 250ms WinForms Timer 泵**（UI 线程与 Lua 同线程，无并发）暴露 `pet.after/every/cancel_timer`；自定义 FSM 用**纯 Lua 框架**（`scripts/core/fsm.lua` + `events.lua`）而非 C# 实现——接管用 flag `_fsm_active` 让位协议（state.lua/autonomy 主动休眠），**不覆盖 `get_status` 全局函数**，stop 时刷新主状态机冷却（`_last_<status>` + `_autonomy_last_any`）；这样短期演出和长期替代日常状态机共用一套框架，交还后评分制无缝恢复

## 目录结构
```
desq/
├─ Core/          PetWindow / Animator / Stats / StateMachine / TrayService / Persistence / ExpressionService / AvatarPaths / BubbleService / DebugApi / HermesListener
├─ Scripting/     LuaHost / pet.* API
├─ Llm/           LlmClient / DialogueSchema / ChatCache
├─ Tts/           ITtsEngine / SapiTts / EdgeTts
└─ assets/avatar/<pack>/action/<动作>/plugin.lua + *.png            # 状态机动作插件
└─ assets/avatar/<pack>/interaction/<动作>/plugin.lua + *.png     # 交互动作插件
└─ assets/avatar/<pack>/expression/*.png                         # 心情图标
└─ assets/avatar/<pack>/avatar_rule.lua                            # pack 级 hook
└─ assets/item/<kind>/<物品>/plugin.lua + icon.png(可选)          # 物品插件（food/gift/tool 分组）
```

## 资源说明
- 占位资源来自 `ref/0000_core/pet/vup`（VPet 风格），拷贝子集：Default / IDEL / MOVE(walk.left, walk.right)
- 目录约定：`<category>/<variant>/[数字子目录/]名字_序号_时长ms.png`
- info.lps（VPet 分层动画描述）暂不解析，预留

## 里程碑
- M1 骨架：透明窗 + PNG 动画 + 拖动/置顶/托盘
- M2 数值+Lua：Stats、Lua 沙箱、状态机脚本化、右键菜单注册
- M3 持久化：SQLite、导入导出
- M4 LLM+TTS：对话气泡、JSON schema、SAPI 朗读
- M4.5 调试 API：localhost HTTP 接口供 agent 自动化测试（详见 DBGAPI.md）

## 风险排序
1. 透明窗点击穿透与拖动手感
2. LLM JSON 格式稳定性
3. Lua 沙箱边界
