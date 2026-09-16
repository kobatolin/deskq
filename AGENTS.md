# AGENTS.md

Windows 桌宠（C# WinForms, net10.0-windows）。工作流：改代码 → 构建 → 通过调试 API 验证（不要靠 GUI 人工验证）。

## 环境（WSL2 陷阱）

- WSL 内**没有** dotnet。用 Windows 侧 SDK：`"/mnt/c/Program Files/dotnet/dotnet.exe"`（10.0.400）
- 路径必须为正斜杠 Windows 路径：`'D:/workspace/deskq/desq.csproj'`。反斜杠路径会报 MSB1009 "项目文件不存在"
- 构建：`dotnet build 'D:/workspace/deskq/desq.csproj' -v q`
- 启动/查杀：用 `powershell.exe -NoProfile -Command "Start-Process 'D:\\workspace\\deskq\\bin\\Debug\\net10.0-windows\\desq.exe'"` 启动（立即返回）；**不要**用 `cmd.exe /c start "" <exe>`（会挂住 bash 等超时）；`tasklist.exe /FI "IMAGENAME eq desq.exe"`（是 `/FI` 不是 `//FI`）；`taskkill.exe /F /IM desq.exe`
- WSL 的 curl 无法访问 Windows localhost，测试 API 用 `"/mnt/c/Windows/System32/curl.exe"`

## 验证方式：调试 HTTP API（核心）

- Debug 构建默认开，`http://127.0.0.1:12580`，端点与 curl 示例见 **DBGAPI.md**
- 冒烟流程：启动 exe → `GET /api/health` → `POST /api/state` 确认各模块状态 → `taskkill`
- POST 必须带 body（无字段发 `{}`），否则 HttpListener 返回 411
- 对话验证用 `POST /api/chat {"mode":"dry"}`，不烧 token 走完整管线；real 模式需用户已配 api_key（本地 Ollama `127.0.0.1:11434`）
- 无单元测试、无 lint 配置；构建 0 警告 + API 验证即验收标准

## 文档纪律（用户明确要求）

- **PLAN.md** 阶段计划、**TODO.md** 当前任务、**ISSUE.md** 问题记录（现象/原因/方案/状态格式）——完成任务要同步勾选；发现的 bug 修完后记 ISSUE.md
- **GUIDE.md** 项目目标/设计决策；**DBGAPI.md** 调试端点表（改端点时同步）；**LUA-API.md** Lua 插件编写手册（pet.* API/事件/注册点契约，改 LuaHost 或 scripts/core 框架时同步）

## 架构要点（易错）

