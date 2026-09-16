# TODO - 当前阶段工作

> 阶段：M28/M29/M30 对话窗口系列增强已完成；M25.2 避让脚本（avoid.lua）待做

## 已完成（M30 对话窗：尺寸记忆 + 滚动条拖动 + 缩放滚动修复 + 回到底部按钮，2026-09-13）

- [x] 记住窗口大小（仅对话窗；推送窗不可缩放）：`config.json` 加 `chat_window_w/h`，`FormClosing` 随位置一起存（最小化态取 `RestoreBounds.Size`），打开时传 `startSize`（clamp ≥360×480）；`SaveWindowPos` 重构为 `SaveWindowRect`
- [x] 滚动条可拖动（基类两窗生效）：`ScrollTrackRect`/`ScrollThumbRect` 帮助方法；thumb 按下进入拖拽（`_scrollGrabOffset` 比例映射鼠标 Y→scroll），track 点击翻页（±视口高）；命中优先级 close/min/copy/send → to-bottom → 滚动条 → 窗口拖动
- [x] 修复改宽度跳顶（M28 回归，已记 ISSUE.md）：OnResize 在 `Relayout()` 后用失效高度 clamp 把 `_scroll` 钳到 0 → 改为记 `_pendingResize`（贴底标记或比例），OnPaint 重测后恢复；仅高度变化分支保留原 clamp
- [x] 滚动条下方「回到底部」按钮：轨道缩短让位，按钮钉在轨道正下方右侧边距列（x 夹紧），纯 GDI 双下箭头+底线图标（`.{prefix}.scroll.bottom` 选择器 size/gap/color/hover-color），常显+悬停高亮+手型，点击 `StickToBottom`（保留已翻页历史）
- [x] 调试 API：`HandleLogWindow` 加 `to_bottom`（两窗通用）；`LogWindowState` 补 width/height；`api.unknown_action_*` 清单中英更新；theme.css 补两块
- [x] 验证：构建 0 警告；resize 700×700→close→open 宽高位置全还原且 config 落盘；**贴底 resize 双向精确保持**（10521↔12733 与显式 to_bottom 一致）；**中部位置按比例恢复**（5521→6681→5520，1px 舍入）；to_bottom 推送窗 0→1541；截图确认图标/轨道/按钮渲染；copy/minimize/restore 回归；missing_keys 空

## 已完成（M29 对话/推送记录窗：去置顶 + 任务栏图标 + 最小化 + 记住关闭位置，2026-09-13）

- [x] 基类 ChatLogWindow 两窗生效：删 `TopMost=true`（去置顶）、`ShowInTaskbar=true`、窗口 Icon=嵌入 `icon_256x256.ico`（FormClosed 释放）；Alt+Tab/任务栏点击最小化还原为系统行为
- [x] 自绘最小化按钮：关闭 X 左侧横线图标（`.{prefix}.min` 选择器，size/gap/color/hover-color 均回落 close），命中跳过窗口拖动，点击 `WindowState=Minimized`
- [x] 记住上次关闭位置：`config.json` 新增 `chat_window_x/y`、`push_window_x/y`（LlmConfig 4 属性+load/save 映射+`/api/config` 可见）；`FormClosing` 保存（覆盖 Application.Exit），**最小化时取 `RestoreBounds.Location`**；打开时多屏 sanity 检查（同 avatar 50×50 相交判定）后传 `startLocation`；只记位置不记尺寸
- [x] 调试 API：`HandleLogWindow` 加 minimize/restore action；`LogWindowState`/`ChatWindowState` 加 minimized/x/y；`api.unknown_action_*` 清单中英更新
- [x] 验证：构建 0 警告；move(3600,200)→close→open 坐标还原；minimized:true→restore；最小化态 close 存 RestoreBounds（3700,300 而非 -32000）；推送窗同套通过；config.json 磁盘值正确；missing_keys 空

## 已完成（M28 对话窗口：气泡随宽自适应 + 气泡复制按钮，2026-09-13）

- [x] 气泡宽度随窗口自适应：`bubble.max-width`(320) 按既有「参考尺寸边距」约定换算为恒定侧边距 128（参考列表宽 448-320），`BubbleMaxWidth=max(120, ListRect.Width-128)`；`OnResize` 仅宽度变化时 `Relayout()` 重测量；MeasureBlock/OnPaint 三处改用动态宽度
- [x] 气泡复制按钮（常显）：每条持久消息（Id≠0，排除 thinking/failed 伪消息）气泡下方内角落 14px 纯 GDI 复制图标（assistant 右下/user 左下），布局预留按钮行（gap 2+size 14）；悬停手型+高亮，点击 `Clipboard.SetText`（try/catch 防剪贴板锁）+800ms 强调色闪烁反馈；`.{prefix}.bubble.copy` 选择器（size/gap-top/color/hover-color）；命中区随 OnPaint 重建，按下跳过拖动
- [x] 调试 API：`HandleLogWindow` 加 copy action（`{"action":"copy","id":N}` → `CopyMessage` 同代码路径，返回 copied/chars）；state 加 `bubble_max_w`；新增 `api.copy_needs_id`/`api.msg_not_loaded`（中英）；ApiRequest 加 `OptLong`
- [x] 验证：构建 0 警告；resize 480→700 时 bubble_max_w 320→540、最小宽 360→200 无异常；截图确认宽气泡折行+按钮渲染；copy id=224 得 73 字符且 Get-Clipboard 内容一致；未知 id 400；推送窗 copy 回归；滚顶翻页 loaded 50→84

## 已完成（M27 数值扩展：饥饿/口渴 + 体力逻辑三分，2026-09-13）

- [x] stats 4 项 → 6 项：新增 `hunger`（饱食）/`thirst`（水分），越高越好（0..100、tick 衰减、进食/饮水恢复、默认 80），旧存档缺键取默认值（无需 schema 升级）
- [x] 体力逻辑三分：energy 只管疲劳（睡眠恢复/工作游戏消耗/sitting·sleeping 疲劳态）；hunger 由进食恢复（全部 food effects、eating 交互、P1_eat、托盘喂食）；thirst 由饮品恢复（coffee/bubbletea、drinking_tea、新增 self/drink 交互 + P1_drink 自治规则）；feelinghigh/feelingbad 改看三项综合
- [x] C#：Stats 属性+Apply+Snapshot×2、Persistence.LoadState、DebugApi.StatsPost、ShopService/InteractionService EffectOrder、DataCommands.ResetStats、LlmClient stats_line、状态卡（StatusCardData/StickyNoteRenderer/theme.css 高度 192→240+`.bar.hunger/.bar.thirst` 配色）
- [x] i18n：嵌入 lang stat.hunger/stat.thirst（zh 饱食/水分，en Food/Water）+ prompt.stats_line 扩 2 占位符；drinking_tea 插件 lang 补 drink 交互全套文案（中英）
- [x] 验证：构建 0 警告；/api/stats 含新键且可写；use onigiri→hunger+15、use coffee→thirst+8；低 thirst 有库存触发 P1_drink（action/drinking_tea 画面）、无库存触发 parched 抱怨置 `_autonomy_parched`；P1_eat hunger 驱动回归；低 thirst 状态机自动选 drinking_tea 候选；重启持久化回读正确（非默认 80）；missing_keys 空；状态卡 6 条 bar 截图核对；add_stat 未知键错误日志回归

