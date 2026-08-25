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

- 动画资源：VPet 风格序列帧，`assets/avatar/<category>/<variant>/`，帧时长编码在文件名 `名字_序号_时长ms.png`（解析要宽松，存在 `从右边爬上000_125.png` 这类无前缀下划线命名）。数字子目录拼接为一段动画，命名子目录随机选一个
- **绝不预加载全部帧**（2909 张 1000×1000 解码约 11GB）——Animator 按需加载、切换释放，已在 ISSUE.md 记录
- 状态机规则由 `assets/avatar/<pack>/action/<name>/plugin.lua` 通过 `register_action_candidate` 注册，`scripts/core/state.lua` 提供 `get_status(stats, flags)` 框架（MoonSharp 沙箱）；回落链 `variant → Nomal → Default/Nomal` 在 Animator 内
- 历史 bug 勿回退：`UpdateLayeredWindow` 的 `pptDst` 必须传 NULL（否则窗口跳回左上角）；Microsoft.Data.Sqlite 连接串必须 `Pooling=False`，导出用 `VACUUM INTO`（否则文件锁 IOException）
- UI 线程：DebugApi / HermesListener 收到的请求一律 `Form.Invoke` 封送后再碰 stats/animator/tray
- 悬浮窗焦点：`BubbleForm` / `IconForm` / `StatusCardForm` / `ProgressForm` 统一设置 `ShowWithoutActivation` + `WS_EX_NOACTIVATE`，避免在输入对话框/其他应用前抢焦点；**`PetWindow` 也带 `WS_EX_NOACTIVATE`**（常驻窗不吃焦点，拖动靠 mouse capture 不受影响），avatar/托盘菜单经 `CaptureMenuFocus/RestoreMenuFocus`（Opening 记录前台是否对话窗、Closed 按记录 Activate 还给它）防止菜单关闭后焦点回落丢失。**绝不使用 `Form.TopMost` 属性**（setter 的 `SetWindowPos(HWND_TOPMOST)` 不带 `SWP_NOACTIVATE`，CreateHandle 时同步激活窗口，NOACTIVATE 也挡不住）：置顶一律走 `CreateParams` 的 `WS_EX_TOPMOST`，运行时切换用 `NativeMethods.SetTopMostNoActivate`；PetWindow 置顶状态为 `TopMostCurrent`/`SetTopMost`。排查焦点问题用 `Core/FocusWatch`（随 debug API 启停，前台切换写 DebugLog `focus` 模块，本进程窗体映射出类型名）
- 悬浮窗跟随：`BubbleService` / `ExpressionService` / `StatusCardService` / `InteractionService` 均订阅 `PetWindow.Move` 事件，拖动 avatar 时实时重算位置并 clamp 到当前屏幕工作区
- HermesListener 接收端：config `hermes_bind` 默认 `127.0.0.1`，可改为 `+` 或具体 IP 暴露到局域网；Windows 非 loopback 绑定需 `netsh http add urlacl`。`POST /notify` 经 token 校验、限速、body 大小限制后 `Form.Invoke` 串行执行气泡/表情/TTS/Lua 事件；`GET /manifest` 返回版本与表情/动作/交互清单，受 token 保护
- avatar 右键菜单：`Core/AvatarMenuService` 在 `PetWindow.MouseDown` 右键分支弹出；菜单模型按「交互类 / 商店 / 对话 / 互动行为」分组，由 `InteractionService` / `ShopService` / `TrayService.ScriptMenuEntries` 实时构建；不可用项禁用并附原因
- 状态机全局冷却：`StateMachine.Evaluate` 自动切换受 `state_switch_cooldown_sec`（默认 60s，0=关闭）限制，冷却中记 skip 日志；mood/say 不受影响，手动切换（status_hint/交互/商店/托盘/API）不经过也不刷新冷却钟
- 单实例：`Program.cs` 命名 Mutex `desq-single-instance`，双开会抢 Debug API 端口且双写 SQLite，第二个实例弹提示后退出
- Lua 持久 KV：`pet.store_set/get/delete`（number/string，key ≤64、string ≤4096），内存字典存 `PetContext.Store`（值带 `n:`/`s:` 类型前缀），随 `Persistence.SaveState/LoadState` 落 kv 行 `lua_store`（与 flags 同生命周期）；`pet.set_num` 仍是内存态冷却专用，**不要**改成持久；调试端点 `/api/store` 镜像 `/api/flags`
- Lua 定时器：`pet.after/every/cancel_timer`（id 回调，间隔 ≥0.2s，上限 64），LuaHost 内置 250ms WinForms Timer 泵（UI 线程），**不持久**；带可选参数的 pet.* API 注意 Void→Nil 转换（ISSUE.md）
- Lua 自定义状态机：`scripts/core/events.lua`（priority/once/filter 事件总线）+ `scripts/core/fsm.lua`（Fsm.define/start/stop/transition，timeout→pet.after、on_tick→pet.every、persist→store）；接管协议 = 置 flag `_fsm_active`，state.lua 的 `get_status` 与 autonomy 主循环检测到后休眠让位；**最后一个 FSM stop 时刷新冷却**（当前状态 `_last_` 时间戳 + `_autonomy_last_any`），否则交还后主状态机按陈旧冷却跳变
- 商店购买：`ShopService.Buy` 的 food/tool 不弹 `def.Say`（进食/使用台词留给 `UseItem`），购买统一提示「买到了…已放入仓库」
- 物品插件化：`assets/item/<kind>/<id>/plugin.lua`（kind ∈ food/gift/tool，须与目录分组一致）+ 可选 `icon.png`；`register_shop_item` 支持 `emotion`（使用时心情图标）、`desc`（面板描述）与 `on_buy`/`on_use` 回调；LuaHost 校验 id/kind 与目录名一致（WARN）并探测 icon.png 入 `ShopItemDef.IconPath`；新增物品 = 新建目录，零 core 改动
- 面板描述约定：商店/仓库选中物品时在右侧 icon 下方、按钮上方显示 `desc`——**每行最多 10 个汉字空间**（`WrapDescription` 全角=1/半角=0.5 单位计），**最多 3 行**，超长第三行截断「…」，避头点（行首标点挤回上行）；布局：preview 140/icon 110、信息行步进 22、描述区为按钮上方固定槽位、按钮 `buy.margin-bottom`（12）；新物品 desc 控制在 30 汉字单位内
- 商店界面：`Ui/ShopWindow` 1280×640 自绘**交互**窗口（要焦点，区别于悬浮窗的 NOACTIVATE）；样式全走 theme.css `shop.*` 选择器（复用 Themes 体系，随 `ui_theme` 换肤），素材 shop_logo/shop_buy.png 在主题目录；Tab 分类 + 滚轮滚动 + 详情面板；单例由 `PetWindow.OpenShopWindow` 管理；调试 `POST /api/shop-window`（open/close/tab/select/scroll）
- 物品网格窗口基类：`Ui/ItemGridWindow` 是商店窗/仓库窗（`Ui/InventoryWindow`）的共同基类——主题选择器按前缀读取（`.inventory.*` 缺失回落 `.shop.*`，**logo/buy 按钮图为窗口专属素材不回落**，无素材时分别画 TitleText/GDI 自绘 ActionText 按钮）；子类钩子 TabDefs/GetEntriesForTab/ActionVisible/ActionEnabled/DoAction/PanelLines；仓库窗「使用」仅 food 显示、tool 隐藏；两窗订阅 `Inventory.Changed` 自动刷新；选中条目消失（用完）时 SelectedId 自动落空
- 对话窗口：`Ui/ChatWindow` 继承 `Ui/ChatLogWindow`（主题选择器按 `prefix` 读取，chatlog=推送记录/chat=对话）；布局按当前 Size 动态计算（theme 中 title/close/list 绝对值解释为参考尺寸边距），**ChatWindow 八向可拖缩放**（WM_NCHITTEST + WM_GETMINMAXINFO 最小 360×480）；底部输入区 = 无边框多行 TextBox + 自绘发送按钮（busy 置灰）+ 快捷键提示行；**缩放防闪**：`WS_EX_COMPOSITED`（原生 TextBox 与父窗统一合成）+ OnPaint 先 `g.Clear(_bg)` 填满客户区；**勿**把 Region/LayoutInput 延迟到 ResizeEnd（自绘元素实时跟随与原生控件/Region 滞后错位，见 ISSUE.md）；发送键位 `chat_send_shortcut`（enter 默认 / ctrl_enter）；发送管线 `PetWindow.SubmitChatAsync`（用户消息立即入库 → `ChatThinkingChanged` 事件 → LLM → `ApplyAssistantReply`），**思考中占位**为窗口内伪 Msg（`ExtraTailMsgs`，动画不入库），失败临时气泡亦不入库；托盘/avatar「对话」单入口（InputDialog 仅剩设置 API Key）；调试 `/api/chat-window` 支持 resize/input/send（`mode:"dry"` 免 token，600ms 时延）
- 对话记录窗口：`Ui/ChatLogWindow` 480×640 聊天气泡风（assistant 左/user 右）；数据 `Persistence.ReadDialogue`（**返回 id 升序**，原有 `rows.Reverse()`），分页 beforeId；**日志全文存储**（硬上限 `DialogueMaxChars`=65535），气泡 `max_bubble_chars` 只截显示文本不进日志；订阅 `DialogueAppended` 实时刷新（贴底跟随）；滚顶自动翻页；调试 `POST /api/push-window` 同套 action（open/close/scroll/older/move）
- 推送记录：hermes `/notify` 校验全过后入库 `push_log(id/ts/text/emotion/tts)`；`ChatLogWindow` 数据源已泛化为 `LogSource`（对话/推送两窗共用，`POST /api/push-window` 同套 action），推送记录全左气泡、时间戳附 emotion/TTS 标记；`GET /api/pushlog` 读表；测试 notify 时 PowerShell 解密 config `hermes_token_enc` 后注意去掉输出尾部 `\r`（否则 HTTP.SYS 直接 400）
- MCP sidecar：`integrations/mcp/desq-pet/server.py`（Python，mcp SDK 2.0 的 `mcp.server.mcpserver.MCPServer`——1.x 的 fastmcp 模块已移除）提供 Streamable HTTP MCP 服务（默认 12641），16 个工具全部映射 Debug API；`Core/McpSidecar` spawn python 子进程（py → python 回退），环境变量注入 bind/port/api_base/token（复用 hermes_token），**KILL_ON_JOB_CLOSE Job Object 防 taskkill/崩溃孤儿**；推送统一管线是 `PetWindow.HandleNotify`（HermesListener 与 `POST /api/notify` 共用）；sidecar 依赖 Debug API 作上游（Release 需 `debug_api_enabled: true`）；Store Python 真实进程名是 `python3.13.exe`（`python` 是别名，Get-Process python 杀不到）
- 回复长度三层约束（勿混淆）：`max_reply_chars`（默认 120）= **TTS 朗读上限** + system prompt 简短提示，**不做存储截断**（ISSUE.md：曾因此在解析层截断导致日志丢全文）；`max_bubble_chars`（默认 200）= 气泡显示截断；日志仅受 `DialogueMaxChars`=65535 硬上限

