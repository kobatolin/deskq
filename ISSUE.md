# ISSUE - 问题记录

> 格式：`[日期] 标题` → 现象 / 原因 / 解决方案 / 状态

[2026-08-29] 交互结束后桌宠停在 interaction 画面直到全局冷却过期
- 现象：交互（读条）完成后，桌宠不切换回正常 action，保持交互时的动画最长约 60 秒
- 原因：`InteractionService.FinishActive` 虽已 `SuppressFor(Zero)` + `Evaluate()` 交还状态机，但 `Evaluate` 内的 C# 全局冷却（`state_switch_cooldown_sec`，默认 60s）会拦截切换（交互开始走手动 `SetStatus`，不刷新 `_lastSwitchAt`，冷却窗口可能仍在）；autonomy 路径下 `_autonomy_return_idle` 还会先在 `get_status` 里被消费、随后切换被冷却拦住，回 idle 机会被白吞
- 解决方案：`StateMachine.Evaluate(bool ignoreGlobalCooldown = false)`；`FinishActive` 改调 `Evaluate(ignoreGlobalCooldown: true)`——交互本身已独占整个 duration，结束边界是天然决策点，绕过冷却一次；切换成功后 `_lastSwitchAt` 照常刷新，后续冷却语义不变
- 状态：已修复（构建 0 警告；冷却窗口内完成短交互后立即切回 action/* 验证通过）

[2026-08-29] 决策权分散：状态切换冷却记账多处重复、Stats.Changed 逐次全量评分
- 现象（静态 review 发现，非线上 bug）：①`_last_<status>` 冷却在 state.lua（status_changed 处理器）、autonomy.lua（`mark_status_cooldown`）、fsm.lua（stop 刷新）三处手写，根因是 Lua 侧 `pet.set_status` 不触发 `status_changed`；②`_fsm_active` 与 `_autonomy_hold_until` 两个让位检查在 state.lua 和 autonomy.lua 各抄一份；③`Stats.Changed` 每次 setter 直接触发 `Evaluate`，`tick_enhanced` 每 30s 的 2~3 次 `add_stat` 造成 2~3 次全量 Lua 评分，且首次评分读到「energy 已更新、mood 未更新」的撕裂快照；④`LuaHost.EvalStatus` 保留已死代码的 string 兼容返回
- 解决方案：①`status_changed` 发射点下沉到 `Animator.StatusChanged` 咽喉点（一切成功切换——自动/手动/Lua set_status/交互/商店/API——都触发），`mark_status_cooldown` 及 3 个插件调用全删，fsm.lua stop 只保留 `_autonomy_last_any` 重启；②抽出共享闸门 `Autonomy.decision_blocked()`（`_fsm_active` or hold 锁），state.lua 与 autonomy 主循环共用，is_interacting/全局冷却保持 autonomy 独有；③`Stats.Changed` 经 1s 去抖定时器合批后 Evaluate，Stats 五个 setter 加「clamp 后值未变不发 Changed」guard；④EvalStatus 只认 table 返回
- 语义变化（已确认接受）：手动/交互/API 切换现在也写 `_last_<status>`，带 `cooldown_sec` 的 candidate（eating 120s、sleeping/napping 300s）在手动使用后同样进入冷却；C# 侧 `_lastSwitchAt` 全局冷却语义不变
- 状态：已修复（构建 0 警告；/api/animation 手动切换后 `_last_action/sitting` 自动记账、`apply_fallback` 自动记账+hold、Fsm start/stop 闸门与 `_autonomy_last_any` 刷新、hold 锁期间 /api/state/eval 早退均验证通过；/api/i18n 无 missing-key）

[2026-08-28] MCP 局域网访问返回 421 Invalid Host
- 现象：局域网中的 MCP 调用方访问 `http://<deskq-host>:12641/mcp` 时返回 `421 Invalid Host`，提示 Host header must be localhost:12641 or 127.0.0.1:12641
- 原因：`integrations/mcp/desq-pet/server.py` 调用 `mcp.streamable_http_app(json_response=True, stateless_http=True)` 时未传 `host`，MCP Python SDK 默认使用 `127.0.0.1`，并为 localhost 监听自动开启 DNS rebinding 保护，只允许 `127.0.0.1:*` / `localhost:*` / `[::1]:*` 的 Host 头；虽然 `Core/McpSidecar.cs` 已通过 `DESKQ_MCP_BIND` 把实际监听地址（如 `0.0.0.0` 或具体 LAN IP）注入 sidecar，但 Python 侧未将该地址同步给 SDK
- 解决方案：在 `server.py` 中调用 `mcp.streamable_http_app(..., host=BIND)`，让 SDK 的 DNS rebinding 保护与 `DESKQ_MCP_BIND` 保持一致；局域网暴露时不再强制 localhost-only 保护
- 状态：已修复

[2026-08-26] i18n 插件 lang 目录被 Animator 当作帧目录，avatar 不可见
- 现象：i18n 改造后 avatar 本体消失（心情图标/气泡正常），状态停在 Default/Nomal、窗口保持 150×150 不随帧尺寸
- 原因：插件语言目录 `assets/avatar/<pack>/{action,interaction}/<name>/lang/` 位于动画变体目录内；`Animator.LoadFrames` 把除 `diff` 外的所有子目录当作子动画段（非纯数字命名时随机选一），可能选中 `lang/`（只有 JSON 无 PNG）→ 帧列表为空 → `SetStatus` 失败 → 停在无帧的默认状态。`TrayService` 状态测试菜单同样把 pack 根的 `lang/` 列为伪状态分类
- 解决方案：Animator 保留目录升级为集合 `ReservedDirs = {diff, lang}`（大小写不敏感）；TrayService 分类扫描跳过 `lang`。**教训：插件机制新增目录约定时必须同步检查 Animator/TrayService 的目录扫描**
- 状态：已修复（`/api/state` status=action/*、窗口随帧尺寸恢复、菜单无 lang 伪项）

[2026-08-25] 对话窗口焦点被动作/交互/心情气泡/托盘右键切走
- 现象：在对话窗输入时，状态机气泡、心情图标、交互读条弹出，或托盘右键菜单关闭后，输入焦点丢失
- 原因：**两层**。①`PetWindow` 缺 `WS_EX_NOACTIVATE`——全项目唯一常驻可激活窗口，点击 avatar 与 ContextMenuStrip 关闭的焦点回落都把焦点钉在它上面。②（更深的主因）所有悬浮窗构造函数里的 **`TopMost = true` 属性**：WinForms 在 `CreateHandle()` 时经 `Form.set_TopMost` → `SetWindowPos(HWND_TOPMOST)` 且**不带 `SWP_NOACTIVATE`**，同步激活窗口——`ShowWithoutActivation + WS_EX_NOACTIVATE` 都挡不住这个内部调用。定位过程：`Core/FocusWatch`（前台窗口切换监视，DebugLog module=focus）抓到现场 `ChatWindow -> BubbleForm`，再给 BubbleForm 挂 `WM_ACTIVATE` 打印托管调用栈，栈顶直指 `Form.set_TopMost`
- 解决方案：①PetWindow 加 `WS_EX_NOACTIVATE`；avatar/托盘菜单 `Opening` 记录前台是否对话窗（`CaptureMenuFocus`）、`Closed` 按记录 `Activate()` 还给它（`RestoreMenuFocus`）。②**全项目禁用 `Form.TopMost` 属性**：四个悬浮窗（BubbleForm/IconForm/ProgressForm/StatusCardForm）与 PetWindow 的置顶改走 `CreateParams` 加 `WS_EX_TOPMOST` 样式；运行时切换用 `NativeMethods.SetTopMostNoActivate`（手动 SetWindowPos 带 SWP_NOACTIVATE），PetWindow 置顶状态由 `_topMost`/`TopMostCurrent`/`SetTopMost` 自维护（TrayService 与 `/api/window` 同步改道）
- 状态：已修复（用户确认打字不再被打断；触发期间 FocusWatch 零焦点切换记录）

[2026-08-25] 对话窗口拖动缩放时白色闪烁
- 现象：拖动边缘缩放对话窗时，输入区与窗口边缘可见白色闪烁
- 原因：三重叠加——①ChatWindow 内的原生多行 TextBox 在 sizing loop 中直接上屏绘制，不经过父窗双缓冲，与父窗缓冲帧存在时序差（父窗无 `WS_EX_COMPOSITED`）；②`ChatLogWindow.OnPaint` 只填 `Width-1×Height-1` 圆角路径，`AllPaintingInWmPaint` 下后备缓冲不被预清，右/底 1px 露出未初始化白像素；③`OnResize` 每 tick `ApplyRegion()` 重建 Region 强制整窗立即重绘
- 解决方案：ChatWindow `CreateParams` 加 `WS_EX_COMPOSITED`（父子统一合成双缓冲）；OnPaint 开头 `g.Clear(_bg)`。**注意**：曾尝试把 Region/LayoutInput 延迟到 `ResizeEnd`，已回退——OnPaint 的自绘输入区/发送按钮按当前尺寸实时跟随，而原生 TextBox 与 Region 滞后会导致拖动中元素错位、越出绘制区、相互叠加，视觉问题比闪烁更严重；合成模式下每 tick 重建 Region 的代价可接受
- 状态：已修复（构建 0 警告，API 连续 resize 通过；视觉效果人工确认）

[2026-08-25] MoonSharp 回调返回 Void 导致 Lua 侧拿不到 nil
- 现象：`pet.store_get("不存在")`（未传 default）后 `tostring(...)` 报 "bad argument #1 to 'tostring' (value expected)"，且回调内后续语句中断
- 原因：CLR 委托声明了 `DynValue def` 参数，Lua 少传参时 MoonSharp 填 `DynValue.Void`；直接把它 return 给 Lua 等于返回**零个值**而非 nil，赋值/拼接行为异常
- 解决方案：返回前判断 `def.Type == DataType.Void ? DynValue.Nil : def`。**以后新增带可选参数的 pet.* API 都要做这层 Void→Nil 转换**
- 状态：已修复（store_get 无 default 时正确返回 nil，removed=true after=nil 日志验证）

[2026-08-24] MCP sidecar 在 deskq 被强杀后变孤儿进程占用端口
- 现象：`taskkill /F /IM desq.exe` 后 python sidecar 仍在运行、12641 端口被占；下次 deskq 启动 sidecar bind 失败（Errno 10048）退出
- 原因：sidecar 回收依赖 `OnFormClosing` → `McpSidecar.Dispose()`，强杀/崩溃走不到该路径。排查时另一坑：Microsoft Store Python 真实进程名是 `python3.13.exe`（`python` 是应用执行别名），`Get-Process python | Stop-Process` 杀不到，孤儿长期隐形存活
- 解决方案：`McpSidecar` 创建 KILL_ON_JOB_CLOSE Job Object 并把子进程 Assign 进去——父进程无论以何种方式退出，系统都会回收 Job 内进程；Dispose 仍保留优雅 Kill + 关闭 Job 句柄
- 状态：已修复（taskkill /F 实测：sidecar 随 deskq 退出、端口释放）

[2026-08-23] 对话日志中 LLM 长回复被截断为省略号
- 现象：对话记录窗口里，LLM 超长回复显示为 120 字符 + 「…」（与「日志全文存储」的设计预期不符）
- 原因：`DialogueSchema.Parse(content, maxReplyChars)` 在 **LLM 响应解析层**就把 reply 硬截断（`max_reply_chars` 默认 120），下游气泡/日志/上下文拿到的全是截断后文本。`max_reply_chars` 的本意是约束气泡与 TTS 长度，但气泡另有 `max_bubble_chars` 显示截断，存储层不应被波及。**历史已截断的日志无法恢复**（截断发生在入库前）
- 解决方案：`DialogueSchema.Parse` 移除截断（reply 全文返回）；TTS 朗读上限移到 `PrepareTtsText` 末尾按 `max_reply_chars` 截断；气泡显示仍由 `max_bubble_chars` 负责；日志仅受 `Persistence.DialogueMaxChars`=65535 硬上限约束。system prompt 的「回复不超过 N 字」提示保留（引导模型简短）
- 状态：已修复（real 模式实测：380 字回复完整入库，结尾无省略号）

[2026-08-23] 仓库窗错用商店素材（LOGO 显示「商店」、按钮显示「购买」）
- 现象：M13 仓库窗打开后标题区显示商店雨棚 LOGO，food 面板按钮是写着「购买」的图片
- 原因：`ItemGridWindow` 主题选择器前缀回落设计（`.inventory.*` 缺失回落 `.shop.*`）对 logo/buy 图也生效；这两张图带窗口专属文字，不能共享
- 解决方案：logo/buy 图改为只读本窗口前缀选择器、不回落；无素材时分别回落 TitleText（「仓库」文字）与 GDI 自绘按钮（ActionText「使用」）
- 状态：已修复（截图确认仓库窗显示「仓库」标题 + 橙色自绘「使用」按钮，商店窗图按钮回归正常）

[2026-08-23] 等级（level）不进数据库，重启后掉回 1 级
- 现象：通过 API 把 exp 升到 level 3 / exp 50，DB `kv.stats` 里已正确保存 `level:3`，但重启后 `/api/stats` 显示 level=1
- 原因：`Persistence.LoadState` 只恢复 energy/mood/favorability/exp/money，**漏读 `level`**；且 `Stats.Level` 是 `private set`，Persistence 想恢复也无法赋值。另有顺序隐患：若先恢复 exp，`Exp` setter 的升级循环会以默认 level=1 的 `ExpToNext=100` 误触发再升级
- 解决方案：`Stats.Level` setter 改 `internal`；`Persistence.LoadState` 先恢复 `level` 再恢复 `exp`；顺手给 `POST /api/stats` 加 `level` 写入（同样 level 先于 exp 赋值）便于调试
- 状态：已修复（实测：exp=350 → level 3/exp 50 落库；重启后恢复 level 3/exp 50；level=5+exp=520 → level 6/exp 20 升级循环正确）

[2026-08-22] 交互打断/完成后仍停在 interaction/* 图片
- 现象：交互被用户取消或自然完成后，宠物仍保持 `interaction/bath`、`interaction/walk` 等图片，不恢复状态机动作
- 原因：`InteractionService.Start` 期间调用 `_stateMachine.SuppressFor(duration)`，但 `FinishActive`（在 Cancel/Complete 时调用）只触发 `_stateMachine.Evaluate()`，没有取消抑制；`Evaluate()` 因 `DateTime.Now < _suppressUntil` 直接返回，状态机无法接管
- 解决方案：`InteractionService.FinishActive` 在 `Evaluate()` 前先调用 `_stateMachine.SuppressFor(TimeSpan.Zero)` 清空抑制
- 状态：已修复

[2026-08-22] 交互对话只有完成时一句 say
- 现象：交互开始和被打断时没有气泡/心情反馈，只有完成后才弹出一句 say；体验单调
- 原因：`InteractionDef` 只支持单个 `say`，`InteractionService` 只在 Tick 完成时调用 `RouteSay`
- 解决方案：把交互对话拆为三阶段字段：`start_say/start_emotion`（开始本地即时）、`end_say/end_emotion`（完成走原 LLM 路径，失败回落本地）、`interrupt_say/interrupt_emotion`（打断本地即时）；旧 `say` 自动兼容为 `end_say`
- 状态：已完成

[2026-08-22] 交互动作与状态机动作混在一起，状态机可能随机选中交互动作
- 现象：状态机偶尔切到 `action/sleeping`、`action/eating` 等看起来正在进行睡觉/吃饭的状态，但这些状态应该只在交互/商店/autonomy 中触发；同时 `action/working_leafets` 也曾被状态机选中却无金钱收益
- 原因：`assets/avatar/Kitsune/action/` 下同时放了状态机动作和交互动作，Lua 状态机候选和交互注册都用 `action/*` 路径，无法区分
- 解决方案：把 pack 资源拆成 `action/<动作>/`（状态机）与 `interaction/<动作>/`（交互专用）；`state.lua` 候选只保留 `action/*`；`interactions/*.lua`、商店食物、autonomy fallback 全部改用 `interaction/*`；LLM status_hint 候选列表也过滤为仅 `action/*`
- 状态：已修复

[2026-08-22] 自主决策启动时立即触发（如开机就睡觉/吃东西）
- 现象：一启动程序，桌宠立刻根据持久化的低 energy/mood 启动睡觉/吃东西等自主交互，用户还没坐到桌前
- 原因：`autonomy.lua` 注册 `pet.on("startup", autonomy_check)`，启动时无条件执行；而持久化数值在 startup 前已加载，低数值直接触发决策
- 解决方案：把全局冷却（`autonomy_cooldown_sec`，默认 60s）在 startup 事件里立即写入 `_autonomy_last_any`，让启动后的一个冷却窗口内不执行任何决策；后续决策仍由 tick 驱动
- 状态：已修复

[2026-08-23] 输入对话框打字时焦点被表情图标抢走
- 现象：在 `对话` 输入框中打字时，avatar 的 `ExpressionService.IconForm` 弹出后，当前焦点从 `InputDialog.TextBox` 切走，无法继续输入
- 原因：`IconForm` 设置了 `TopMost` 与 `WS_EX_LAYERED|WS_EX_TOOLWINDOW`，但**没有重写 `ShowWithoutActivation`**；而 `BubbleForm` 已修复同类问题，`IconForm` 被遗漏
- 解决方案：给 `IconForm` 加 `ShowWithoutActivation => true`，并在 `CreateParams` 中追加 `WS_EX_NOACTIVATE`；顺手把 `BubbleForm` / `StatusCardForm` / `ProgressForm` 也统一加上，防止任何悬浮窗在对话框输入时抢焦点
- 状态：已修复

[2026-08-22] 自主决策的 say 气泡抢走当前窗口焦点
- 现象：自主决策触发后，气泡弹出时用户当前工作的窗口失去焦点
- 原因：`BubbleService.BubbleForm` 虽然设置了 `TopMost` 和 `WS_EX_TOOLWINDOW`，但**没有重写 `ShowWithoutActivation`**，导致 `Show()` 会激活窗体并抢焦点
- 解决方案：给 `BubbleForm` 添加 `protected override bool ShowWithoutActivation => true;`
- 状态：已修复

[2026-08-22] 状态机总是切到 `action/working_leafets`，但无金钱变动
- 现象：money 很低时，状态机几乎每 5 秒就切到发传单动作，但钱不涨
- 原因：`state.lua` 的 `action/working_leafets` 候选在 `money<=80` 时加 22 分、`money<=30` 再加 40 分，导致得分碾压；但这只是动画状态，不是真正的 `打工/flyer` 交互
- 解决方案：从 `state.lua` 候选中删除 `working_leafets`；新增 autonomy P5 打工规则——`money<=50 且 energy>=40 且 mood>=30` 时启动真实 `打工/coding→flyer` 读条交互，完成后正常结算金钱/经验
- 状态：已修复

[2026-08-22] 快速切换动画时 PetWindow.OnFrame 抛出 System.ArgumentException: Parameter is not valid
- 现象：日志 `System.Drawing.Image.get_Width()` 在 `PetWindow.OnFrame` 行 292 报错 `Parameter is not valid`，伴随状态切换时程序无响应/崩溃
- 原因：`Animator.Emit` 把当前帧 Bitmap 经 `FrameChanged` 事件传给 `PetWindow.OnFrame`，`OnFrame` 用 `BeginInvoke` 异步绘制；若在这延迟期间 `Animator.SetStatus` 切换动画并调用 `UnloadFrames()`，`BeginInvoke` 回调访问的原始 Bitmap 已被 `Dispose()`，导致 `Image.get_Width()` 抛出 ArgumentException
- 解决方案：`OnFrame` 在同步点立即 `new Bitmap(frame)` 复制一份，把复制品传给 `BeginInvoke` 绘制并随后释放；原始帧即使被 Animator 释放也不会影响 UI 回调
- 状态：已修复

[2026-08-22] 状态机冷却惩罚误伤当前状态，导致 action 无限乒乓切换
- 现象：桌宠进入空闲后，动作每 5 秒就在不同 action 之间反复横跳，停不下来
- 原因：`state.lua` 的 `cooldown_penalty` 读取 `_last_<status>` 并在 `get_status` 循环中对**每个候选**（含当前状态）都加 -500 惩罚；`status_changed` 在状态切换时立即把当前状态写进 `_last_<status>`，于是当前状态刚进就被自己打 -500 分，sticky +12 完全抵不住，下一轮 eval 必然切走，切走的新状态又立刻被自己的冷却惩罚顶掉，形成无限乒乓
- 解决方案：`get_status` 评分循环中，冷却惩罚只在 `c.status ~= current` 时应用；当前状态靠 sticky 保持，冷却语义回归为「防刚离开的状态立刻回来」
- 状态：已修复

[2026-08-22] MoonSharp 函数内 `ipairs`/`pairs` 报 "attempt to call a nil value"
- 现象：合并 sidereview 的状态机 v2 后，`get_status` 执行失败，日志为 `attempt to call a nil value`；同样的代码在脚本顶层（如 startup 事件）调用 `time_slot()` 却正常
- 原因：本工程 MoonSharp 沙箱实例中，`ipairs`/`pairs` 在函数局部作用域内解析为 nil（可能与 CoreModules 加载顺序或环境有关）；numeric for 与直接索引正常
- 解决方案：所有 Lua 脚本中弃用 `ipairs`/`pairs`，统一改用 numeric for + `#table` 直接索引；`state.lua`、`tick_enhanced.lua`、`rest_bath.lua` 均已改写
- 状态：已规避

[2026-08-22] 状态机 v2 在 `get_status` 内使用 `pcall` 也会报 "attempt to call a nil value"
- 现象：即使不调用 `ipairs`/`pairs`，只要 `get_status` 内部或它调用的辅助函数里使用 `pcall(...)` 就会触发同样错误
- 原因：与 `ipairs`/`pairs` 类似，本工程 MoonSharp 实例中函数内的 `pcall` 似乎未正确解析（待查）；脚本顶层使用正常
- 解决方案：因 `time_hour/time_now/get_status/get_num/set_num` 等 API 已在 C# 侧实现，直接裸调用即可，不再需要 `pcall` fallback；所有相关脚本已去掉 `pcall`
- 状态：已规避

[2026-08-20] LLM 把 "key(描述)" 整体抄回 status_hint/emotion
- 现象：hermes 返回 `status_hint:"action/standing(站立)"`、`emotion:"幸福"`，SetStatus/表情匹配静默失败（动画不变、心情图标不弹）
- 原因：prompt 候选列表用 `key(描述)` 格式，模型直接照抄含描述后缀；emotion 此前从未被消费所以未暴露，status_hint 在旧资源（无描述命名冲突小的 Default/Nomal）上问题隐蔽
- 解决方案：prompt 追加"值只填 key 本身，不要附带括号描述"；消费侧统一走 `PetWindow.MatchKey` 容错匹配（精确→剥离中英文括号后缀再匹配，大小写不敏感）
- 状态：已修复

[2026-08-20] pack 动作目录下的 diff 子目录会导致动画随机加载失败
- 现象（潜在，未上线即修）：Kitsune `action/standing/diff/` 存在时，`Animator.LoadFrames` 的"非数字子目录随机挑一个"逻辑可能命中空的 diff 目录，返回 0 帧
- 解决方案：LoadFrames 枚举子目录时排除保留名 `diff`；TrayService 状态菜单同步排除 `diff`/`expression`
- 状态：已修复

---

[2026-08-18] vup 资源全量预加载不可行
- 现象：原计划"预加载所有 status 目录 PNG 到内存"
- 原因：vup 资源 506MB / 2909 张 1000×1000 RGBA PNG，解码后约 11GB 内存
- 解决方案：改为按需加载当前动画，解码时缩放至显示尺寸缓存，切换动画释放旧帧
- 状态：已解决（设计调整）

[2026-08-18] vup 帧命名不规范
- 现象：个别文件名无前缀下划线（如 `从右边爬上000_125.png`）
- 解决方案：宽松解析——取文件名末尾 `_数字.png` 为时长，前面数字为序号；失败则字典序 + 默认 125ms
- 状态：已解决（设计调整）

[2026-08-18] SDK 版本变更
- 现象：计划书定 .NET 8，环境仅安装 .NET SDK 10.0.400
- 解决方案：TargetFramework 定为 net10.0-windows
- 状态：已解决

[2026-08-18] 动画循环后窗口跳回左上角
- 现象：动画播放一循环后，窗口位置重置到屏幕 (0,0)
- 原因：`UpdateLayeredWindow` 的 `pptDst` 传入 (0,0)，每帧调用都会重定位窗口
- 解决方案：`pptDst` 改传 NULL，保持窗口当前位置（PetWindow.cs NativeMethods.SetLayeredBitmap）
- 状态：已修复

[2026-08-18] 导出数据报 IOException 文件被占用
- 现象：导出 zip 时 desq.db "being used by another process"
- 原因：Microsoft.Data.Sqlite 默认连接池在连接 Dispose 后仍持有文件句柄
- 解决方案：连接串加 `Pooling=False`；导出改用 `VACUUM INTO` 生成临时快照再打包（Persistence.cs ExportZip）
- 状态：已修复

[2026-08-19] MoonSharp string.byte 对非 Latin-1 字符不可用
- 现象：Lua `filter_tts` 用 `string.byte` 逐字符判断 emoji，过滤完全不生效且无报错
- 原因：MoonSharp 的 `string.byte` 内部按 8 位编码转换，超出 Latin-1 的字符一律返回 63（`?`）；中文/emoji 均无法取到真实码值
- 解决方案：沙箱新增 `pet.char_code(text, i)`（C# 侧直接返回 UTF-16 码元，1 起始越界 -1），core.lua `filter_tts` 改用它判断代理对与符号区
- 状态：已修复

[2026-08-19] qwen3 思考链耗尽 max_tokens 导致回复为空
- 现象：real 模式对话返回 `reply:""`，无错误日志
- 原因：qwen3:4b 思考链极长（实测约 2000 token），max_tokens=300 全耗在 reasoning 上，content 为空（finish_reason=length）；Ollama OpenAI 兼容端点忽略 `think:false` 与 `/no_think`
- 解决方案：max_tokens 调至 4096、HttpClient 超时 60s→180s（响应延迟约 1-2 分钟）。根治需走 Ollama 原生 /api/chat（支持 think:false）或换非思考模型，归"多 provider LLM 抽象"预留项
- 状态：已规避（待根治）

[2026-08-19] 读条窗内容超出底框 / 对话气泡左上溢出
- 现象：交互读条小窗的标题/百分比贴到纸底边缘甚至超出；对话气泡文本左上角略微溢出边框
- 原因：读条窗用纸素材直接 `DrawImage` 整体拉伸（圆角边框变形、无九宫格），内容内边距不足；气泡用 Label+1px 边框自绘，文本测量与排版不一致
- 解决方案：抽出 `Ui/Gdi`（九宫格/圆角共用），读条窗改九宫格绘制并重排版（标题 y=8、进度条与百分比同行右置、窗高 56）；气泡改全自绘——TextRenderer 精确测量定窗体尺寸，圆角白底+边框+文本内缩（BubbleService.cs）
- 状态：已修复

[2026-08-19] Edge-TTS WSS 连接 403 / 握手后无响应
- 现象：EdgeTts 连接 wss://speech.platform.bing.com 合成时返回 403（期望 101）
- 原因：服务端 2024 年起要求 DRM——URL 需带 `Sec-MS-GEC`（时间戳对齐 5 分钟 + TrustedClientToken 的 SHA256）与 `Sec-MS-GEC-Version`（当前 Chromium 版本 143.x），且 speech.config 的 X-Timestamp 必须是 JS 风格日期串（`Wed Aug 19 2026 ... GMT+0000 (Coordinated Universal Time)`，ISO 格式会导致服务器静默不响应）
- 解决方案：对照 edge-tts 源码实现（Tts/EdgeTts.cs GenerateSecMsGec/DateToString），Chromium 版本号若再次 403 需跟进 edge-tts 更新
- 状态：已修复

[2026-08-19] MoonSharp 模式匹配 %s 误伤中文字符
- 现象：TTS 过滤后"希"字变成空格（"云希"→"云 "）
- 原因：MoonSharp 的 Lua 模式匹配按**低字节**比较字符类，`%s` 命中所有低字节为 09-0D/20 的字符；"希"U+5E0C 低字节 0x0C=\f 被误判为空白
- 解决方案：tts_filter.lua 弃用 `string.gsub("%s+", ...)`，空白压缩改在 pet.char_code 字符循环内手动完成（值比较，不经模式匹配）
- 状态：已修复
[2026-08-30] 交互收尾台词/表情被状态机覆盖
- 现象：交互（如占卜）完成瞬间，结果台词气泡与结果表情经常被新状态的入场台词/mood 表情直接顶掉，用户来不及看清占卜结果
- 原因：交互的 Run/end_say/interrupt_say 直写 BubbleService/ExpressionService，不经过 StateMachine 台账（_lastSayAt/_lastMood）；FinishActive 的 Evaluate(ignoreGlobalCooldown:true)（决策权收敛引入的收尾边界）切状态成功即可能 ShowSay（StateSayChance 概率）+ mood 变化即 Show 表情，两个输出都会覆盖同屏内容
- 解决方案：StateMachine 新增 HoldFeedback(span)——反馈保持窗口内 ShowSay 直接拦下（记 "say held" 日志）、mood 表情跳过且不更新 _lastMood（下一拍 Evaluate 自动补发），同时把 _lastSayAt 起算到交互台词时刻（防 hold 过期瞬间 idle say 顶上）；InteractionService.FinishActive 在 Evaluate 前调 HoldFeedback(5s)（≈结果气泡典型存活期：clamp(字数/5×scale, 3s, 12s)）。状态切换本身保持立即，不受影响；交互 LLM 台词/autonomy pet.say/插件表情不经 StateMachine，均不受影响
- 状态：已修复（2026-08-30；API 密集采样验证 fortune 完成×2 + fortune 中断×1 + walk 完成，三条路径均"动画立即切回 + 收尾台词/表情存活 + say held 日志"）
[2026-09-13] 对话窗改宽度后滚动跳回最上方
- 现象：ChatWindow 拖宽/拖窄（或 /api/chat-window resize 改宽度）后，消息列表滚动位置直接跳到最顶部，正在浏览的历史记录丢失
- 原因：M28 气泡随宽自适应在 OnResize 里调 Relayout() 使 _contentHeight=-1，紧接的 `_scroll = Clamp(_scroll, 0, MaxScroll())` 用失效高度算出 MaxScroll=0，把 _scroll 静默钳到 0
- 解决方案：宽度变化时先记录相对位置（_pendingResize：贴底标记或 _scroll/MaxScroll 比例），Relayout 后不在 OnResize 里 clamp，由 OnPaint 重测内容高度后恢复——贴底的继续贴底，否则按比例还原；仅高度变化的分支保留原有 clamp（内容高度未失效、视口变高时仍需收敛）
- 状态：已修复（2026-09-13；API 验证贴底双向 resize scroll 精确保持 10521↔12733、中部位置按比例 5521→6681→5520 误差 1px）