## 计划（PetWindow 清理，三阶段渐进）

> 背景：`Core/PetWindow.cs` 1067 行堆积 13 种职责（组合根接线 ~160 行 / NativeMethods ~140 / 聊天管线 ~180 / 子窗口单例 ~90 / 窗口本体 ~150 / 托盘动态菜单 ~55 / 数据命令 ~55 / XxxRef 定位器 ~35 / 通知管线 / TTS 文本管线 / 配置写操作 / 生命周期 / 交互 LLM 台词）。每阶段独立提交、独立验证（构建 0 警告 + Debug API 冒烟）。

### 阶段 0：零风险机械拆分（纯移动，不改行为）——已完成 2026-08-29
- [x] `NativeMethods` 移出为独立文件 `Core/NativeMethods.cs`（FocusWatch 等也在用，本就通用）——立即 -140 行
- [x] 剩余按职责切 partial class：
  - [x] `PetWindow.cs`：窗口本体行为（OnFrame layered bitmap / 拖拽 / hover 卡片 / CreateParams / TopMost / ResetPosition）+ 字段与 Ref 访问器
  - [x] `PetWindow.Facade.cs`：HandleNotify 推送管线 / SayViaBubble / SpeakViaTts / TTS 文本管线 / 配置写操作
  - [x] `PetWindow.Chat.cs`：聊天管线（SubmitChatAsync / ApiChatAsync / ApiChatWindowSendAsync / ApplyAssistantReply / MatchKey / GetActionStatuses / EffectiveSystemPrompt / BuildStatusContext / InteractionLlmSayAsync / SetApiKey）
  - [x] `PetWindow.Windows.cs`：四个子窗口单例（Open/Close × 4）+ CaptureMenuFocus/RestoreMenuFocus + RecordPosition
  - [x] `PetWindow.Menus.cs`：RebuildDynamicMenus / RebuildInventoryMenu
  - [x] `PetWindow.Data.cs`：SaveState / ExportData / ImportData / ResetStats / ClearDialogueLog / ClearPushLog
  - [x] `PetWindow.Lifecycle.cs`：ctor 组合根接线 + OnShown（debugapi/hermes/mcp 启动）+ OnFormClosing（14 个 Dispose）
- [x] 顺手按 M24 约定补英文 section 注释（ctor 接线区域补全分段注释）
- [x] 验证：构建 0 警告 + 冒烟（health/state/chat dry/交互 walk→完成回 action/sitting/missing_keys 空）

### 阶段 1：职责外移（挪到本该归属处，每步独立提交）——已完成 2026-08-29
- [x] 托盘动态菜单构建（RebuildDynamicMenus/RebuildInventoryMenu）→ `TrayService.BindDynamicMenus` + `RebuildDynamicMenus`（Inventory.Changed 订阅内移）；删除 PetWindow.Menus.cs
- [x] TTS 文本管线 → `Tts/TtsTextPipeline.Prepare(text, stripPattern, luaFilter, maxChars)`（desq.Tts 本就引用 Core.DebugLog/I18n，方向一致）；PetWindow.Facade 只留 SpeakFiltered 薄壳
- [x] `MatchKey` → `Llm/LlmReplyKeyMatcher.Match`，PetWindow.Chat 两处调用点直改
- [x] 数据管理命令 → `Core/DataCommands`（构造注入 Persistence/Stats/flags/store + balloon 回调）；PetWindow.Data.cs 删除，SaveState 调用点（定时器/交互结算/OnFormClosing）改 `_data.SaveState()`
- [x] 验证：构建 0 警告；回归 health/state/chat dry/shop buy→库存菜单重建/inventory use→eating 交互/walk 交互完成回 action/sitting/missing_keys 空/日志无 WARN
- [x] 成果：PetWindow 1067 行单文件 → 主文件 177 行 + Chat 207 + Lifecycle 280 + Windows 118 + Facade 58（+ NativeMethods 146 / DataCommands 79 / TtsTextPipeline 38 / LlmReplyKeyMatcher 24）

### 阶段 2：组合根从 Form 剥离——已完成 2026-08-29
- [x] 新建非 Form 的 `Core/AppHost`（partial：主/AppHost.cs 字段+只读访问器、Lifecycle 构造接线+Start/Shutdown、Facade 通知/气泡/TTS/配置写、Chat 聊天管线+prompt、Windows 子窗口单例+菜单焦点），构造顺序：先建 PetWindow（纯 chrome）→ 全部服务围绕它接线
- [x] `PetWindow` 退化为纯窗口（chrome/SetFrame/拖拽/TopMost，~170 行）：经 `Host` 属性回调 Start/Shutdown，经 `DragStarted/DragEnded/AvatarMenuRequested` 事件上报；`HasSavedPosition` 标志替代窗口直接读 config
- [x] `DebugApi`/`HermesListener` 从 `(PetWindow host)` 改为 `(AppHost host)`（约 50 个 `_host.XxxRef` → `_host.Xxx`；窗口成员走 `_host.Window.*`）；`TrayService(AppHost)` / `AvatarMenuService(AppHost)` / `ChatWindow(AppHost)` 同步改签名
- [x] `Program.cs` 入口改 `var host = new AppHost(); Application.Run(host.Window);`
- [x] 验证：构建 0 警告（PetWindow 自定义属性补 DesignerSerializationVisibility.Hidden 消 WFO1000）；回归 health/hermes health/state/config/chat dry/chat-window open+send(dry)+close/notify/shop buy/交互 walk 完成回 action/sitting/missing_keys 空 全过
- [x] 成果：Form 与组合根彻底分离——新增子系统只长 AppHost；DebugApi 不再依赖窗体类

