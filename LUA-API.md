# LUA-API — Lua 插件编写手册

面向 Lua 插件作者的接口参考。设计决策见 GUIDE.md，调试端点见 DBGAPI.md。

## 1. 加载机制

- 加载顺序（PetWindow 初始化时依次执行，后面的文件可以看到前面定义的全局）：
  1. `scripts/` 递归全部 `*.lua`（按路径字典序）
  2. `assets/item/` 递归全部 `*.lua`（物品插件）
  3. `assets/avatar/<pack>/avatar_rule.lua`（pack 级 hook）
  4. `assets/avatar/<pack>/action/**/*.lua`（状态机动作插件）
  5. `assets/avatar/<pack>/interaction/**/*.lua`（交互动作插件）
- 单个文件加载失败只记日志 + 托盘气球提示，不影响其他文件。
- **一行为一文件**：每个动作/交互/物品/菜单组都是独立文件。
- **每个脚本文件头部必须有注释块**：`-- 用途 / -- 内容 / -- 依赖` 三行。

## 2. 沙箱限制（重要，先读）

- 可用标准库：Basic / String / Table / Math。**os/io 被禁用**，无文件、无网络、无系统调用。
- **`ipairs` / `pairs` 在函数内会报 "attempt to call a nil value"**（本工程 MoonSharp 实例的已知问题，见 ISSUE.md）。**遍历一律用 numeric for**：`for i = 1, #t do`。
- `string.byte` 对非 Latin-1 字符不可靠，取字符码用 `pet.char_code(text, i)`。
- 避免用 pcall 包裹 `pet.*` 裸 API 调用（MoonSharp 解析问题），C# 侧回调本身已有异常兜底（失败记日志+气泡）。

## 3. pet.* API 参考

### 3.1 表现层

| API | 说明 |
|---|---|
| `pet.say(text)` | 弹对话气泡；Bubble 服务未就绪时回落托盘气球 |
| `pet.set_status(status) → bool` | 强制切换动画状态（如 `"action/standing"`）。成功即触发 `status_changed` 事件（经 `Animator.StatusChanged` 咽喉点），`_last_<status>` 冷却自动记账，无需手动处理 |
| `pet.get_status() → string` | 当前动画状态 |
| `pet.show_expression(key, duration_sec?)` | 弹心情图标；不传时长用 config `expression_duration_sec`（默认 3s） |
| `pet.set_flip(flip_x[, flip_y])` | 水平/垂直翻转当前 avatar 帧。`flip_y` 省略时只改水平轴 |
| `pet.set_rotate(degrees)` | 按任意角度（0~360，支持负值，自动归一化）绕中心旋转当前帧；窗口尺寸跟随包围盒扩大 |
| `pet.set_scale(factor)` | 等比缩放当前帧，factor clamp 到 `[0.05, 10]` |
| `pet.reset_transform()` | 重置翻转/旋转/缩放回恒等状态 |
| `pet.get_transform() → table` | 返回 `{flip_x=bool, flip_y=bool, rotate=number, scale=number}` |

**变换生命周期**：所有变换是运行时状态，**不落盘**。`pet.set_status` 成功切换动作时会自动复位到恒等变换，防止旧变换污染新动画；同一动作内部持续有效，可用于 Lua 自定义动画/FSM 临时特效。

### 3.2 数值系统

| API | 说明 |
|---|---|
| `pet.get_stats() → table` | 数值快照（energy/hunger/thirst/mood/favorability/exp/level/money…） |
| `pet.add_stat(name, delta)` | 加减数值。合法键：**`energy` / `hunger` / `thirst` / `mood` / `favorability` / `exp` / `money`**；未知键只记错误日志、不抛异常 |

### 3.3 Flag / Num / Store 存储

| API | 说明 |
|---|---|
| `pet.set_flag(name, bool)` / `pet.get_flag(name) → bool` | 布尔标志，**持久化**（SQLite），触发 `flag_changed` 事件 |
| `pet.set_num(name, number)` / `pet.get_num(name) → number` | 数值存储，**内存态不持久**（重启归零），主要用于冷却时间戳。读不到返回 `0.0` |
| `pet.store_set(name, value)` | 持久 KV 写入（SQLite，随 30s 定时/退出保存落盘）。value 限 **number / string**（bool 用 flag）；key ≤64 字符、string ≤4096 字符，超限或不支持的类型记错误日志不写入 |
| `pet.store_get(name, default?) → number/string/nil` | 按存入时的类型原样取回；不存在时返回 default（未传则 nil） |
| `pet.store_delete(name) → bool` | 删除，返回是否确实存在 |

