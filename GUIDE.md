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
- 脚本组织：`scripts/` 按目录分域（core/ 状态机+TTS过滤+状态描述+tick，shop/ 商品，interactions/ 交互），一行为一文件，**每个脚本文件头部必须有注释块**（用途/内容/依赖）
- 状态机：数值 + flag 组合驱动不同 status，规则由 Lua 脚本定义；`get_status` 返回 `{status=, mood=, say=}`，只从 `action/*` 中选择，支持时段权重、冷却机制、好感度分层台词；mood 变化弹心情图标，say 由 C# StateMachine 在状态切换/停留闲聊时按配置概率弹气泡
- tick 衰减：C# 每 30s 触发 `tick` 事件，Lua `tick_enhanced.lua` 接管非线性衰减、时段倍率、当前状态活动修正、好感度自然增长；避免与 C# 硬编码衰减叠加
- 动画：两段式状态 `<category>/<variant>`（如 `Default/Nomal`），直接映射 avatar 目录结构
- Avatar pack：config.json `avatar_pack`（默认 Kitsune，空值回落 legacy 根 assets/avatar）。pack 根约定：`action/<动作>/` 状态机可随机选择的主体帧、`interaction/<动作>/` 只能由交互/商店/autonomy 显式触发的主体帧、`action/<动作>/diff/<表情>/` 面部表情差分（预留，与主体帧一一叠加，暂不渲染）、`expression/*.png` 心情图标（`序号_名字.png`）、`avatar_rule.lua` pack 资源清单/hook（注册默认状态/表情清单/状态描述/per-action 心情图标偏移）
- 显示尺寸：pack 模式不缩放（窗口随帧原大，如 386×386）；legacy 模式缩放到 150
- 心情图标：原始尺寸直绘独立小窗（无气泡壳），默认锚宠物右上角外侧，按 `pet.register_expression_offset(action, dx, dy)` 逐动作补偿（主体在帧内偏移时收敛间距），3s 自动消失；来源：状态机 mood / LLM emotion 字段 / Lua `pet.show_expression` / `POST /api/expression`
- 资源：VPet 风格 PNG 序列帧（1000×1000 RGBA），帧时长编码在文件名 `名字_序号_时长ms.png`
- 帧加载：按需加载当前动画（全量预载约需 11GB 内存，不可行），解码缩放至显示尺寸缓存，切换动画释放旧帧
- Lua 扩展：递归加载 scripts 目录，注册功能/操作与状态机规则
- Lua 扩展：递归加载 scripts 目录，注册功能/操作与状态机规则
- 持久化：SQLite，可清理、可导入导出（带 schema 版本）
- LLM 对话：JSON 格式输出（reply/emotion/status_hint/action），字数限制，本地 JSON 缓存对话；系统提示人设段可由 config.json `user_prompt` 自定义
- LLM 双模式（config.json `api_mode`）：`chat`（默认，chat/completions 无状态，每次全量发本地 20 条历史）；`responses`（hermes API Server /v1/responses，会话由服务端按 `conversation` 名维持——SQLite 持久化重启不丢，客户端每次只发 instructions+新输入，404 自动回落 chat 模式并记日志；本地 ChatCache 仍记录作审计/降级）
- LLM 上下文：请求携带当前动画 status（Lua `register_status_desc` 可提供中文描述）+ 数值快照（体力/心情/好感 100 上限、经验/等级/金钱），status_hint 候选列表附描述；emotion 候选来自 avatar_rule.lua 注册的表达式清单
- LLM 字段容错：status_hint/emotion 经 `MatchKey` 匹配（剥离括号描述后缀），防模型照抄 "key(描述)"（见 ISSUE.md）
- TTS：SAPI 朗读 LLM 回复，抽象 ITtsEngine 接口；音色可选（config.json `tts_voice` / 托盘 / API）
- TTS 文本过滤管线：原文 → config `tts_strip_pattern` 正则 → Lua `filter_tts(text)`（示例实现 emoji 剔除）→ TTS
- 悬停状态卡：悬停 `hover_card_delay_ms`（默认 800ms）显示 Lv + 体力/心情/好感/经验状态条；便贴纸主题
- 显示时长配置：对话气泡 `bubble_duration_scale/_min/_max`（默认 字数/5×1.0，clamp 3~12s）；心情图标 `expression_duration_sec`（默认 3s，Lua/API 调用点传参优先）
- UI 主题系统：`themes/<name>/theme.css` + PNG 素材（轻量 CSS 子集 + 九宫格），`ui_theme` 配置可换肤，渲染接口 `IStatusCardRenderer` 预留扩展
- 右下角系统托盘