## 已完成（交互收尾台词保护，2026-08-30）
- [x] 修复「交互完成/中断瞬间，结果台词气泡与结果表情被状态机新状态台词/mood 表情顶掉」（ISSUE.md 已记录）：`StateMachine.HoldFeedback(5s)` 反馈保持窗口——挂起 ShowSay（记日志）与 mood 表情（不更新 _lastMood，下拍补发），`_lastSayAt` 起算到交互台词时刻；`FinishActive` 在 Evaluate 前调用，状态切换仍立即
- [x] 验证：构建 0 警告；fortune 完成×2 + fortune 中断 + walk 完成四组 API 密集采样——气泡/表情全程存活、动画立即切回、"say held" 日志三条路径均出现；hold 后全局冷却 skip 行为不变

## 已完成（DebugApi 拆分，2026-08-30）
- [x] 770 行 if 长链（~55 端点）→ 路由表：主文件 `Map`/`MapPrefix`+`BuildRoutes`，6 个域 partial（Meta/State/Chat/Push/Shop/Chrome）各自 `RegisterXxx()` 自注册；加端点 = 一行 Map + 一个 handler
- [x] `Core/DebugApi.cs` → `Core/DebugApi/` 子目录 7 个 partial（csproj 零改动，SDK 通配）；`ApiRequest` 懒解析 body（用毕统一 Dispose，顺带修了原 `RequireBody` 的 JsonDocument 泄漏）+ `RequireString/OptInt/OptString/QueryInt` 消灭 TryGetProperty 样板
- [x] 消重：shop-window/inventory-window 六动作 switch（2×40 行）→ `GridWindowAction`（走 `ItemGridWindow` 基类）+ 各 8 行适配；chat-window 的 open/close/scroll/older/move 复用泛化 `HandleLogWindow`（透传 state 快照与错误 key），只留 resize/input/send
- [x] 零行为变化：逐端点照抄 `Ui()` 封送边界（notify/animations/config/logs/sysinfo 等不走 UI 的维持不走）、HTTP 状态码、错误 i18n key、响应字段
- [x] 验证：构建 0 警告；全端点扫描脚本 80 断言全过（55 端点合法负载 + 404/400 负例 ×5，含空格 body →「缺少 JSON 请求体」路径）；冒烟 state/日志无 WARN；AGENTS.md 同步