### 3.4 时间

| API | 说明 |
|---|---|
| `pet.time_hour() → int` | 当前小时（0-23） |
| `pet.time_now() → double` | Unix 时间戳（秒） |
| `time_slot(h?) → string` | state.lua 提供的全局函数：`morning/afternoon/evening/night` |

### 3.5 物品（仓库）

| API | 说明 |
|---|---|
| `pet.give_item(id, n)` | 发物品到仓库（持久） |
| `pet.take_item(id, n) → bool` | 消耗物品，数量不足返回 false 且不扣 |
| `pet.item_count(id) → int` | 查库存 |

### 3.6 交互

| API | 说明 |
|---|---|
| `pet.is_interacting() → bool` | 是否有读条交互进行中 |
| `pet.start_interaction(category, id) → string` | 主动发起交互；返回 `"ok"` 或失败原因字符串 |

### 3.7 注册类

| API | 说明 |
|---|---|
| `pet.register_menu(spec, fn)` | 注册右键菜单。spec 为字符串标题或 `{title=..., menu="tray"/"avatar"/"both"}`（默认 both） |
| `pet.register_status_desc(status, desc)` | 状态描述（喂给 LLM 上下文 + `/manifest`）；desc 可省略 → 走 i18n 约定键（§5.7） |
| `pet.register_expression(key, desc)` | 注册心情图标（LLM emotion 候选 + `/manifest`）；key 转小写；desc 可省略 → 走 i18n 约定键 |
| `pet.register_expression_offset(action, dx, dy)` | 逐动作心情图标偏移（叠加在右上角默认锚点） |
| `pet.set_default_status(status)` | 注册初始状态（pack 模式 avatar_rule.lua 用） |
| `pet.register_interaction(category, def)` | 注册交互，见 §5.2 |
| `pet.register_shop_item(def)` | 注册商品，见 §5.3 |

### 3.8 事件

| API | 说明 |
|---|---|
| `pet.on(event, fn)` | 订阅事件（§4）。同名可注册多个，按注册顺序调用。需要 priority/once/filter 时用 §5.6 的 `Events.on` |

### 3.9 定时器

| API | 说明 |
|---|---|
| `pet.after(sec, fn) → id` | 一次性延时回调，fn 收到 id。间隔 clamp ≥0.2s |
| `pet.every(sec, fn) → id` | 周期回调，fn 收到 id（自取消：`pet.cancel_timer(id)`）。间隔 clamp ≥0.2s |
| `pet.cancel_timer(id) → bool` | 取消定时器 |

约束：总数上限 64（超限记错误日志并返回 id=0）；fn 非函数时返回 0；回调在 UI 线程执行，异常只记日志不影响其他定时器；**不持久**，重启全部清空（跨重启的定时任务改用 `tick` + `store_*` 记时间戳）。

### 3.10 杂项

| API | 说明 |
|---|---|
| `pet.log(text)` | 写调试日志（tag=lua） |
| `pet.char_code(text, i) → int` | 取第 i 个字符（1 起始）的码点；越界返回 -1 |
| `pet.copy_to_clipboard(text)` | 复制到剪贴板（失败记日志） |
| `pet.hermes_info() → table` | `{port, token, enabled, mcp_bind, mcp_port, mcp_enabled}` |
| `pet.t(key) → string` | i18n 文案（见 §5.7）；插件加载顶层可用 `"."` 开头引用本插件约定前缀（如 `pet.t(".say")`）；缺失返回 key 本身并记 missing-key |
| `pet.t_list(key) → table/nil` | i18n 文案数组（随机台词池）；缺失返回 nil |
| `pet.get_config_num(name) → double` | 读配置白名单：`state_sticky` / `state_jitter` / `state_say_chance` / `state_idle_say_chance` / `state_idle_say_cooldown_sec` / `autonomy_cooldown_sec` / `interaction_llm_ratio` / `bubble_duration_scale` / `bubble_duration_min` / `bubble_duration_max` / `expression_duration_sec` / `sys_probe_interval_ms`；其他键返回 0.0 |