## 关键设计决策
1. 状态机规则在 Lua 中，输出两段式 status `category/variant`；回落链：`variant → Nomal → Default/Nomal`
2. LLM 输出强制 JSON schema，解析失败重试 1 次，再失败正则兜底提取纯文本（hermes agent 实测可严格遵守 JSON 指令）
3. API key 使用 Windows DPAPI (ProtectedData) 加密存储
4. 动画帧时长逐帧解析自文件名（默认 125ms），数字子目录按序拼接为单段动画
5. Lua 沙箱禁用 os/io，仅暴露 pet.* API；取字符码用 `pet.char_code`（MoonSharp `string.byte` 对非 Latin-1 字符不可靠，见 ISSUE.md）
6. 远端会话模式：hermes 的 system prompt 经 Responses API `instructions` 字段传入（叠加在 agent 核心提示之上），会话名 `conversation` 配置默认 `desq`，改名即开新会话
7. avatar 初始状态由 pack  的 `avatar_rule.lua` 经 `pet.set_default_status` 注册（而非硬编码）；pack 资源相关 hook 集中该文件
8. 状态机评分制：每个候选动作独立算分（累加 stats/flags 系数 + 时段权重 + 冷却惩罚）→ 加上 sticky 当前状态加成 → 加上 jitter 随机抖动 → 取最高分；台词池按好感度分层（default/know/friend/love），由 C# 在状态切换/闲聊冷却时按概率触发，避免 Lua 纯函数中产生副作用
9. tick 衰减交棒 Lua：C# 仅触发 30s 一次的 `tick` 事件，由 `tick_enhanced.lua` 完成非线性衰减、时段倍率、活动修正、好感度自然增长；energy/mood/favorability 内部用 double，只在显示/API 层 floor 为 int
10. Lua 运行环境：本工程 MoonSharp 实例中 `ipairs`/`pairs` 在函数内会报 "attempt to call a nil value"（numeric for 正常），脚本内统一用 numeric for（见 ISSUE.md）
11. 自主决策：新增 `autonomy.lua` 监听 `tick` 事件，按「困了睡 / 饿了吃 / 缺钱打工 / 低落自我安慰 / 无聊找事做」优先级触发读条交互（失败才回落瞬时 action 切换）；启动时先进入全局冷却（`autonomy_cooldown_sec`），避免开机即决策；用 `pet.is_interacting()` 守卫避免踩读条动画；食物从仓库现有存货中随机挑选；状态机冷却惩罚仅对「非当前状态」生效，避免无限乒乓切换；交互完成后置 `_autonomy_return_idle`，状态机下一 eval 切回 `action/standing`

## 目录结构
```
desq/
├─ Core/          PetWindow / Animator / Stats / StateMachine / TrayService / Persistence / ExpressionService / AvatarPaths
├─ Scripting/     LuaHost / pet.* API
├─ Llm/           LlmClient / DialogueSchema / ChatCache
├─ Tts/           ITtsEngine / SapiTts / EdgeTts
└─ assets/avatar/<pack>/action/<动作>/ + expression/ + avatar_rule.lua   # pack 结构；legacy 根为 <category>/<variant>/*.png（vup 资源子集）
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