## 已完成（决策权收敛重构，2026-08-29）
- [x] `status_changed` 发射点下沉到 `Animator.StatusChanged` 咽喉点（一切成功切换都触发，`_last_<status>` 自动记账）；删除 `Autonomy.mark_status_cooldown` 及 autonomy/3 插件调用；fsm.lua stop 只保留 `_autonomy_last_any` 重启
- [x] 共享决策闸门 `Autonomy.decision_blocked()`（`_fsm_active` or hold 锁），state.lua 与 autonomy 主循环接入
- [x] `Stats.Changed` → 1s 去抖定时器合批后 Evaluate；Stats 五个 setter 加「值未变不发 Changed」guard
- [x] `LuaHost.EvalStatus` 删除 string 兼容返回，只认 table
- [x] 交互结束边界修复：`FinishActive` 调 `Evaluate(ignoreGlobalCooldown: true)`，交互完成后立即交还状态机切换回 action/*，不再被 C# 全局冷却拦在 interaction 画面
- [x] 文档同步：LUA-API.md / AGENTS.md / GUIDE.md / ISSUE.md（语义变化已记录）
- [x] 验证：构建 0 警告；手动切换/apply_fallback/Fsm 起停/hold 锁早退/missing_keys/chat dry 全过；冷却窗口内完成交互立即切回 action/*（日志证实普通 eval 的 skip 冷却路径不受影响）

## 已完成（每日运势占卜插件）
- [x] 新建 `assets/avatar/Kitsune/interaction/fortune/` 插件：读条 6s 交互，归入「娱乐」分组，复用 `action/peeking` 动画
- [x] 每日一次限制：`store_get("fortune_last_day")` + `fortune_daily` flag + `require_flag` 菜单灰显「条件未满足」
- [x] 抽签概率与奖励：大吉 5% 金钱 +50、中吉 25% 金钱 +20、小吉 40% 心情 +10、凶 25% 饭团 +1、彩蛋「运势：狐狸」5% 金钱 +88/好感 +5
- [x] 双语 lang（zh-cn/en），start_say 按好感度分层，result 台词池随机
- [x] 验证：构建 0 警告；`/api/interactions` 注册正确；API 触发多次覆盖小吉/凶/狐狸等档，金钱/心情/物品奖励均正确结算；重复触发被拒；`/api/i18n` missing_keys 空；en 模式下菜单显示 "Daily Fortune"、禁用提示 "Requirement not met"

## 进行中

- [x] 把 `icon_256x256.ico` / `icon_64x64.ico` 打包进 `desq.exe`
  - [x] csproj：`ApplicationIcon` + `EmbeddedResource`
  - [x] `PetWindow` 加载 256 图标
  - [x] `TrayService` 加载 64 图标
  - [x] 构建 0 警告 + Debug API 冒烟通过

## 已完成（M25.2 avatar 镜像/旋转/缩放 + Lua 暴露）
- [x] `Core/Animator` 新增运行时变换：`FlipX`/`FlipY`、`RotationDeg`（任意角度绕中心）、`Scale`（clamp 0.05~10），`Decode` 按需合成，包围盒自动扩大，窗口尺寸跟随
- [x] `SetStatus` 成功切动作时自动复位恒等变换，避免残留变换污染新动画
- [x] `Scripting/LuaHost` 暴露 `pet.set_flip(flip_x[, flip_y])` / `pet.set_rotate(deg)` / `pet.set_scale(factor)` / `pet.reset_transform()` / `pet.get_transform()`
- [x] `Core/DebugApi` `/api/state` 增加 `transform` 字段，便于无 GUI 自动化验证
- [x] 文档同步：LUA-API.md、DBGAPI.md、AGENTS.md
- [x] 构建 0 警告 0 错误；冒烟：health → /api/lua/eval scale/rotate/flip/clamp/normalization → /api/state 尺寸与 transform 核对 → /api/animation 切动作自动复位 → taskkill

## 已完成（M26 legacy 模式移除）
- [x] 删除 assets/avatar/{Default,IDEL,MOVE} 目录与 bin 副本
- [x] AvatarPaths.Resolve 改为 pack-only（无效/空配置自动回落首个可用 pack）
- [x] PetWindow/Animator 去 `_isPackMode` 与 `displaySize=150` 缩放
- [x] Animator 回落链精简为 `variant → category/Nomal`
- [x] 删除 scripts/core/status_desc.lua 与对应 16 个 lang key
- [x] 构建与冒烟通过，代码中无 Default/Nomal/IDEL/MOVE/legacy 残留（ISSUE 历史记录除外）


- [ ] 气泡字体、大小 config.json
- [ ] 交互->读条如sleeping->打断 后，似乎状态机立马切走了，看不到被打断之后的动作

## 已完成（MCP 局域网 421 Invalid Host 修复）
- [x] `integrations/mcp/desq-pet/server.py`：`streamable_http_app(json_response=True, stateless_http=True, host=BIND)`，使 SDK 的 DNS rebinding 保护与 `DESKQ_MCP_BIND` 一致，避免局域网 IP 触发 127.0.0.1-only 保护而返回 421
- [x] 更新 `integrations/mcp/desq-pet/README.md` 环境变量说明
- [x] ISSUE.md 记录本 bug
- [x] 验证：构建 0 警告；POST /mcp initialize 与 tools/list 在 `Host: 192.168.0.105:12641` 下成功返回；localhost Host 头仍正常

## 已完成（M25.1 Lua 位置/屏幕/系统接口暴露）
- [x] pet.get_pos/set_pos/screen/screens/is_dragging/foreground_window/sys_info（C# 只暴露原始能力，行为逻辑留 Lua）
- [x] Core/SystemProbe：后台线程采样 cpu（GetSystemTimes 差值）/ram（GlobalMemoryStatusEx）缓存快照；config `sys_probe_interval_ms`（默认 2000，下限 500，LlmConfig 解析+Save+get_config_num+/api/config 全链）
- [x] 调试端点：POST /api/lua/eval（debug-only，UI 线程）、GET /api/sysinfo
- [x] NativeMethods 扩展 GetWindowRect/IsIconic/GetWindowThreadProcessId/ClassNameOf/TitleOf；PetWindow.IsDragging
- [x] 验证：/api/lua/eval 逐个打新 API（clamp/多屏/前台窗口 ours/minimized/sys_info 快照）+ 构建 0 警告 + missing_keys 空
- [ ] 待做：scripts/core/avoid.lua 避让脚本（avoid_* 配置键随之落地）

## 已完成（M24 代码注释英文化）
- [x] C# 全部中文注释（30 文件约 300 行：`//`、`///` XML、`/* */`、行尾）翻英文，代码/字符串/key 不动
- [x] scripts/core 8 个框架 lua 注释全量英文化
- [x] 插件 lua 双语注释：assets/item 19 个 + assets/avatar/Kitsune 19 个，保留中文块、紧随其后逐行追加英文
- [x] 仓库窗与商店窗对齐加高：theme.css 新增 `inventory { 1280x664 }`（panel/按钮回落 shop.* 自动生效）
- [x] 验证：.cs 与 core lua 中文扫描为空、插件中英注释行数一一对应、构建 0 错误、冒烟（health/chat dry）通过

## 已完成（M23.2 TTS 随语言过滤 + 商店窗纯样式 + 进度窗自适应）
- [x] TTS 音色随 ui_language 过滤（Edge/Sapi GetVoices 按语言码，无匹配回落全量；Edge 默认音色 zh→Xiaoxiao/其他→Aria）
- [x] 商店/仓库标题与按钮去图片素材化：ItemGridWindow 一律 GDI 绘制 TitleText/ActionText；新增 `shop.title` key；theme.css 删 image 行；删除 shop_logo/shop_buy.png
- [x] 进度窗两行布局（标题 + 打断提示小字，`interaction.interrupt_hint` key），宽度按文本测量 clamp [180,360]，英文不再溢出
- [x] 验证：en 47 英文音色/商店窗全英文绘制/英文 desc 按词断行；zh-cn 回归 14 中文音色/商店窗中文/截图核对；missing_keys 空

## 已完成（M23.1 avatar 人设与人格台词入 pack lang）
- [x] pack lang 支持 `"global"` 段（无前缀并入全局 key 空间）+ bare key `prompt.persona`
- [x] LLM 人设三段拼装：内置 → avatar → user_prompt（段间换行；修了 user_prompt 覆盖丢失内置长度约束的问题）
- [x] 人格台词（act_cute/pat_head/feed/greet 菜单 + 启动问候 state.greeting.*）迁入 `assets/avatar/Kitsune/lang/`；key 英文化（sajiao→act_cute、pathead→pat_head）；pack lang 先于 core 脚本预载
- [x] 验证：zh-cn/en 双模式 prompt 三段俱在且分段正确、菜单/问候正常、missing_keys 空

## 已完成（M23 i18n 全量改造）
- [x] `Core/I18n`：扁平 key → 文案（string|string[]），三层来源叠加（补丁包 `lang/<code>.json` > 插件 `assets/**/lang/` > 嵌入 `lang/zh-cn.json`+`en.json`），查找链 当前语言→en→zh-cn，missing-key 审计
- [x] `ui_language` 配置（null/auto=跟随 OS，zh→zh-cn 否则 en；改后重启生效）；`GET /api/i18n`（lang/available/missing_keys）
- [x] C# 全量迁移：托盘/avatar 菜单、商店/仓库/对话/记录窗口、气泡/对话框、LLM prompt 模板（星期/日期走 CultureInfo）、DebugLog 与 Debug API 文案
- [x] Lua 边界：`pet.t`/`pet.t_list`（加载期 "." 前缀糖）；register_shop_item/register_interaction/register_status_desc/register_expression 文案字段可省略 → 约定键回落（`item.<kind>.<id>.` / `interaction.<dir>.` / `action.<pack>.<name>.` / `avatar.<pack>.`）
- [x] scripts/core 4 脚本 + avatar_rule + 8 action + 8 interaction + 16 物品插件全部双语化（插件 lang/zh-cn.json + en.json）
- [x] 验证：构建 0 警告；zh-cn/en/ja（补丁包）三轮冒烟 missing_keys 均为空；en 模式菜单/商品/交互台词/prompt/dry 对话全英文；ja 补丁覆盖 item title 生效、未覆盖项回落 en
- [x] 修复 i18n 引入的 avatar 不可见（lang 目录误入 Animator 帧扫描，见 ISSUE.md）

## 已完成（M22 对话窗焦点 + 缩放防闪）
- [x] `对话窗口` 焦点被动作/交互/心情气泡/托盘右键切走
  - 根因（两层）：PetWindow 缺 `WS_EX_NOACTIVATE` + **所有窗体 `TopMost = true` 属性 setter 的 `SetWindowPos(HWND_TOPMOST)` 不带 `SWP_NOACTIVATE`**，CreateHandle 时同步激活窗口（FocusWatch 前台监视 + WM_ACTIVATE 调用栈定位，详见 ISSUE.md）
  - 修复：PetWindow 加 NOACTIVATE + 菜单焦点捕获/恢复；全项目禁用 `Form.TopMost` 属性——置顶走 `CreateParams` 的 `WS_EX_TOPMOST`，运行时切换走 `SetTopMostNoActivate`（PetWindow `TopMostCurrent`/`SetTopMost`，Tray/`/api/window` 同步）
  - 新增常驻诊断 `Core/FocusWatch`（随 debug API 启停，焦点切换写 DebugLog module=focus）
  - 验证：打字期间连发 气泡×2/表情×2/动画切换/读条，FocusWatch 零切换、用户确认输入不中断；topmost 切换/对话 dry/菜单/叠加窗回归全过
- [x] `对话窗口` 拖动缩放白色闪烁
  - 修复：ChatWindow 加 `WS_EX_COMPOSITED`（原生 TextBox 与父窗统一合成）+ `ChatLogWindow.OnPaint` 先 `g.Clear(_bg)` 填满客户区
  - 注：Region/LayoutInput 延迟到 ResizeEnd 的方案已回退（自绘元素实时跟随与原生控件滞后错位，导致拖动中元素越界/叠加）
  - 验证：构建 0 警告；API 连续 resize×5/input/send(dry)/avatar-menu/chat(dry)/state 全过，日志无异常；焦点与防闪效果待人工确认

## 已完成（M21 Lua 事件循环 + 自定义状态机）
- [x] `pet.after/every/cancel_timer`（LuaHost 内置 250ms 泵）+ `scripts/core/events.lua`（priority/once/filter）+ `scripts/core/fsm.lua`（timeout/on_tick/on_event/persist）；`_fsm_active` 让位协议，stop 刷新主状态机冷却；全链路 API 验证通过，文档同步

## 已完成（M20 Lua 持久 KV）
- [x] `pet.store_set/get/delete`（number/string 持久化到 SQLite `lua_store`，与 flags 同保存周期）；`/api/store` 三端点；验证含重启后存活/类型还原/default/拒绝非法类型；文档同步

## 已完成（M19 LUA-API.md 插件手册）
- [x] 梳理 Lua 能力面（pet.* 29 API / 8 事件 / 全部注册点）并写成 LUA-API.md：加载机制、沙箱限制、API/事件/注册点参考、插件骨架、配方、能力边界、测试闭环；AGENTS.md 登记

## 已完成（M18 对话窗口）
- [x] 「对话记录」窗拓展为完整「对话」窗：多行输入区 + 发送按钮 + 快捷键提示；`chat_send_shortcut` 切换 Enter/Ctrl+Enter 发送换行；LLM 思考中占位气泡（动画、不入库）+ 失败临时提示
- [x] 窗口八向可拖缩放（最小 360×480）；ChatLogWindow 布局动态化重构（推送记录窗零变化）；菜单「对话/对话记录」合并；调试 API 加 resize/input/send（dry 可测）
- [x] 副屏截图 + API 全链路验收（dry 发送/busy 拒绝/滚动/菜单/推送窗回归），构建 0 警告，文档同步

## 已完成（M17 商店/仓库物品描述）
- [x] 面板布局重排容纳描述（icon 缩小上移/按钮下移/描述固定 3 行槽位）+ 描述渲染（10 汉字空间×3 行、避头点、截断「…」、12px hint 色居中）
- [x] `desc` 字段贯通（ShopItemDef/register_shop_item/GridEntry//api/shop）+ 18 个物品补描述；四类窗口调试 API 加 move action
- [x] 副屏截图验收商店/仓库两窗布局，构建 0 警告，文档同步

## 已完成（M16 MCP Streamable HTTP 服务）
- [x] Python sidecar `integrations/mcp/desq-pet/server.py`（mcp SDK 2.0 MCPServer，stateless+json_response，Bearer 中间件 + /health，16 工具映射 Debug API）；deskq `McpSidecar` 拉起管理（Job Object 防孤儿）
- [x] `PetWindow.HandleNotify` 统一推送管线 + `POST /api/notify`；config `mcp_enabled/bind/port`（token 复用 hermes）；托盘「复制 MCP 连接信息」；`/api/state.mcp`、`/api/config` mcp 字段
- [x] 验收：握手/16 工具/notify 入库/动画切换/读回/401/错误映射/强杀回收全过；文档 PLAN/TODO/AGENTS/GUIDE#19/DBGAPI/README 同步

## 已完成（M15 推送记录）
- [x] hermes `/notify` 成功推送入库新表 `push_log`（text/emotion/tts，65535 上限）
- [x] `ChatLogWindow` 泛化 LogSource，推送记录窗口（全左气泡 + emotion/TTS 标记）；托盘/avatar「推送记录」入口 + 「清空推送记录」
- [x] `GET /api/pushlog` + `POST /api/push-window` + `/api/state.push_window`；验证：真发 notify/实时/翻页/清空/对话窗回归 + 截图

## 已完成（M14 对话记录查看）
- [x] `Ui/ChatLogWindow` 聊天气泡风窗口（assistant 左/user 右、换行、时间戳），滚动自动分页（50 条/页，滚顶翻页视口不跳）
- [x] `Persistence`：`ReadDialogue` beforeId 分页 + `DialogueAppended` 事件 + 日志 65535 字符硬上限（气泡截断不影响日志全文）
- [x] 托盘/avatar 菜单「对话记录」入口；`POST /api/chat-window` + `/api/state.chat_window` + `/api/dialogue` before_id
- [x] 验证：造数/贴底/实时刷新/翻页/清空空状态 + 截图核对

## 已完成（M13 仓库界面）
- [x] 抽取 `Ui/ItemGridWindow` 基类（选择器前缀回落 shop.*），ShopWindow 重构为子类
- [x] `Ui/InventoryWindow`：×N 徽标、「使用」按钮仅 food 显示（tool 隐藏）、用完自动消失、空仓库提示
- [x] avatar 菜单「仓库」组 + 托盘「打开仓库」；`POST /api/inventory-window` + `/api/state.inventory_window`
- [x] 验证：use 递减/耗尽清空选中/商店窗回归 + 截图核对

## 已完成（M12 商店界面）
- [x] `Ui/ShopWindow` 主题化自绘商店窗口（theme.css `shop.*` 选择器），Tab 分类 + 网格滚动 + 详情面板 + 购买按钮
- [x] 9 件商品全部配 icon.png；新增 lollipop/bubbletea/keyboard/comic 4 件（tool 为收藏道具）
- [x] 入口：avatar 右键「商店」组顶部 + 托盘菜单「打开商店」；`POST /api/shop-window`（open/close/tab/select/scroll）+ `/api/state.shop_window`
- [x] 验证：API 链路 + 滚动 clamp + 截图核对渲染（图标阴影/选中描边/详情面板与预览图一致）

## 已完成（M11 物品插件化）
- [x] `assets/item/<kind>/<id>/plugin.lua`（+ 可选 icon.png）物品插件结构，迁移 scripts/shop 5 件商品并删除原目录
- [x] `register_shop_item` 扩展 `emotion` / `on_buy` / `on_use`；id/kind 与目录名一致性校验（WARN）；icon.png 探测入 `IconPath`
- [x] `ShopService` 接 `EmotionShower`；Buy 调 `OnBuy`（gift 追加 `OnUse`+emotion），UseItem 调 `OnUse`+emotion
- [x] `/api/shop` 暴露 `emotion`/`has_icon`；验证：buy/use/gift 链路 hook 日志齐全，行为等价

## 已完成（M10.1 数值持久化修复）
- [x] 确认数值，尤其经验/等级进入数据库是否正常
  - 发现 bug：`Persistence.LoadState` 漏恢复 `level`（保存有、恢复丢），且 `Stats.Level` 为 `private set` 无法赋值；详见 ISSUE.md
  - 修复：Level setter 改 `internal`，LoadState 先 level 后 exp（避免 Exp setter 升级循环误触发）；`POST /api/stats` 支持写 level
  - 验证：exp=350 → level 3/exp 50 落库并重启恢复；level=5 时 exp=520 → level 6/exp 20

## 已完成（M10 稳定性）
- [x] 状态机切换全局冷却（默认 60s，config.json `state_switch_cooldown_sec` 可配，0=关闭）
  - `StateMachine.Evaluate` 切换前判 `_lastSwitchAt` 全局冷却；冷却中记 `state` 日志（skip A->B, remain Ns）并跳过
  - 只挡状态机自动切换；mood 图标与 say 不受影响；手动切换（LLM status_hint/交互/商店/托盘/API）不受限也不刷新冷却钟
  - `/api/state/eval` 走 `PeekStatus` 无副作用，不受冷却影响
- [x] 启动单实例检查（`Program.cs` 命名 Mutex `desq-single-instance`，重复运行弹提示后退出）
- [x] 商店购买 food/tool 不再冒进食台词（`def.Say` 留给 `UseItem`，购买统一显示「买到了…已放入仓库」）
- 验证：构建 0 警告；连续两次切换第二次被 skip（remain 60s）；双开第二个实例阻塞在提示框不初始化；购买/使用链路正常

## 已完成（M9 体验修复）
- [x] 拖动 avatar 时所有元素跟随
  - `BubbleService` / `StatusCardService` / `InteractionService` 订阅 `_anchor.Move`
  - 拖动中悬停状态卡保持显示并跟随；状态卡 `Show()` 重打开分支也重新定位
  - 调试端点 `GET /api/overlays` 暴露气泡/表情/状态卡/进度条 bounds
- [x] 修复对话框焦点被抢
  - 根因：`ExpressionService.IconForm` 未设置 `ShowWithoutActivation`
  - 给 `IconForm` / `BubbleForm` / `StatusCardForm` / `ProgressForm` 统一加 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`
