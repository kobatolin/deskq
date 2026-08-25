using desq.Llm;
using MoonSharp.Interpreter;
using System.Globalization;

namespace desq.Scripting;

public sealed class PetContext
{
    public required Core.Stats Stats { get; init; }
    public required Core.Animator Animator { get; init; }
    public required Core.TrayService Tray { get; init; }
    public required LlmConfig Config { get; init; }
    public Core.BubbleService? Bubble { get; set; }
    public Core.ExpressionService? Expression { get; set; }
    public Core.Inventory? Inventory { get; set; }
    public Core.InteractionService? Interactions { get; set; }
    public Core.ShopService? Shop { get; set; }
    public Dictionary<string, bool> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>数值型临时存储（冷却时间戳等），内存态，不持久化</summary>
    public Dictionary<string, double> Nums { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Lua 持久 KV（pet.store_*），值带类型前缀（n:/s:），持久化于 SQLite kv.lua_store</summary>
    public Dictionary<string, string> Store { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class LuaHost
{
    private readonly Script _script;
    private readonly PetContext _ctx;
    private readonly Dictionary<string, List<DynValue>> _handlers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _statusDescriptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _expressionDescriptions = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (int Dx, int Dy)> _expressionOffsets = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>当前正在加载的 Lua 文件（LoadFile 设置），供注册 API 定位物品目录</summary>
    private string? _currentFile;

    private record struct TimerEntry(double DueUnix, double? Interval, DynValue Fn);
    private readonly Dictionary<int, TimerEntry> _timers = new();
    private int _timerSeq;
    private readonly System.Windows.Forms.Timer _timerPump;
    private const int MaxTimers = 64;
    private const double MinTimerSec = 0.2;

    public IReadOnlyDictionary<string, string> StatusDescriptions => _statusDescriptions;
    public IReadOnlyDictionary<string, string> ExpressionDescriptions => _expressionDescriptions;
    public IReadOnlyDictionary<string, bool> Flags => _ctx.Flags;

    /// <summary>per-action 心情图标偏移（avatar_rule.lua 注册，叠加在右上角默认锚点上）</summary>
    public IReadOnlyDictionary<string, (int Dx, int Dy)> ExpressionOffsets => _expressionOffsets;

    /// <summary>avatar_rule.lua 注册的初始状态（pack 模式生效）</summary>
    public string? DefaultStatus { get; private set; }

    public LuaHost(PetContext ctx)
    {
        _ctx = ctx;
        _script = new Script(CoreModules.Basic | CoreModules.String |
            CoreModules.Table | CoreModules.Math | CoreModules.GlobalConsts);
        RegisterPetApi();
        // 定时器泵：UI 线程（WinForms Timer），与 Lua 调用同线程，无并发问题
        _timerPump = new System.Windows.Forms.Timer { Interval = 250 };
        _timerPump.Tick += (_, _) => RunTimers();
        _timerPump.Start();
    }

    private int ScheduleTimer(double sec, double? interval, DynValue fn)
    {
        if (fn.Type != DataType.Function) return 0;
        if (_timers.Count >= MaxTimers)
        {
            Core.DebugLog.Error("lua", $"定时器数量超过 {MaxTimers} 上限，注册被拒绝");
            return 0;
        }
        var id = ++_timerSeq;
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds() / 1000.0;
        _timers[id] = new TimerEntry(
            now + Math.Max(MinTimerSec, sec),
            interval is { } iv ? Math.Max(MinTimerSec, iv) : null,
            fn);
        return id;
    }

    private void RunTimers()
    {
        if (_timers.Count == 0) return;
        var now = DateTimeOffset.Now.ToUnixTimeMilliseconds() / 1000.0;
        List<int>? due = null;
        foreach (var (id, t) in _timers)
            if (t.DueUnix <= now) (due ??= new List<int>()).Add(id);
        if (due == null) return;
        foreach (var id in due)
        {
            // 先更新表再回调：回调内 cancel/重新注册不会踩到自己
            if (!_timers.TryGetValue(id, out var t)) continue;
            if (t.Interval is { } interval)
                _timers[id] = t with { DueUnix = now + interval };
            else
                _timers.Remove(id);
            Call(t.Fn, id);
        }
    }

    private void RegisterPetApi()
    {
        var pet = DynValue.NewTable(_script);
        var t = pet.Table;

        t["say"] = (Action<string>)(text =>
        {
            if (_ctx.Bubble != null) _ctx.Bubble.Show(text);
            else _ctx.Tray.ShowBalloon(text);
        });
        t["set_status"] = (Func<string, bool>)(status => _ctx.Animator.SetStatus(status));
        t["set_flag"] = (Action<string, bool>)((name, value) =>
        {
            _ctx.Flags[name] = value;
            Emit("flag_changed", name, value);
        });
        t["get_flag"] = (Func<string, bool>)(name =>
            _ctx.Flags.TryGetValue(name, out var v) && v);
        t["get_stats"] = () => BuildStatsTable();
        t["add_stat"] = (Action<string, double>)((name, delta) =>
        {
            if (!_ctx.Stats.Apply(name, delta))
                Core.DebugLog.Error("lua", $"add_stat 未知数值 [{name}]");
        });
        t["time_hour"] = (Func<int>)(() => DateTime.Now.Hour);
        t["time_now"] = (Func<double>)(() => DateTimeOffset.Now.ToUnixTimeSeconds());
        t["get_status"] = (Func<string?>)(() => _ctx.Animator.CurrentStatus);
        t["is_interacting"] = (Func<bool>)(() => _ctx.Interactions?.IsBusy ?? false);
        t["start_interaction"] = (Func<string, string, string>)((category, id) =>
        {
            if (_ctx.Interactions == null) return "交互系统未就绪";
            var result = _ctx.Interactions.Start(category, id);
            return result.Ok ? "ok" : (result.Reason ?? "失败");
        });
        t["log"] = (Action<string>)(text => Core.DebugLog.Info("lua", text));
        t["get_config_num"] = (Func<string, double>)(name =>
        {
            return name?.ToLowerInvariant() switch
            {
                "state_sticky" => _ctx.Config.StateSticky,
                "state_jitter" => _ctx.Config.StateJitter,
                "state_say_chance" => _ctx.Config.StateSayChance,
                "state_idle_say_chance" => _ctx.Config.StateIdleSayChance,
                "state_idle_say_cooldown_sec" => _ctx.Config.StateIdleSayCooldownSec,
                "autonomy_cooldown_sec" => _ctx.Config.AutonomyCooldownSec,
                "interaction_llm_ratio" => _ctx.Config.InteractionLlmRatio,
                "bubble_duration_scale" => _ctx.Config.BubbleDurationScale,
                "bubble_duration_min" => _ctx.Config.BubbleDurationMinSec,
                "bubble_duration_max" => _ctx.Config.BubbleDurationMaxSec,
                "expression_duration_sec" => _ctx.Config.ExpressionDurationSec,
                _ => 0.0
            };
        });
        t["set_num"] = (Action<string, double>)((name, value) =>
        {
            _ctx.Nums[name] = value;
        });
        t["get_num"] = (Func<string, double>)(name =>
            _ctx.Nums.TryGetValue(name, out var v) ? v : 0.0);
        t["store_set"] = (Action<string, DynValue>)((name, value) =>
        {
            if (string.IsNullOrEmpty(name) || name.Length > 64)
            {
                Core.DebugLog.Error("lua", "store_set: key 为空或超过 64 字符");
                return;
            }
            switch (value.Type)
            {
                case DataType.Number:
                    _ctx.Store[name] = EncodeStoreNumber(value.Number);
                    break;
                case DataType.String when value.String.Length <= 4096:
                    _ctx.Store[name] = "s:" + value.String;
                    break;
                case DataType.String:
                    Core.DebugLog.Error("lua", "store_set: value 超过 4096 字符");
                    break;
                default:
                    Core.DebugLog.Error("lua", $"store_set: 不支持的类型 {value.Type}（仅 number/string）");
                    break;
            }
        });
        t["store_get"] = (Func<string, DynValue, DynValue>)((name, def) =>
        {
            if (_ctx.Store.TryGetValue(name, out var raw))
                return DecodeStoreDynValue(raw);
            // 未传 default 时 MoonSharp 填 Void，返回 Void 会让 Lua 侧拿不到 nil（tostring 报错）
            return def.Type == DataType.Void ? DynValue.Nil : def;
        });
        t["store_delete"] = (Func<string, bool>)(name => _ctx.Store.Remove(name));
        t["after"] = (Func<double, DynValue, int>)((sec, fn) => ScheduleTimer(sec, null, fn));
        t["every"] = (Func<double, DynValue, int>)((sec, fn) => ScheduleTimer(sec, sec, fn));
        t["cancel_timer"] = (Func<int, bool>)(id => _timers.Remove(id));
        t["register_menu"] = (Action<DynValue, DynValue>)((spec, fn) =>
        {
            if (fn.Type != DataType.Function) return;
            string? title = null;
            var menu = "both";
            if (spec.Type == DataType.String)
                title = spec.String;
            else if (spec.Type == DataType.Table)
            {
                title = GetStr(spec.Table, "title");
                var m = GetStr(spec.Table, "menu");
                if (m != null) menu = m;
            }
            if (title == null) return;
            _ctx.Tray.AddScriptMenuItem(title, () => Call(fn), menu);
        });
        t["on"] = (Action<string, DynValue>)((eventName, fn) =>
        {
            if (fn.Type != DataType.Function) return;
            if (!_handlers.TryGetValue(eventName, out var list))
                _handlers[eventName] = list = new List<DynValue>();
            list.Add(fn);
        });
        t["char_code"] = (Func<string, int, int>)((text, i) =>
            i >= 1 && i <= text.Length ? text[i - 1] : -1);
        t["give_item"] = (Action<string, int>)((id, n) => _ctx.Inventory?.Add(id, n));
        t["take_item"] = (Func<string, int, bool>)((id, n) => _ctx.Inventory?.Take(id, n) ?? false);
        t["item_count"] = (Func<string, int>)(id => _ctx.Inventory?.Count(id) ?? 0);
        t["register_status_desc"] = (Action<string, string>)((status, desc) =>
            _statusDescriptions[status] = desc);
        t["set_default_status"] = (Action<string>)(status =>
        {
            DefaultStatus = status;
            Core.DebugLog.Info("lua", $"默认状态注册为 [{status}]");
        });
        t["register_expression"] = (Action<string, string>)((key, desc) =>
            _expressionDescriptions[key.ToLowerInvariant()] = desc);
        t["register_expression_offset"] = (Action<string, int, int>)((action, dx, dy) =>
            _expressionOffsets[action] = (dx, dy));
        t["show_expression"] = (Action<string, DynValue>)((key, duration) =>
        {
            int? sec = duration.Type == DataType.Number ? (int)duration.Number : null;
            if (_ctx.Expression != null) _ctx.Expression.Show(key, sec);
        });
        t["hermes_info"] = (Func<DynValue>)(() =>
        {
            var tbl = DynValue.NewTable(_script).Table;
            tbl.Set("port", DynValue.NewNumber(_ctx.Config.HermesPort));
            tbl.Set("token", DynValue.NewString(_ctx.Config.HermesToken ?? ""));
            tbl.Set("enabled", DynValue.NewBoolean(_ctx.Config.HermesEnabled ?? true));
            tbl.Set("mcp_bind", DynValue.NewString(_ctx.Config.McpBind));
            tbl.Set("mcp_port", DynValue.NewNumber(_ctx.Config.McpPort));
            tbl.Set("mcp_enabled", DynValue.NewBoolean(_ctx.Config.McpEnabled ?? true));
            return DynValue.NewTable(tbl);
        });
        t["copy_to_clipboard"] = (Action<string>)(text =>
        {
            try { System.Windows.Forms.Clipboard.SetText(text); }
            catch (Exception ex) { Core.DebugLog.Error("lua", $"复制到剪贴板失败: {ex.Message}"); }
        });
        t["register_interaction"] = (Action<string, DynValue>)((category, def) =>
        {
            if (def.Type != DataType.Table || _ctx.Interactions == null) return;
            var d = def.Table;
            var run = d.Get("run");
            var onInterrupt = d.Get("on_interrupt");
            _ctx.Interactions.Register(new Core.InteractionDef
            {
                Category = category,
                Id = GetStr(d, "id") ?? "unnamed",
                Title = GetStr(d, "title") ?? GetStr(d, "id") ?? "未命名",
                DurationSec = Math.Max(1, GetInt(d, "duration", 5)),
                Interruptible = GetBool(d, "interruptible"),
                Effects = GetEffects(d, "effects"),
                InterruptPenalty = GetEffects(d, "interrupt_penalty"),
                RequireLevel = GetInt(d, "require_level"),
                RequireItem = GetStr(d, "require_item"),
                RequireStatus = GetStr(d, "require_status"),
                RequireFlag = GetStr(d, "require_flag"),

                StartSay = GetStr(d, "start_say"),
                StartSayTiers = GetSayTiers(d, "start_say"),
                StartEmotion = GetStr(d, "start_emotion"),

                EndSay = GetStr(d, "end_say") ?? GetStr(d, "say"),
                EndSayTiers = GetSayTiers(d, "end_say").Count > 0
                    ? GetSayTiers(d, "end_say")
                    : GetSayTiers(d, "say"),
                EndEmotion = GetStr(d, "end_emotion"),

                InterruptSay = GetStr(d, "interrupt_say"),
                InterruptEmotion = GetStr(d, "interrupt_emotion"),

                Status = GetStr(d, "status"),
                LlmRatio = d.Get("llm_ratio").Type == DataType.Number
                    ? d.Get("llm_ratio").Number
                    : null,
                Run = run.Type == DataType.Function ? () => Call(run) : null,
                OnInterrupt = onInterrupt.Type == DataType.Function
                    ? elapsed => Call(onInterrupt, elapsed)
                    : null
            });
        });
        t["register_shop_item"] = (Action<DynValue>)(def =>
        {
            if (def.Type != DataType.Table || _ctx.Shop == null) return;
            var d = def.Table;
            var id = GetStr(d, "id") ?? "unnamed";
            var kind = GetStr(d, "kind") ?? "food";
            string? iconPath = null;

            // 物品插件目录约定：assets/item/<kind>/<id>/plugin.lua（+ 可选 icon.png）
            if (_currentFile != null)
            {
                var itemDir = Path.GetDirectoryName(_currentFile);
                var kindDir = itemDir != null ? Path.GetDirectoryName(itemDir) : null;
                if (kindDir != null &&
                    string.Equals(Path.GetFileName(Path.GetDirectoryName(kindDir)), "item",
                        StringComparison.OrdinalIgnoreCase))
                {
                    var dirId = Path.GetFileName(itemDir);
                    var dirKind = Path.GetFileName(kindDir);
                    if (!string.Equals(dirId, id, StringComparison.OrdinalIgnoreCase))
                        Core.DebugLog.Warn("lua",
                            $"物品 id [{id}] 与目录名 [{dirId}] 不一致");
                    if (!string.Equals(dirKind, kind, StringComparison.OrdinalIgnoreCase))
                        Core.DebugLog.Warn("lua",
                            $"物品 [{id}] kind [{kind}] 与父目录名 [{dirKind}] 不一致");
                    var icon = Path.Combine(itemDir!, "icon.png");
                    if (File.Exists(icon)) iconPath = icon;
                }
            }

            var onBuy = d.Get("on_buy");
            var onUse = d.Get("on_use");
            _ctx.Shop.Register(new Core.ShopItemDef
            {
                Id = id,
                Title = GetStr(d, "title") ?? id,
                Kind = kind,
                Price = Math.Max(0, GetInt(d, "price")),
                Effects = GetEffects(d, "effects"),
                Flag = GetStr(d, "flag"),
                Status = GetStr(d, "status"),
                Say = GetStr(d, "say"),
                Description = GetStr(d, "desc"),
                Emotion = GetStr(d, "emotion"),
                IconPath = iconPath,
                OnBuy = onBuy.Type == DataType.Function ? () => Call(onBuy) : null,
                OnUse = onUse.Type == DataType.Function ? () => Call(onUse) : null
            });
        });

        _script.Globals["pet"] = pet;
    }

    /// <summary>store 数值编码（R 往返格式 + 不变区域，供 LuaHost 与 DebugApi 共用）</summary>
    public static string EncodeStoreNumber(double n) =>
        "n:" + n.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>store 原始值解码为 CLR 对象（double 或 string，供 DebugApi JSON 输出）</summary>
    public static object DecodeStoreRaw(string raw)
    {
        if (raw.StartsWith("n:", StringComparison.Ordinal) &&
            double.TryParse(raw.AsSpan(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
            return n;
        return raw.StartsWith("s:", StringComparison.Ordinal) ? raw[2..] : raw;
    }

    private DynValue DecodeStoreDynValue(string raw)
    {
        if (raw.StartsWith("n:", StringComparison.Ordinal) &&
            double.TryParse(raw.AsSpan(2), NumberStyles.Float, CultureInfo.InvariantCulture, out var n))
            return DynValue.NewNumber(n);
        return DynValue.NewString(
            raw.StartsWith("s:", StringComparison.Ordinal) ? raw[2..] : raw);
    }

    public void LoadDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir, "*.lua",
                     SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            LoadFile(file);
    }

    /// <summary>加载单个 Lua 文件（如 avatar_rule.lua），失败记日志+气泡</summary>
    public bool LoadFile(string file)
    {
        try
        {
            _currentFile = file;
            _script.DoFile(file);
            return true;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", $"加载失败 {Path.GetFileName(file)}: {ex.Message}");
            _ctx.Tray.ShowBalloon($"Lua 加载失败 {Path.GetFileName(file)}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 求值 get_status。兼容两种返回：string（仅状态）或 table {status=..., mood=..., say=...}。
    /// 第三/四参分别为当前状态和选项表（sticky/jitter）。
    /// </summary>
    public (string? Status, string? Mood, string? Say) EvalStatus(string? current = null)
    {
        var fn = _script.Globals.Get("get_status");
        if (fn.Type != DataType.Function) return (null, null, null);
        try
        {
            var opts = DynValue.NewTable(_script).Table;
            opts.Set("sticky", DynValue.NewNumber(_ctx.Config.StateSticky));
            opts.Set("jitter", DynValue.NewNumber(_ctx.Config.StateJitter));

            var result = _script.Call(fn, BuildStatsTable(), BuildFlagsTable(),
                current ?? string.Empty, opts);
            if (result.Type == DataType.String) return (result.String, null, null);
            if (result.Type == DataType.Table)
            {
                var t = result.Table;
                var status = t.Get("status").Type == DataType.String ? t.Get("status").String : null;
                var mood = t.Get("mood").Type == DataType.String ? t.Get("mood").String : null;
                var say = t.Get("say").Type == DataType.String ? t.Get("say").String : null;
                return (status, mood, say);
            }
            return (null, null, null);
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", $"get_status 执行失败: {ex.Message}");
            _ctx.Tray.ShowBalloon($"get_status 执行失败: {ex.Message}");
            return (null, null, null);
        }
    }

    public string? FilterTts(string text)
    {
        var fn = _script.Globals.Get("filter_tts");
        if (fn.Type != DataType.Function) return null;
        try
        {
            var result = _script.Call(fn, text);
            return result.Type == DataType.String ? result.String : text;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", $"filter_tts 执行失败: {ex.Message}");
            return text;
        }
    }

    public void Emit(string eventName, params object[] args)
    {
        if (!_handlers.TryGetValue(eventName, out var list)) return;
        foreach (var fn in list) Call(fn, args);
    }

    private void Call(DynValue fn, params object[] args)
    {
        try
        {
            _script.Call(fn, args);
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", $"回调执行失败: {ex.Message}");
            _ctx.Tray.ShowBalloon($"Lua 回调执行失败: {ex.Message}");
        }
    }

    private static string? GetStr(Table t, string key) =>
        t.Get(key).Type == DataType.String ? t.Get(key).String : null;

    private static int GetInt(Table t, string key, int fallback = 0) =>
        t.Get(key).Type == DataType.Number ? (int)t.Get(key).Number : fallback;

    private static bool GetBool(Table t, string key) =>
        t.Get(key).Type == DataType.Boolean && t.Get(key).Boolean;

    private static Dictionary<string, int> GetEffects(Table t, string key)
    {
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var v = t.Get(key);
        if (v.Type != DataType.Table) return result;
        foreach (var pair in v.Table.Pairs)
        {
            if (pair.Key.Type == DataType.String && pair.Value.Type == DataType.Number)
                result[pair.Key.String.ToLowerInvariant()] = (int)pair.Value.Number;
        }
        return result;
    }

    private static Dictionary<string, List<string>> GetSayTiers(Table t, string key)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var v = t.Get(key);
        if (v.Type != DataType.Table) return result;
        foreach (var pair in v.Table.Pairs)
        {
            if (pair.Key.Type != DataType.String) continue;
            var tier = pair.Key.String.ToLowerInvariant();
            if (pair.Value.Type == DataType.String)
            {
                result[tier] = new List<string> { pair.Value.String };
                continue;
            }
            if (pair.Value.Type != DataType.Table) continue;
            var list = new List<string>();
            foreach (var inner in pair.Value.Table.Values)
            {
                if (inner.Type == DataType.String)
                    list.Add(inner.String);
            }
            if (list.Count > 0) result[tier] = list;
        }
        return result;
    }

    private Table BuildStatsTable()
    {
        var tbl = DynValue.NewTable(_script).Table;
        foreach (var (k, v) in _ctx.Stats.SnapshotRaw())
            tbl.Set(k, DynValue.NewNumber(v));
        return tbl;
    }

    private Table BuildFlagsTable()
    {
        var tbl = DynValue.NewTable(_script).Table;
        foreach (var (k, v) in _ctx.Flags)
            tbl.Set(k, DynValue.NewBoolean(v));
        return tbl;
    }
}