## 配置

- `config.json`（输出目录）：api_key 用 DPAPI 加密，**不要**明文写入或提交；`debug_api_enabled` null 时 Debug 开/Release 关
- `hermes_enabled` / `hermes_bind` / `hermes_port` / `hermes_token` / `max_bubble_chars`：Hermes 消息推送接收端配置；token 用 DPAPI 加密，`hermes_enabled` null 时默认开启，`hermes_bind` 默认 `127.0.0.1`；改为 `+` 或具体 IP 暴露到局域网时需要 URL ACL
- `mcp_enabled` / `mcp_bind` / `mcp_port`：MCP sidecar 配置；`mcp_enabled` null 时默认开启，`mcp_bind` 默认 `127.0.0.1`（`+` 视为 `0.0.0.0`），`mcp_port` 默认 12641；认证复用 hermes_token；Python socket 不走 HTTP.SYS，LAN 暴露只需防火墙放行（无需 URL ACL）；需 Windows Python ≥3.10 + `pip install --user mcp httpx`
- `state_switch_cooldown_sec`：状态机自动切换全局冷却秒数（默认 60，0=关闭），`/api/config` 可见
- `chat_send_shortcut`：对话窗口发送键位，`enter`（默认，Enter 发送 / Ctrl+Enter 换行）或 `ctrl_enter`（反向），`/api/config` 可见