- [x] avatar 右键菜单
  - 新增 `Core/AvatarMenuService.cs`，分组：交互类 / 商店 / 对话 / 互动行为
  - 复用 `TrayService` 的脚本菜单注册表，`复制 Hermes Token` 标为仅托盘
  - 不可用交互/商店项禁用并附原因（进行中、等级不足、金币不足等）
  - 调试端点 `GET /api/avatar-menu` / `POST /api/avatar-menu/click`
  - 构建 0 警告 0 错误

## 已完成（本阶段追加）
- [x] Hermes 消息网关推送接收 v2（2026-08-22 完成）
  - `LlmConfig` 新增 `hermes_bind`（默认 `127.0.0.1`，可 `+` 或具体 IP）与 `max_bubble_chars`（默认 200）
  - `HermesListener` 支持自定义 bind；`/health` 返回 `version`/`protocol_version`/`max_text_length`
  - 新增 `GET /manifest`，返回版本、max_text_length、emotions/actions/interactions 清单，受 token 保护
  - `BubbleService.Show` 按 `MaxTextChars` 截断超长文字并记日志
  - DebugApi `/api/state`、`/api/config` 同步 `hermes_bind`、`max_bubble_chars`
  - 更新 `integrations/hermes/deskq-notify/SKILL.md`：版本协商、manifest 缓存、max_text_length、LAN 监听与 URL ACL 说明
  - 验证：/health 含版本与 max_text_length；/manifest 返回清单；token 校验 401；超长文字触发 bubble 截断日志；loopback 正常，非 loopback 绑定提示需 URL ACL