- 动画资源：avatar pack 内 PNG 序列帧，`assets/avatar/<pack>/action/<name>/` 与 `interaction/<name>/`，帧时长编码在文件名 `名字_序号_时长ms.png`（解析要宽松，存在 `从右边爬上000_125.png` 这类无前缀下划线命名）。数字子目录拼接为一段动画，命名子目录随机选一个
- **绝不预加载全部帧**（全量预载整包帧解码内存不可控；历史 vup 资源 2909 张 1000×1000 约 11GB，见 ISSUE.md）——Animator 按需加载、切换释放，已在 ISSUE.md 记录
- 运行时变换：`Animator` 支持 `FlipX`/`FlipY`、`RotationDeg`（任意角度，绕中心，包围盒自动扩大）、`Scale`（0.05~10）；通过 Lua `pet.set_flip/set_rotate/set_scale` 或 DebugApi `/api/state.transform` 观察；`SetStatus` 成功切动作时自动复位恒等变换，防止残留变换污染新动画
- 状态机规则由 `assets/avatar/<pack>/action/<name>/plugin.lua` 通过 `register_action_candidate` 注册，`scripts/core/state.lua` 提供 `get_status(stats, flags)` 框架（MoonSharp 沙箱）；回落链 `variant → category/Nomal` 在 Animator 内（legacy 的 `Default/Nomal` 全局回落已移除）
- 历史 bug 勿回退：`UpdateLayeredWindow` 的 `pptDst` 必须传 NULL（否则窗口跳回左上角）；Microsoft.Data.Sqlite 连接串必须 `Pooling=False`，导出用 `VACUUM INTO`（否则文件锁 IOException）
- UI 线程：DebugApi / HermesListener 收到的请求一律 `Form.Invoke` 封送后再碰 stats/animator/tray
- 悬浮窗焦点：`BubbleForm` / `IconForm` / `StatusCardForm` / `ProgressForm` 统一设置 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`，避免在输入对话框/其他应用前抢焦点；**`PetWindow` 也带 `WS_EX_NOACTIVATE`**（常驻窗不吃焦点，拖动靠 mouse capture 不受影响），avatar/托盘菜单经 `CaptureMenuFocus/RestoreMenuFocus`（Opening 记录前台是否对话窗、Closed 按记录 Activate 还给它）防止菜单关闭后焦点回落丢失。**绝不使用 `Form.TopMost` 属性**（setter 的 `SetWindowPos(HWND_TOPMOST)` 不带 `SWP_NOACTIVATE`，CreateHandle 时同步激活窗口，NOACTIVATE 也挡不住）：置顶一律走 `CreateParams` 的 `WS_EX_TOPMOST`，运行时切换用 `NativeMethods.SetTopMostNoActivate`；PetWindow 置顶状态为 `TopMostCurrent`/`SetTopMost`。排查焦点问题用 `Core/FocusWatch`（随 debug API 启停，前台切换写 DebugLog `focus` 模块，本进程窗体映射出类型名）
- 悬浮窗跟随：`BubbleService` / `ExpressionService` / `StatusCardService` / `InteractionService` 均订阅 `PetWindow.Move` 事件，拖动 avatar 时实时重算位置并 clamp 到当前屏幕工作区
- Agent 推送接收端（HermesListener）：config `hermes_bind` 默认 `127.0.0.1`，可改为 `+` 或具体 IP 暴露到局域网；Windows 非 loopback 绑定需 `netsh http add urlacl`。`POST /notify` 经 token 校验、限速、body 大小限制后 `Form.Invoke` 串行执行气泡/表情/TTS/Lua 事件；`GET /manifest` 返回版本与表情/动作/交互清单，受 token 保护
- avatar 右键菜单：`Core/AvatarMenuService` 在 `PetWindow.MouseDown` 右键分支弹出；菜单模型按「交互类 / 商店 / 对话 / 互动行为」分组，由 `InteractionService` / `ShopService` / `TrayService.ScriptMenuEntries` 实时构建；不可用项禁用并附原因
- 状态机全局冷却：`StateMachine.Evaluate` 自动切换受 `state_switch_cooldown_sec`（默认 60s，0=关闭）限制，冷却中记 skip 日志；mood/say 不受影响，手动切换（status_hint/交互/商店/托盘/API）不经过也不刷新该 C# 冷却钟。**例外：交互结束边界**（`InteractionService.FinishActive`）调 `Evaluate(ignoreGlobalCooldown: true)` 绕过该冷却一次——交互本身已独占整个 duration，结束时刻是天然决策点，否则桌宠会停在 interaction 画面直到冷却过期；同一边界先调 `StateMachine.HoldFeedback(5s)` 挂起状态机的 say/mood 输出（防新状态入场台词/mood 表情顶掉交互收尾台词，见 ISSUE.md），状态切换本身不延迟。**`status_changed` Lua 事件走 `Animator.StatusChanged` 咽喉点**——一切成功切换（自动/手动/Lua set_status/交互/商店）都触发，state.lua 据此写 `_last_<status>` 冷却；`Stats.Changed` 不直接触发 Evaluate，经 1s 去抖定时器合批（避免 add_stat 突发逐次全量评分与撕裂快照）；Stats setter 值未变（clamp 后相同）不发 Changed
- 单实例：`Program.cs` 命名 Mutex `desq-single-instance`，双开会抢 Debug API 端口且双写 SQLite，第二个实例弹提示后退出
- 组合根布局（2026-08-29 清理）：**`Core/AppHost`（非 Form）拥有全部服务**——构造接线/Start/Shutdown 在 `AppHost.Lifecycle.cs`，通知/气泡/TTS/配置写在 `AppHost.Facade.cs`，聊天管线+prompt 组装在 `AppHost.Chat.cs`，子窗口单例/菜单焦点在 `AppHost.Windows.cs`；`Core/PetWindow` 是纯窗口（chrome/SetFrame/拖拽/TopMost），经 `Host` 回调 Start/Shutdown、经 `DragStarted/DragEnded/AvatarMenuRequested` 事件上报；`DebugApi`/`HermesListener`/`TrayService`/`AvatarMenuService`/`ChatWindow` 均依赖 AppHost（窗口成员走 `host.Window.*`）；入口 `Program.cs`：`new AppHost()` → `Application.Run(host.Window)`；P/Invoke 在 `Core/NativeMethods.cs`；托盘动态菜单在 `TrayService`（BindDynamicMenus）；数据命令在 `Core/DataCommands`；TTS 文本预处理在 `Tts/TtsTextPipeline`；LLM 回复 key 容错匹配在 `Llm/LlmReplyKeyMatcher`
- **DebugApi 布局（2026-08-30 拆分）**：`Core/DebugApi/` 子目录 7 个 partial——主文件 `DebugApi.cs`（监听器/应答信封/**路由表** `Map`/`MapPrefix`+`BuildRoutes`/`ApiRequest` 懒解析 body+字段助手/共享 helper `Ui`/`HandleLogWindow`/`GridWindowAction`/`MoveTo`）+ 域文件 Meta/State/Chat/Push/Shop/Chrome；**加端点 = 域文件 Register 里一行 Map + 一个 handler 方法**；两个 grid 窗口（shop/inventory）与两个 log 窗口（chat/push）的 action 分发分别走共享 helper，勿再各写一套 switch
- i18n：`Core/I18n` 静态类，扁平点分层 key（值=string|string[]），三层来源叠加（补丁包 输出目录 `lang/<code>.json` > 插件 `assets/**/lang/` > 嵌入 `lang/zh-cn.json`+`en.json` EmbeddedResource），查找链 当前语言→en→zh-cn，全 miss 记 missing-key（`GET /api/i18n` 审计，验收要求为空）。C# 侧一律 `I18n.T/TList/TextOr/TryText`；Lua 侧 `pet.t/pet.t_list`（**"." 前缀糖仅插件加载顶层有效**，回调内用需先存 local）；注册 API（shop_item/interaction/status_desc/expression）文案字段可省略走约定键（前缀按插件目录推导：item.<kind>.<id>. / interaction.<dir>. / action.<pack>.<name>. / avatar.<pack>.）。**插件 `lang/` 是 Animator 保留目录（ReservedDirs={diff,lang}），新增插件目录约定必须同步检查 Animator/TrayService 目录扫描**（ISSUE.md 有 avatar 不可见事故）；avatar pack lang 支持 bare key `prompt.persona`（人设，LLM 拼装顺序 内置→avatar→user_prompt，段间 \n 分隔）与保留段 `"global"`（无前缀入全局 key 空间，core 脚本人格台词走这里；pack lang 由 `LuaHost.PreloadPluginLang` 在 scripts 加载前预载）。**注释语言约定（M24）**：C# 与 scripts/core 框架 lua 注释一律英文；插件 plugin.lua 注释双语（中文块在前、英文逐行对照紧随其后），新增插件注释按此写
- Lua 持久 KV：`pet.store_set/get/delete`（number/string，key ≤64、string ≤4096），内存字典存 `PetContext.Store`（值带 `n:`/`s:` 类型前缀），随 `Persistence.SaveState/LoadState` 落 kv 行 `lua_store`（与 flags 同生命周期）；`pet.set_num` 仍是内存态冷却专用，**不要**改成持久；调试端点 `/api/store` 镜像 `/api/flags`
- Lua 定时器：`pet.after/every/cancel_timer`（id 回调，间隔 ≥0.2s，上限 64），LuaHost 内置 250ms WinForms Timer 泵（UI 线程），**不持久**；带可选参数的 pet.* API 注意 Void→Nil 转换（ISSUE.md）
- Lua 位置/屏幕/系统接口（M25）：`pet.get_pos/set_pos/screen/screens/is_dragging/foreground_window/sys_info`——C# 只暴露原始能力（set_pos clamp 到目标屏 WorkingArea、不写盘；foreground_window 返回裸信息，shell/全屏过滤由 Lua 判断），避让/自主移动等行为逻辑一律 Lua 侧实现；`Core/SystemProbe` 后台线程采样 cpu/ram 缓存快照（cpu 用 GetSystemTimes 差值，避开 PerformanceCounter 本地化坑），PetContext 持 `Window`/`SysProbe` 引用；调试用 `POST /api/lua/eval` 验证
- Lua 自定义状态机：`scripts/core/events.lua`（priority/once/filter 事件总线）+ `scripts/core/fsm.lua`（Fsm.define/start/stop/transition，timeout→pet.after、on_tick→pet.every、persist→store）；接管协议 = 置 flag `_fsm_active`，state.lua 的 `get_status` 与 autonomy 主循环经共享闸门 `Autonomy.decision_blocked()` 休眠让位；**最后一个 FSM stop 时重启 `_autonomy_last_any`**（`_last_<status>` 无需刷新：FSM 内 set_status 经咽喉点自动记账），否则交还后 autonomy 按陈旧冷却立即动作
- 商店购买：`ShopService.Buy` 的 food/tool 不弹 `def.Say`（进食/使用台词留给 `UseItem`），购买统一提示「买到了…已放入仓库」
- 物品插件化：`assets/item/<kind>/<id>/plugin.lua`（kind ∈ food/gift/tool，须与目录分组一致）+ 可选 `icon.png`；`register_shop_item` 支持 `emotion`（使用时心情图标）、`desc`（面板描述）与 `on_buy`/`on_use` 回调；LuaHost 校验 id/kind 与目录名一致（WARN）并探测 icon.png 入 `ShopItemDef.IconPath`；新增物品 = 新建目录，零 core 改动
- 面板描述约定：商店/仓库选中物品时在右侧 icon 下方、按钮上方显示 `desc`——**每行最多 10 个汉字空间**（`WrapDescription` 全角=1/半角=0.5 单位计），**最多 3 行**，超长第三行截断「…」，避头点（行首标点挤回上行）；布局：preview 140/icon 110、信息行步进 22、描述区为按钮上方固定槽位、按钮 `buy.margin-bottom`（12）；新物品 desc 控制在 30 汉字单位内
- 商店界面：`Ui/ShopWindow` 1280×640 自绘**交互**窗口（要焦点，区别于悬浮窗的 NOACTIVATE）；样式全走 theme.css `shop.*` 选择器（复用 Themes 体系，随 `ui_theme` 换肤），标题/按钮纯 GDI 文字绘制（无图片素材）；Tab 分类 + 滚轮滚动 + 详情面板；单例由 `PetWindow.OpenShopWindow` 管理；调试 `POST /api/shop-window`（open/close/tab/select/scroll）
- 物品网格窗口基类：`Ui/ItemGridWindow` 是商店窗/仓库窗（`Ui/InventoryWindow`）的共同基类——主题选择器按前缀读取（`.inventory.*` 缺失回落 `.shop.*`）；标题区画 TitleText（`.logo` 字体）、按钮画 ActionText（纯 GDI，不用图片素材）；子类钩子 TabDefs/GetEntriesForTab/ActionVisible/ActionEnabled/DoAction/PanelLines；仓库窗「使用」仅 food 显示、tool 隐藏；两窗订阅 `Inventory.Changed` 自动刷新；选中条目消失（用完）时 SelectedId 自动落空
- 对话窗口：`Ui/ChatWindow` 继承 `Ui/ChatLogWindow`（主题选择器按 `prefix` 读取，chatlog=推送记录/chat=对话）；布局按当前 Size 动态计算（theme 中 title/close/list 绝对值解释为参考尺寸边距），**ChatWindow 八向可拖缩放**（WM_NCHITTEST + WM_GETMINMAXINFO 最小 360×480）；**气泡宽度随窗口自适应**——`bubble.max-width` 同样按参考边距解释（参考列表宽 448 - max-width 320 = 恒定侧边距 128），宽度变化才 `Relayout()` 重测量；底部输入区 = 无边框多行 TextBox + 自绘发送按钮（busy 置灰）+ 快捷键提示行；**缩放防闪**：`WS_EX_COMPOSITED`（原生 TextBox 与父窗统一合成）+ OnPaint 先 `g.Clear(_bg)` 填满客户区；**勿**把 Region/LayoutInput 延迟到 ResizeEnd（自绘元素实时跟随与原生控件/Region 滞后错位，见 ISSUE.md）；发送键位 `chat_send_shortcut`（enter 默认 / ctrl_enter）；发送管线 `PetWindow.SubmitChatAsync`（用户消息立即入库 → `ChatThinkingChanged` 事件 → LLM → `ApplyAssistantReply`），**思考中占位**为窗口内伪 Msg（`ExtraTailMsgs`，动画不入库），失败临时气泡亦不入库；托盘/avatar「对话」单入口（InputDialog 仅剩设置 API Key）；调试 `/api/chat-window` 支持 resize/input/send（`mode:"dry"` 免 token，600ms 时延）
- 对话记录窗口：`Ui/ChatLogWindow` 480×640 聊天气泡风（assistant 左/user 右）；数据 `Persistence.ReadDialogue`（**返回 id 升序**，原有 `rows.Reverse()`），分页 beforeId；**日志全文存储**（硬上限 `DialogueMaxChars`=65535），气泡 `max_bubble_chars` 只截显示文本不进日志；订阅 `DialogueAppended` 实时刷新（贴底跟随）；滚顶自动翻页；调试 `POST /api/push-window` 同套 action（open/close/scroll/older/move/minimize/restore/copy）
- 对话/推送记录窗通用（ChatLogWindow 基类，M28/M29/M30）：**普通任务栏窗口**（`ShowInTaskbar=true` + 嵌入 `desq.icon.icon_256x256.ico`，**不再 TopMost**），自绘最小化按钮在关闭 X 左侧（`.{prefix}.min` 选择器，命中跳过拖动、`WindowState=Minimized` 任务栏还原）；**气泡复制按钮常显**在气泡下内角落（assistant 右下/user 左下，纯 GDI 双方块 glyph，`.{prefix}.bubble.copy` 选择器；仅持久消息 Id≠0，命中区随 OnPaint 重建，点击 `Clipboard.SetText` + 800ms 高亮反馈）；**记住上次关闭位置与尺寸**——`config.json` 的 `chat_window_x/y/w/h`、`push_window_x/y`，`FormClosing` 时保存（覆盖 Application.Exit 场景；**最小化时必须取 `RestoreBounds`**，否则位置存到 -32000、尺寸存成最小化态），打开时经多屏 sanity 检查（同 avatar `window_x/y` 的 50×50 相交判定）传入 `startLocation`/`startSize`（尺寸 clamp ≥360×480；推送窗不记尺寸）；**滚动条可拖动**（thumb 拖拽 + track 点击翻页，`_scrollGrabOffset` 比例映射），**「回到底部」图标按钮钉在滚动轨道正下方**（`.{prefix}.scroll.bottom` 选择器，双下箭头+底线纯 GDI，点击 `StickToBottom` 保留已翻页历史）；**改宽度必须保持滚动位置**——`OnResize` 里 `Relayout()` 会使 `_contentHeight=-1`，**绝不能随后用 `MaxScroll()` clamp `_scroll`**（会把滚动钳到 0 = 跳顶 bug，见 ISSUE.md），应先记 `_pendingResize`（贴底或比例）在 OnPaint 重测量后恢复
- 推送记录：推送 API `/notify` 校验全过后入库 `push_log(id/ts/text/emotion/tts)`；`ChatLogWindow` 数据源已泛化为 `LogSource`（对话/推送两窗共用，`POST /api/push-window` 同套 action），推送记录全左气泡、时间戳附 emotion/TTS 标记；`GET /api/pushlog` 读表；测试 notify 时 PowerShell 解密 config `hermes_token_enc` 后注意去掉输出尾部 `\r`（否则 HTTP.SYS 直接 400）
- MCP sidecar：`integrations/mcp/desq-pet/server.py`（Python，mcp SDK 2.0 的 `mcp.server.mcpserver.MCPServer`——1.x 的 fastmcp 模块已移除）提供 Streamable HTTP MCP 服务（默认 12641），16 个工具全部映射 Debug API；`Core/McpSidecar` spawn python 子进程（py → python 回退），环境变量注入 bind/port/api_base/token（复用 hermes_token），**KILL_ON_JOB_CLOSE Job Object 防 taskkill/崩溃孤儿**；推送统一管线是 `PetWindow.HandleNotify`（HermesListener 与 `POST /api/notify` 共用）；sidecar 依赖 Debug API 作上游（Release 需 `debug_api_enabled: true`）；Store Python 真实进程名是 `python3.13.exe`（`python` 是别名，Get-Process python 杀不到）
- 回复长度三层约束（勿混淆）：`max_reply_chars`（默认 120）= **TTS 朗读上限** + system prompt 简短提示，**不做存储截断**（ISSUE.md：曾因此在解析层截断导致日志丢全文）；`max_bubble_chars`（默认 200）= 气泡显示截断；日志仅受 `DialogueMaxChars`=65535 硬上限

## 配置

- `config.json`（输出目录）：api_key 用 DPAPI 加密，**不要**明文写入或提交；`debug_api_enabled` null 时 Debug 开/Release 关
- `hermes_enabled` / `hermes_bind` / `hermes_port` / `hermes_token` / `max_bubble_chars`：Agent 推送接收端配置；token 用 DPAPI 加密，`hermes_enabled` null 时默认开启，`hermes_bind` 默认 `127.0.0.1`；改为 `+` 或具体 IP 暴露到局域网时需要 URL ACL
- `mcp_enabled` / `mcp_bind` / `mcp_port`：MCP sidecar 配置；`mcp_enabled` null 时默认开启，`mcp_bind` 默认 `127.0.0.1`（`+` 视为 `0.0.0.0`），`mcp_port` 默认 12641；认证复用 hermes_token；Python socket 不走 HTTP.SYS，LAN 暴露只需防火墙放行（无需 URL ACL）；需 Windows Python ≥3.10 + `pip install --user mcp httpx`
- `state_switch_cooldown_sec`：状态机自动切换全局冷却秒数（默认 60，0=关闭），`/api/config` 可见
- `sys_probe_interval_ms`：SystemProbe 采样间隔（默认 2000，下限 500），`/api/config` 可见
- `ui_language`：界面语言（null/auto=跟随 OS，中文→zh-cn 否则 en；补丁语言包填语言码如 ja），**改后重启生效**，`/api/config` 可见；**TTS 音色列表随之过滤**（GetVoices 按语言码过滤、无匹配回落全量；Edge 默认音色 zh→Xiaoxiao / 其他→Aria）
- `chat_send_shortcut`：对话窗口发送键位，`enter`（默认，Enter 发送 / Ctrl+Enter 换行）或 `ctrl_enter`（反向），`/api/config` 可见