### 3.11 位置 / 屏幕 / 系统

| API | 说明 |
|---|---|
| `pet.get_pos() → x, y` | avatar 窗口左上角坐标（虚拟屏坐标系，多返回值） |
| `pet.set_pos(x, y) → bool` | 瞬移 avatar，clamp 到目标点所在屏 WorkingArea；悬浮窗（气泡/表情/状态卡）经 Move 事件自动跟随；**不写盘**（位置记录仍是托盘手动功能） |
| `pet.screen() → table` | 当前屏工作区 `{x,y,w,h}`（已扣任务栏） |
| `pet.screens() → array` | 所有屏 `[{x,y,w,h,bx,by,bw,bh}]`：x/y/w/h 工作区，bx/by/bw/bh 完整分辨率（判全屏窗口用） |
| `pet.is_dragging() → bool` | 用户正在拖拽 avatar（避让/自动移动逻辑必须让位） |
| `pet.foreground_window() → table/nil` | 前台窗口 `{x,y,w,h,process,class,title,ours,minimized}`；无前台返回 nil。`ours`=本进程窗口；**shell 类（Progman/WorkerW/Shell_TrayWnd）与全屏过滤由 Lua 自行判断** |
| `pet.sys_info() → table/nil` | 系统状态缓存快照 `{cpu,ram,ts}`（百分比，cpu 在第二次采样前为 nil；整体在首次采样前返回 nil）；采样间隔 `sys_probe_interval_ms`（默认 2000） |

坐标一律物理像素、虚拟屏坐标系（副屏可能为负坐标）。实现避让/自主移动类功能时用 `pet.every` 轮询 + 上述 API 组合，C# 侧不内置行为。

## 4. 事件表

| 事件 | 时机 | 回调参数 |
|---|---|---|
| `startup` | 启动完成（Lua 全部加载后） | - |
| `tick` | 每 30 秒 | `dt`（=30） |
| `status_changed` | 一切成功的状态切换（状态机自动 / Lua `set_status` / 交互 / 商店 / 托盘 / API） | `status` |
| `flag_changed` | `pet.set_flag` 调用后 | `name, value` |
| `interaction_complete` | 交互正常结束（打断不触发） | `id` |
| `chat` | LLM 回复落地入库后 | `input, reply` |
| `hermes` | 收到推送 API `/notify` 推送（气泡/表情/TTS 已由 C# 处理） | `text, emotion, tts` |
| 任意自定义 | `POST /api/lua/event {"name":..., "args":[...]}` 注入 | 按 args 展开 |

## 5. 注册点详解

### 5.1 状态机候选 `register_action_candidate(def)`

定义于 `scripts/core/state.lua`，在 `action/<name>/plugin.lua` 中调用：

```lua
register_action_candidate({
    status = "action/sleeping",       -- 两段式状态名（必填）
    score = function(stats, flags)    -- 评分函数（必填），返回 number
        return 50
    end,
    mood = "sleepy",                  -- 可选：切到该状态时弹的心情图标
    cooldown_sec = 300,               -- 可选：离开后 N 秒内大幅降权（-500）
    say = {                           -- 可选：台词池，按好感度分层
        default = { "..." },
        know    = { "..." },          -- 好感 ≥15
        friend  = { "..." },          -- 好感 ≥40
        love    = { "..." },          -- 好感 ≥70
    },
})
```

框架行为（state.lua `get_status`，C# 每 5s 评估一次）：

- 遍历全部候选取 `score(stats, flags)`，**当前状态 +sticky**（默认 12），**全部候选 +jitter×随机**（默认 8），取最高分
- 非当前状态且设了 `cooldown_sec`：冷却期内 -500
- 返回 `{status, mood, say}`；say 由 C# 按 `state_say_chance`/`state_idle_say_chance` 概率弹气泡
- **fallback 状态必须存在**：无候选得分时回落 `"action/standing"`
- autonomy hold 锁期间（`_autonomy_hold_until`）状态机不切换

### 5.2 交互 `pet.register_interaction(category, def)`