- [x] Hermes 消息网关推送接收（2026-08-22 完成）
  - 新建 `Core/HermesListener.cs`：HttpListener 仅绑 `127.0.0.1:12640`，`GET /health` + `POST /notify`；token 校验（`X-Deskq-Token` / `Authorization: Bearer`）、限速 30/min、body ≤64KB、统一 `{ok,error}` 响应
  - `LlmConfig` 新增 `hermes_enabled`/`hermes_port`/`hermes_token`（DPAPI 三件套）；启动时若启用且无 token 自动生成并加密保存；兼容明文 `hermes_token` 配置并自动加密
  - `PetWindow` 与 DebugApi 并列启停 HermesListener；UI 线程 `Form.Invoke` 串行执行气泡/表情/TTS/Lua `hermes` 事件
  - `BubbleService.Show` 加可选 `durationSec` 参数
  - `LuaHost` 暴露 `pet.hermes_info()` / `pet.copy_to_clipboard(text)`；`scripts/core/menus.lua` 加「复制 Hermes Token」菜单
  - DebugApi `/api/state` 与 `/api/config` 增加 hermes 状态/配置段
  - 提供 `integrations/hermes/deskq-notify/SKILL.md` 示例，教 Hermes agent 主动 POST 到桌宠
  - 验证：启动后 `GET /health` ok；带 token `POST /notify` 触发气泡/TTS/Lua 事件，`/api/state` 中 `requests` 累加；无 token/错 token 返回 401；超大 body 返回 413

- [x] 动作/交互插件化（2026-08-22 完成）
  - `scripts/core/state.lua` 瘦身为框架，提供 `register_action_candidate`；`scripts/core/autonomy.lua` 提供 `Autonomy.register_rule` / `Autonomy.register_option`；托盘菜单拆到 `scripts/core/menus.lua`
  - `assets/avatar/Kitsune/action/<name>/plugin.lua` 注册候选/描述/偏移；`assets/avatar/Kitsune/interaction/<name>/plugin.lua` 注册交互/描述/偏移/自治规则或选项
  - `assets/avatar/Kitsune/avatar_rule.lua` 仅保留默认状态与表情清单
  - `PetWindow` 加载顺序：`scripts/` → `avatar_rule.lua` → `action/**/*.lua` → `interaction/**/*.lua`
  - 新增动作流程：复制现有目录 → 改名 → 换帧 → 改 `plugin.lua` 的 `status/score/台词/选项`，零 core 改动
  - 修复：交互完成/打断后清空 StateMachine 抑制，让状态机立即切回 `action/*`
  - 验证：构建 0 警告；state eval 行为等价；autonomy sleep/comfort/work 均按优先级触发；交互打断后状态回到 `action/*`

- [x] 自主决策系统最终打磨（2026-08-22 完成）
  - 全局冷却：`LlmConfig.AutonomyCooldownSec`（默认 60s），`/api/config` 暴露；`autonomy.lua` 启动时进入冷却，任意决策成功后刷新冷却
  - 新增 Lua API `pet.get_config_num(name)`（先支持 autonomy_cooldown_sec 等配置键）
  - P0~P5 决策全部优先走读条交互：`休息/sleep`、`自主/eat`、`休息/nap`、`娱乐/music|walk`、`休息/bath`、`打工/coding|flyer`、无聊交互；失败回落瞬时动作
  - P5 打工：money≤50 且 energy≥40 且 mood≥30，冷却 10min，先 coding（需 Lv.2）后 flyer，失败不做假动画
  - 自主交互完成后置 `_autonomy_return_idle` flag，`state.lua` 下一 eval 切回 `action/standing`
  - `state.lua` 删除 `action/working_leafets` 候选，避免「假打工无收益」
  - `BubbleService.BubbleForm` 加 `ShowWithoutActivation => true`，修复气泡抢焦点
  - 验证：启动后 60s 内低 energy 不触发自主交互；money=10/energy=80/mood=80 触发 `打工/flyer`，完成后 money+10、状态回 standing；连续 eval 不再出现 working_leafets；`/api/logs` 可见 state/lua 完整决策链

- [x] 拆分 action 与 interaction 动作资源（2026-08-22 完成）
  - `assets/avatar/Kitsune/` 物理拆分为 `action/<动作>/`（状态机可选）与 `interaction/<动作>/`（只能由交互/商店/autonomy 触发）
  - 占位帧统一重命名为合法格式 `<动作>_000_1000.png`
  - 复制 `action/peeking|readingbook|footbath` 占位为 `interaction/walk|coding|bath`，保留状态机动作多样性
  - `state.lua` 候选只保留 `action/*`；`interactions/*.lua`、商店食物、autonomy fallback 全部改用 `interaction/*`
  - LLM status_hint 候选列表过滤为仅 `action/*`
  - `InteractionDef` 支持按亲密度分层 `say`；`interactions/*.lua` 全部改成 `{default,know,friend,love}` 表；严格向下回退
  - `expression/` 图标保留原始尺寸；同步 GUIDE.md / DBGAPI.md / ISSUE.md / TODO.md
  - 验证：构建 0 警告；多组 stats 下 `/api/state/eval` 不返回 `interaction/*`；交互/商店触发后正确进入 `interaction/*` 并返回 `action/*`

- [x] 交互对话拆分为开始/结束/打断三阶段（2026-08-22 完成）
  - `InteractionDef` 新增 `StartSay/StartSayTiers/StartEmotion`、`EndSay/EndSayTiers/EndEmotion`、`InterruptEmotion`
  - `InteractionService` 在 Start/Cancel/RouteSay 中分别触发 start/interrupt/end say+emotion
  - `LuaHost` 解析 `start_say`、`end_say`（旧 `say` 兼容）、`start_emotion`、`end_emotion`、`interrupt_emotion`
  - 所有 `interactions/*.lua` 补全三阶段台词与心情图标
  - 规则：`start_*` 和 `interrupt_*` 固定本地即时；`end_*` 按 `interaction_llm_ratio` 走 LLM，失败回落本地并触发 `end_emotion`
  - 验证：`favorability=0` 时 bath start 为 default、end 为 default；`favorability=60` 时 start/end 均命中 friend 层；cancel 后只触发 interrupt_say + interrupt_emotion
- [x] 修复快速切动画 Bitmap 已释放竞态（2026-08-22 完成）
  - `PetWindow.OnFrame` 在同步点先 `new Bitmap(frame)` 复制，再传给 `BeginInvoke`
  - 验证：循环快速切换 30 次 animation + 20 次 tick 无异常

- [x] Lua 接管 tick 衰减（2026-08-22 完成）
  - `Stats` double 化：energy/mood/favorability 内部按 double 计算，`Snapshot()` floor 给显示/LLM，`SnapshotRaw()` 给 Lua
  - `Stats.Tick()` 删除硬编码 -1/-1，改为触发 `Ticked` 事件，由 Lua `tick_enhanced.lua` 接管非线性衰减、时段倍率、活动修正、好感度自然增长
  - `LuaHost` 新增 `time_hour/time_now/get_status/set_num/get_num/get_config_num/start_interaction/log/is_interacting`，`add_stat` 改为 double
  - 好感度自然增长按用户要求改为每 tick +1/60（即约每 30min +1）
  - 洗澡交互 `rest_bath.lua` 设置 `just_bathed` flag，`tick_enhanced.lua` 负责 30min 过期，`state.lua` 让 feelinghigh 受益
  - 验证：手动触发 `tick` 事件后 energy/mood 按规则下降；`interaction_complete bath` 正确置 flag

- [x] 状态机 v2（sidereview 合并）（2026-08-22 完成）
  - 时段权重 / 冷却机制 / 好感度分层台词全部合入 `scripts/core/state.lua`
  - 新增 4 个菜单（当前时段/撒娇/摸摸头/喂食），保留原"打招呼"
  - 新增交互 `fun_walk.lua` / `rest_bath.lua` / `self_eat.lua`，新增商品 `chocolate.lua`
  - 为适配本工程 MoonSharp，去掉 `ipairs`/`pairs`，改写为 numeric for