在 `interaction/<name>/plugin.lua` 中调用。category 为菜单分组 id（内置 self/work/rest/fun，可自定义；显示名走 i18n 键 `interaction_category.<id>`）。

```lua
pet.register_interaction("work", {
    id = "flyer",                   -- 必填
    -- title 可省略 → i18n 约定键 interaction.<目录名>.title（§5.7）
    duration = 10,                  -- 读条秒数（最小 1）
    interruptible = true,           -- 允许打断（按比例结算）
    effects = { money = 20, energy = -10, mood = -5 },  -- 完成结算，键同 add_stat
    interrupt_penalty = { mood = -3 },                  -- 打断额外惩罚
    -- 前置条件（不满足则菜单禁用并显示原因）：
    require_level = 2,
    require_item = "broom",         -- 需在仓库
    require_status = "action/standing",
    require_flag = "has_job",
    -- 三阶段台词/表情：
    start_say = "我去啦~",  start_emotion = "joy",
    end_say = "赚到钱了！", end_emotion = "happiness",   -- 旧字段 say 等价 end_say
    interrupt_say = "呜……", interrupt_emotion = "annoyance",
    -- start/end_say 支持分层表（同 §5.1 的 say 池）：
    -- end_say = { default = {...}, friend = {...} },
    status = "interaction/flyer",   -- 读条期间的动画状态
    llm_ratio = 0.3,                -- 结束台词走 LLM 的概率（nil 用全局 interaction_llm_ratio）
    run = function() end,           -- 完成时 Lua 回调（在 effects 结算后）
    on_interrupt = function(elapsed) end,  -- 打断回调，elapsed=已进行秒数
})
```

### 5.3 商品 `pet.register_shop_item(def)`

在 `assets/item/<kind>/<id>/plugin.lua` 中调用，**目录名必须与 id/kind 一致**（不一致记 WARN）。同目录 `icon.png` 自动探测为图标。

```lua
pet.register_shop_item({
    id = "onigiri",                 -- 必填，与目录名一致
    kind = "food",                  -- food(入仓库可投喂) / gift(购买即生效) / tool(前置道具，仓库隐藏使用按钮)
    title = "饭团",
    price = 10,
    effects = { hunger = 15, mood = 5 },  -- food 使用时 / gift 购买时结算；饮品用 thirst
    flag = "ate_onigiri",           -- 可选：购买/使用时置 flag
    status = "interaction/eating",  -- 可选：使用时切换的动画状态
    say = "啊呜啊呜……",            -- 使用时台词（购买不弹，统一提示「已放入仓库」）
    emotion = "happiness",          -- 使用时心情图标
    desc = "糯米包裹梅干，\\n补充体力。", -- 面板描述：每行最多 10 汉字单位，最多 3 行，总量 ≤30 汉字单位
    on_buy = function() end,        -- 购买回调
    on_use = function() end,        -- 使用回调（food 从仓库「使用」时）
})
```

### 5.7 插件 i18n（lang/ 目录与约定键）

所有用户可见文案（title/desc/say/台词池/状态与表情描述）都可以从 lang JSON 按 key 加载，支持多语言与第三方语言包补丁。

**来源三层叠加**（同语言同 key 高层覆盖低层）：
1. 嵌入资源 `lang/zh-cn.json`、`lang/en.json`（C# UI/prompt + scripts/core 文案）
2. 插件目录 `<插件目录>/lang/<code>.json`（随插件发布）
3. 补丁包 `<输出目录>/lang/<code>.json`（第三方后补/覆盖任意 key）

**查找链**：当前语言（config `ui_language`，默认跟随 OS）→ `en` → `zh-cn`；全部缺失记 missing-key（`GET /api/i18n` 审计）。语言切换需重启。

**约定键前缀**（按插件目录自动推导）：

| 插件位置 | 前缀 |
|---|---|
| `assets/item/<kind>/<id>/` | `item.<kind>.<id>.` |
| `assets/avatar/<pack>/interaction/<name>/` | `interaction.<name>.` |
| `assets/avatar/<pack>/action/<name>/` | `action.<pack>.<name>.` |
| `assets/avatar/<pack>/`（avatar_rule.lua） | `avatar.<pack>.` |

**插件 lang 文件用 bare key**（自动加上述前缀），例如 `assets/item/food/onigiri/lang/zh-cn.json`：
```json
{ "title": "饭团", "desc": "……", "say": "啊呜啊呜……" }
```

**avatar pack 专属约定**（`assets/avatar/<pack>/lang/<code>.json`）：
- bare key `prompt.persona`：avatar 人设，参与 LLM 人设拼装（顺序：**内置 → avatar → user_prompt**，段落间换行分隔，空段跳过）
- 保留段 `"global"`：其内条目**不加前缀**并入全局 key 空间，供 core 脚本引用的人格化台词按逻辑 key 取值（如 `menu.act_cute.says`、`state.greeting.*`）。示例：
```json
{
  "prompt.persona": "你是一位狐神化身的少女……",
  "expression.joy": "开心",
  "global": { "menu.greet.say": "你好呀" }
}
```
pack 语言包在 core 脚本之前预加载（`LuaHost.PreloadPluginLang`），menus.lua 等加载期即可取到 global 文案
`register_shop_item` 的 `title`/`desc`/`say`、`register_interaction` 的 `title`/`start_say`/`end_say`/`say`/`interrupt_say`（含分层 `start_say.default` 等数组值）、`register_status_desc`/`register_expression` 的 `desc` **全部可省略**：显式字段优先，缺失走约定键。补丁包覆盖用完整 key（如 `item.food.onigiri.title`）。

**注意**：`pet.t` 的 `"."` 前缀糖只在插件加载顶层有效（回调内 `_currentPrefix` 已失效）——回调要用的文案先存 local：`local STARVING_SAY = pet.t(".starving_say")`。插件目录下的 `lang/` 是 Animator 保留目录（不会被当帧目录）。

### 5.4 自主决策 `Autonomy`

定义于 `scripts/core/autonomy.lua`，全局表 `Autonomy`。

**注册规则**（插件一般只用这两个）：

```lua
Autonomy.register_rule({
    id = "P3_my_rule",
    priority = 3,                   -- 越小越先检查；内置 P0_sleep=0 / P1_eat=1 / P1_drink=1 / P2_comfort=3 / P5_work=4 / P4_bored=5
    check = function(s)             -- s = pet.get_stats() 快照
        -- 返回 true 表示已触发行为（本 tick 不再评估后续规则）
        return false
    end,
})

Autonomy.register_option("comfort", {   -- flag ∈ comfort/work/bored（内置三条规则消费）
    order = 1,                      -- 同 flag 内排序
    weight = 2,                     -- weighted_pick 权重（comfort/bored）
    require_favorability = 15,      -- 好感门槛
    require_item = "onigiri",       -- 可选：需要仓库有货（bored 规则检查）
    interaction = { category = "fun", id = "play_ball" },  -- 优先走交互
    fallback = {                    -- 交互启动失败时的即时结算（支持 energy/hunger/thirst/mood）
        energy = 5, mood = 10,
        status = "action/standing", say = "自己玩会儿~",
    },
})
```

**辅助函数**（写自定义 rule 时用）：`Autonomy.now()` / `is_holding()` / `decision_blocked()` / `hold_for(sec)` / `rule_cooldown_ok(key, sec)` / `mark_rule_cooldown(key)` / `global_cooldown_ok()` / `mark_global_cooldown()` / `random_pick(list)` / `weighted_pick(list, favorability)` / `start_interaction(cat, id, rule, detail, s)` / `apply_fallback(fb, rule, detail, s, hold_sec)` / `try_interaction_or_fallback(opt, rule, detail, s, hold_sec)` / `log_decision(rule, detail, s)` / `option_count(flag)`。

`decision_blocked()` 是 state.lua 与 autonomy 共用的决策闸门（`_fsm_active` 或 hold 锁生效时为 true）；`fallback.status` 的 `_last_<status>` 冷却由 `pet.set_status` 自动记账，无需手动写。

规则每 tick（30s）评估：交互中、hold 锁中、全局冷却中（`autonomy_cooldown_sec`）都跳过。

### 5.5 全局钩子