- [x] 评分制状态机（2026-08-22 完成）
  - Lua `get_status` 重写为候选表评分制：`score(stats)` 系数累加 + `sticky` 当前状态加成 + `jitter` 随机抖动，取最高分
  - 每个候选自带 `mood`（心情图标）与 `say` 台词池；硬性阈值改用大额加分表达，不再 if-return 链
  - 状态机冷却惩罚仅对非当前状态生效，修复当前状态被自己的冷却时间顶掉的无限乒乓 bug
  - C# `StateMachine` 在状态切换成功时按 `state_say_chance` 概率弹气泡，状态未变时按 `state_idle_say_chance` + `state_idle_say_cooldown_sec` 冷却触发停留闲聊；状态切换时记 `state` 日志（old→new + stats + flags）
  - `LlmConfig` 新增 5 个可配置字段：`state_sticky` / `state_jitter` / `state_say_chance` / `state_idle_say_chance` / `state_idle_say_cooldown_sec`；`/api/config` 暴露
  - `LuaHost.EvalStatus` 注入 `current` 与 opts 表，`/api/state/eval` 响应扩展 `{evaluated, current, mood, say}`
  - 验证：构建 0 警告；不同 energy/mood 组合求值映射符合预期（如 90/90→feelinghigh、80/80→peeking、50/50→sitting、80/10→feelingbad、10/50→sleeping）

- [ ] 表情差分渲染：`action/<动作>/diff/<表情>/` 与主体帧叠加合成（目录约定已定，占位目录为空，素材到位后实现）

## 已完成（本阶段追加）
- [x] hermes/openclaw 等 session 维持放在远端（2026-08-20 完成）
  - **调研结论**（hermes API Server 文档，8642 端口）：`/v1/chat/completions` 无状态；`/v1/responses` 支持服务端会话（`previous_response_id` 链式 / `conversation` 命名会话自动接续，SQLite 持久化 LRU 100 条）；`X-Hermes-Session-Key` 长期记忆隔离；system prompt 经 `instructions` 叠加传入；`/api/sessions/*` REST 会话管理
  - **实施**：config.json 新增 `api_mode`（chat 默认 | responses）+ `conversation`（默认 desq）；LlmClient 新增 responses 路径（instructions+input+conversation+store:true，解析 output 中 output_text），404 自动回落 chat 模式记 WARN；ChatCache 保留作审计/降级；`/api/config` 暴露新字段
  - **三个待定问题定论**：Q1 JSON schema → 指令照发，实测 hermes agent 严格遵守（emotion/status_hint 正常解析）；Q2 conversation → 固定可配（默认 `desq`，config.json 改名即开新会话）；Q3 ChatCache → 保留作审计/降级
  - **验证**：对 192.168.0.105 实测两轮 real 对话（"我最喜欢的水果是芒果"→"我最喜欢的水果是什么？"），第二轮仅发 instructions+input 仍答对，远端会话维持确认；构建 0 警告
- [x] sdavatar 主体动作 + 心情图标（2026-08-20 完成）
  - **Avatar pack**：config.json `avatar_pack`（默认 Kitsune，空回落 legacy 根）；`AvatarPaths.Resolve` 统一解析；pack 模式帧不缩放（窗口随帧 386×386），legacy 仍 150
  - **初始状态 Lua 注册**：`pet.set_default_status`（avatar_rule.lua 选 standing）；加载顺序 scripts/ → avatar_rule.lua → SetStatus
  - **心情图标**：ExpressionService，128×128 原大直绘（layered 小窗无气泡壳），宠物右上角跟随，3s 自动消失；清单优先 avatar_rule.lua `pet.register_expression(key, desc)`，回落文件扫描
  - **触发源**：状态机（get_status 返回 `{status=, mood=}`，mood 变化弹图标，清空后可重触发）/ LLM emotion 字段（首次消费）/ Lua `pet.show_expression` / `POST /api/expression`
  - **修复**：Animator/TrayService 排除保留目录 diff/expression（diff 被随机命中导致动画加载失败的潜在 bug）；LLM 照抄 "key(描述)" → prompt 澄清 + MatchKey 容错匹配（均记 ISSUE.md）；Animator.Start 立即补发首帧
  - **验证**：pack 模式（status=action/standing、窗口 386、11 表情带描述、手动/状态机/LLM 三源触发）与 legacy 回落（Default/*、150 窗口）均通过；构建 0 警告
- [x] 心情图标 per-action 偏移补偿（2026-08-20 完成）：standing 帧实测 bbox (109,20)-(296,365) 右透明带 90px；`pet.register_expression_offset(action, dx, dy)` 入 avatar_rule.lua（standing: -94,+50 → 主体右缘外 4px 肩部高度）；Animator 新增 StatusChanged 事件，切换动作即时重排
- [x] 托盘「位置记录」默认启动位置（2026-08-20 完成）：托盘菜单新增「位置记录」，当前窗口位置写入 config.json `window_x/window_y`；启动时应用（越出所有屏幕工作区则忽略回落默认），pack 首帧自适应时不再做右下角重定位；`/api/config` 暴露该字段
- [x] 气泡/心情图标时长可配置（2026-08-20 完成）：config.json 新增 `bubble_duration_scale/_min/_max`（气泡=字数/5×scale clamp min~max，默认 1.0/3/12）与 `expression_duration_sec`（心情图标默认 3s，Lua `pet.show_expression`/API 传参优先）；`/api/config` 暴露；自定义值重启生效实测通过

## 已完成
- [x] 鼠标悬停显示状态卡（便贴纸主题：素材+css 可换肤；数值+状态条；snapshot 端点验证通过）
- [x] 自定义 User Prompt（config.json user_prompt 替换人设段，API 读写，real 对话验证通过）
- [x] TTS 音色选择（枚举 SAPI 音色 / config.json tts_voice / 托盘+API 切换）+ 文本过滤管线（正则→Lua filter_tts→TTS）
- [x] M1 / M2 / M3 全部
- [x] M4 全部实现（构建 0 警告 0 错误，config.json 自动生成）
- [x] M4 人工验收（真实 LLM 对话 → 气泡返回 / TTS 播放 / status_hint 状态切换均正常）
- [x] M4.5 调试 API：DebugLog 环形日志 + DebugApi 全量端点
- [x] chat dry 模式（无 key 验证完整对话管线）
- [x] DBGAPI.md 文档
- [x] curl 端到端验收全部通过