- `get_status(stats, flags, current, opts)` — 状态机入口，state.lua 已实现插件化框架；**重写它会替换整个状态机**，一般不要动。想要自定义状态机请用 §5.6 的 `Fsm`（有让位协议）
- `filter_tts(text) → string` — TTS 朗读前过滤（示例：tts_filter.lua 剔 emoji）；返回 nil 表示不修改

### 5.6 Events / Fsm（scripts/core/events.lua + fsm.lua）

**Events：增强事件总线**（包装 `pet.on`，两者可混用）：

```lua
local h = Events.on("hermes", function(text, emotion, tts) ... end, {
    priority = 10,                  -- 数字小者先执行，默认 100
    once = true,                    -- 触发一次后自动注销
    filter = function(text, ...)    -- 返回 false 跳过本次调用
        return text ~= ""
    end,
})
Events.off("hermes", h)             -- 注销（handle 为 on 的返回值）
Events.count("hermes")              -- 当前 handler 数
```

**Fsm：通用自定义状态机**（短期演出序列 / 长期替代日常状态机）：

```lua
Fsm.define("cooking_show", {
    states = {
        prepare = {
            status = "action/standing",      -- 进入时 set_status（可选）
            timeout = 5, next = "cook",       -- 5 秒后自动转移（pet.after，可选）
            on_enter = function(ctx, from) pet.say("开始做饭~") end,
            on_exit = function(ctx, to) end,
            on_tick = function(ctx)           -- 周期回调（pet.every，可选）
                if pet.get_stats().energy < 10 then return "abort" end  -- 返回字符串 = 转移
            end,
            tick_interval = 2,                -- on_tick 周期秒数，默认 1
            on_event = function(ctx, ev, ...) -- 事件回调（可选，需 def.events 声明）
                if ev == "chat" then return "done" end
            end,
        },
        cook = { status = "interaction/eating", timeout = 10, next = "done" },
        done = { on_enter = function(ctx) Fsm.stop("cooking_show") end },
    },
    initial = "prepare",
    persist = true,                  -- 当前节点写 store（_fsm_<name>），重启后自动恢复
    events = { "chat", "hermes" },   -- 路由给当前状态 on_event 的事件清单
})

Fsm.start("cooking_show")    -- 接管：置 flag _fsm_active，主状态机/autonomy 让位
Fsm.stop("cooking_show")     -- 交还：清 flag、取消定时器/事件订阅、删 persist 节点
Fsm.transition("cooking_show", "cook")
Fsm.current("cooking_show")  -- 当前状态 id 或 nil
Fsm.active("cooking_show")   -- bool
```

- `ctx = { name, data }`：`data` 是该 FSM 运行期的 scratch 表（内存态），on_enter/on_tick/on_event 之间共享
- **让位协议**：任一 FSM active 时 `_fsm_active` 置位，`state.lua` 的 `get_status` 直接返回当前状态（候选评分/sticky/jitter/say 全部休眠），autonomy 主循环早退；动画完全由 FSM 的 `status` 字段 + `pet.set_status` 驱动
- **冷却刷新**：最后一个 FSM stop 时自动重启 autonomy 全局冷却（`_autonomy_last_any`）——FSM 期间 autonomy 未决策，时间戳陈旧，不刷新的话交还后 autonomy 会立即动作。`_last_<status>` 无需刷新：FSM 期间的 `pet.set_status` 经咽喉点自动记账
- `on_enter` 里允许直接 `Fsm.stop`/`Fsm.transition`（重入安全，后续定时器不再调度）
- 同名 FSM 同时只能跑一个实例；多个不同名 FSM 可并行（`_fsm_active` 按引用计数语义，最后一个 stop 才交还）

## 6. 常用配方

**冷却时间戳**（num 内存态，重启即重置，通常可接受）：
```lua
local last = pet.get_num("_last_my_thing")
if pet.time_now() - last >= 300 then
    pet.set_num("_last_my_thing", pet.time_now())
    -- 做事
end
```

**跨重启持久状态**：bool 用 flag；**number/string 用 `pet.store_*`**（§3.3）：
```lua
-- 签到连击天数（store 持久，重启不丢）
local today = math.floor(pet.time_now() / 86400)
local last = pet.store_get("sign_last_day", -1)
local streak = pet.store_get("sign_streak", 0)
if today ~= last then
    streak = (today - last == 1) and streak + 1 or 1
    pet.store_set("sign_last_day", today)
    pet.store_set("sign_streak", streak)
    pet.say("连续签到 " .. streak .. " 天！")
end
```

**台词按好感分层**：复用 state.lua 的池结构 `{default=, know=, friend=, love=}`；阈值 15/40/70，高档位回落低档位补全候选。

**Lua 直接 set_status 后防状态机立即覆盖**：
```lua
pet.set_status("interaction/eating")
pet.set_num("_autonomy_hold_until", pet.time_now() + 30)  -- hold 30 秒
-- _last_<status> 冷却已由 set_status 自动记账（status_changed 经 Animator.StatusChanged 咽喉点对一切成功切换触发）
```

**多阶段任务链**：`quest_x_stage1` → `quest_x_stage2` 用 flag 串联，菜单/交互/on_use 回调里推进：
```lua
if pet.get_flag("quest_fox_stage1") and not pet.get_flag("quest_fox_stage2") then
    pet.set_flag("quest_fox_stage2", true)
    pet.say("第二阶段开启！")
    pet.give_item("onigiri", 1)
end
```

**外部系统触发 Lua**：`POST /api/lua/event {"name":"my_event","args":["hello",42]}` + Lua 侧 `pet.on("my_event", function(text, n) ... end)`，等于免编译 webhook。

## 7. 能力边界（纯 Lua 做不到，需动 core）

| 想要的能力 | 缺的 core API | 现状绕行 |
|---|---|---|
| 主动 TTS 朗读 | `pet.speak(text)` | 只有 `pet.say` 气泡；TTS 只跟随 LLM 回复 / agent 推送（tts=true）/ 交互 LLM 结束台词自动触发 |
| 主动调 LLM | `pet.ask_llm(...)` | 无；LLM 只能由用户对话/交互 end_say 触发 |
| 开/关 UI 窗口 | `pet.open_window(...)` | 无 Lua 入口 |
| 读任意 config 键 | 白名单只有 §3.9 列的 11 个 | 无 |
| 网络/文件 | os/io 已禁（安全设计，不打算开） | `pet.copy_to_clipboard` |

如需以上能力，在 LuaHost.cs `RegisterPetApi()` 加映射即可，每项约十几行。

## 8. 插件骨架

**action 插件** `assets/avatar/<pack>/action/<name>/plugin.lua`：
```lua
-- 用途：<动作名> 状态机插件
-- 内容：注册状态描述/心情偏移/状态机候选
-- 依赖：pet.* / register_action_candidate（scripts/core/state.lua）

pet.register_status_desc("action/<name>", "<中文描述，喂 LLM>")
pet.register_expression_offset("action/<name>", 0, 0)

register_action_candidate({
    status = "action/<name>",
    score = function(stats, flags)
        return 10
    end,
})
```

**interaction 插件** `assets/avatar/<pack>/interaction/<name>/plugin.lua`：见 §5.2 完整示例。

**item 插件** `assets/item/<kind>/<id>/plugin.lua`：见 §5.3 完整示例。

**纯 scripts 插件** `scripts/<domain>/<name>.lua`（菜单 + 事件）：
```lua
-- 用途：<功能名>
-- 内容：<注册了什么>
-- 依赖：pet.*

pet.register_menu("打个招呼", function()
    pet.say("你好呀")
    pet.show_expression("joy")
end)

pet.on("hermes", function(text, emotion, tts)
    pet.log("收到推送: " .. text)
end)
```

## 9. 测试闭环

1. `taskkill.exe /F /IM desq.exe` → 重新构建（0 警告）→ 启动
2. `GET /api/state` 确认 `lua` 无加载错误；`GET /api/shop` / `/api/interactions` 确认注册成功
3. 注入触发：`POST /api/lua/event` 自定义事件；`POST /api/stats` 造数值；`POST /api/interaction` 发起交互；`POST /api/chat {"mode":"dry"}` 走对话管线
4. 验证副作用：`GET /api/state`（stats/flags/status）、`GET /api/inventory`、`GET /api/store`（持久 KV）、`GET /api/dialogue`
5. 视觉类变化用截图核对（副屏 DISPLAY1，详见 AGENTS.md）

端点详情见 DBGAPI.md。
