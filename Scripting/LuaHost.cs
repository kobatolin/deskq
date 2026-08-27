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
    /// <summary>Main avatar window (position/drag state backing pet.get_pos/set_pos/screen/is_dragging)</summary>
    public Core.PetWindow? Window { get; set; }
    /// <summary>System status sampler backing pet.sys_info</summary>
    public Core.SystemProbe? SysProbe { get; set; }
    public Dictionary<string, bool> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Numeric scratch storage (cooldown timestamps etc.), in-memory only, not persisted</summary>
    public Dictionary<string, double> Nums { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Lua persistent KV (pet.store_*); values carry a type prefix (n:/s:); persisted in SQLite kv.lua_store</summary>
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
    /// <summary>The Lua file currently being loaded (set by LoadFile); used by registration APIs to locate the item directory</summary>
    private string? _currentFile;
    /// <summary>Plugin convention key prefix for the current file (e.g. item.food.bubbletea. / interaction.eating.); null for non-plugin scripts</summary>
    private string? _currentPrefix;

    private record struct TimerEntry(double DueUnix, double? Interval, DynValue Fn);
    private readonly Dictionary<int, TimerEntry> _timers = new();
    private int _timerSeq;
    private readonly System.Windows.Forms.Timer _timerPump;
    private const int MaxTimers = 64;
    private const double MinTimerSec = 0.2;

    public IReadOnlyDictionary<string, string> StatusDescriptions => _statusDescriptions;
    public IReadOnlyDictionary<string, string> ExpressionDescriptions => _expressionDescriptions;
    public IReadOnlyDictionary<string, bool> Flags => _ctx.Flags;

    /// <summary>Per-action mood icon offsets (registered by avatar_rule.lua, applied on top of the default top-right anchor)</summary>
    public IReadOnlyDictionary<string, (int Dx, int Dy)> ExpressionOffsets => _expressionOffsets;

    /// <summary>Initial status registered by avatar_rule.lua (effective in pack mode)</summary>
    public string? DefaultStatus { get; private set; }

    public LuaHost(PetContext ctx)
    {
        _ctx = ctx;
        _script = new Script(CoreModules.Basic | CoreModules.String |
            CoreModules.Table | CoreModules.Math | CoreModules.GlobalConsts);
        RegisterPetApi();
        // Timer pump: UI thread (WinForms Timer), same thread as Lua calls, no concurrency issues
        _timerPump = new System.Windows.Forms.Timer { Interval = 250 };
        _timerPump.Tick += (_, _) => RunTimers();
        _timerPump.Start();
    }

    private int ScheduleTimer(double sec, double? interval, DynValue fn)
    {
        if (fn.Type != DataType.Function) return 0;
        if (_timers.Count >= MaxTimers)
        {
            Core.DebugLog.Error("lua", Core.I18n.T("log.lua.timer_limit", MaxTimers));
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
            // Update the table before invoking the callback: cancel/re-register inside the callback won't trip over itself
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
        t["set_flip"] = (Action<bool, DynValue>)((flipX, flipY) =>
        {
            _ctx.Animator.SetFlip(flipX, flipY.Type == DataType.Boolean ? flipY.Boolean : false);
        });
        t["set_rotate"] = (Action<double>)(deg => _ctx.Animator.SetRotate(deg));
        t["set_scale"] = (Action<double>)(s => _ctx.Animator.SetScale(s));
        t["reset_transform"] = (Action)(() => _ctx.Animator.ResetTransform());
        t["get_transform"] = (Func<DynValue>)(() =>
        {
            var tbl = DynValue.NewTable(_script).Table;
            tbl.Set("flip_x", DynValue.NewBoolean(_ctx.Animator.FlipX));
            tbl.Set("flip_y", DynValue.NewBoolean(_ctx.Animator.FlipY));
            tbl.Set("rotate", DynValue.NewNumber(_ctx.Animator.RotationDeg));
            tbl.Set("scale", DynValue.NewNumber(_ctx.Animator.Scale));
            return DynValue.NewTable(tbl);
        });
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
                Core.DebugLog.Error("lua", Core.I18n.T("log.lua.unknown_stat", name));
        });
        t["time_hour"] = (Func<int>)(() => DateTime.Now.Hour);
        t["time_now"] = (Func<double>)(() => DateTimeOffset.Now.ToUnixTimeSeconds());
        t["get_status"] = (Func<string?>)(() => _ctx.Animator.CurrentStatus);
        t["is_interacting"] = (Func<bool>)(() => _ctx.Interactions?.IsBusy ?? false);
        // --- avatar position / screen ---
        t["get_pos"] = (Func<DynValue>)(() =>
        {
            if (_ctx.Window == null) return DynValue.Nil;
            var p = _ctx.Window.Location;
            return DynValue.NewTuple(DynValue.NewNumber(p.X), DynValue.NewNumber(p.Y));
        });
        // instant move, clamped into the working area of the screen containing the target point;
        // floating windows follow via the Move event; not persisted (position record stays a user tray action)
        t["set_pos"] = (Func<double, double, bool>)((x, y) =>
        {
            var w = _ctx.Window;
            if (w == null) return false;
            var area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)x, (int)y)).WorkingArea;
            w.Location = new System.Drawing.Point(
                Math.Clamp((int)x, area.Left, area.Right - w.Width),
                Math.Clamp((int)y, area.Top, area.Bottom - w.Height));
            return true;
        });
        t["screen"] = (Func<DynValue>)(() =>
        {
            var w = _ctx.Window;
            if (w == null) return DynValue.Nil;
            return RectValue(System.Windows.Forms.Screen.FromControl(w).WorkingArea);
        });
        // all screens: x/y/w/h = working area, bx/by/bw/bh = full bounds (Lua fullscreen detection)
        t["screens"] = (Func<DynValue>)(() =>
        {
            var arr = DynValue.NewTable(_script).Table;
            foreach (var s in System.Windows.Forms.Screen.AllScreens)
            {
                var entry = RectValue(s.WorkingArea).Table;
                entry.Set("bx", DynValue.NewNumber(s.Bounds.X));
                entry.Set("by", DynValue.NewNumber(s.Bounds.Y));
                entry.Set("bw", DynValue.NewNumber(s.Bounds.Width));
                entry.Set("bh", DynValue.NewNumber(s.Bounds.Height));
                arr.Append(DynValue.NewTable(entry));
            }
            return DynValue.NewTable(arr);
        });
        t["is_dragging"] = (Func<bool>)(() => _ctx.Window?.IsDragging ?? false);
        // raw foreground window info; shell-class/fullscreen filtering is deliberately left to Lua
        t["foreground_window"] = (Func<DynValue>)(() =>
        {
            var hwnd = Core.NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return DynValue.Nil;
            Core.NativeMethods.GetWindowRect(hwnd, out var r);
            Core.NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            string proc;
            try { proc = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName; }
            catch { proc = $"pid{pid}"; }
            var tbl = DynValue.NewTable(_script).Table;
            tbl.Set("x", DynValue.NewNumber(r.Left));
            tbl.Set("y", DynValue.NewNumber(r.Top));
            tbl.Set("w", DynValue.NewNumber(r.Right - r.Left));
            tbl.Set("h", DynValue.NewNumber(r.Bottom - r.Top));
            tbl.Set("process", DynValue.NewString(proc));
            tbl.Set("class", DynValue.NewString(Core.NativeMethods.ClassNameOf(hwnd)));
            tbl.Set("title", DynValue.NewString(Core.NativeMethods.TitleOf(hwnd)));
            tbl.Set("ours", DynValue.NewBoolean(pid == Environment.ProcessId));
            tbl.Set("minimized", DynValue.NewBoolean(Core.NativeMethods.IsIconic(hwnd)));
            return DynValue.NewTable(tbl);
        });
        // cached SystemProbe snapshot; nil before the first sample, cpu nil before the second (delta needs a baseline)
        t["sys_info"] = (Func<DynValue>)(() =>
        {
            var s = _ctx.SysProbe?.Current;
            if (s == null || s.Value.Ts == 0) return DynValue.Nil;
            var tbl = DynValue.NewTable(_script).Table;
            tbl.Set("cpu", s.Value.Cpu.HasValue ? DynValue.NewNumber(s.Value.Cpu.Value) : DynValue.Nil);
            tbl.Set("ram", DynValue.NewNumber(s.Value.Ram));
            tbl.Set("ts", DynValue.NewNumber(s.Value.Ts));
            return DynValue.NewTable(tbl);
        });
        t["start_interaction"] = (Func<string, string, string>)((category, id) =>
        {
            if (_ctx.Interactions == null) return Core.I18n.T("interaction.not_ready");
            var result = _ctx.Interactions.Start(category, id);
            return result.Ok ? "ok" : (result.Reason ?? Core.I18n.T("interaction.failed"));
        });
        t["log"] = (Action<string>)(text => Core.DebugLog.Info("lua", text));
        // i18n: pet.t("menu.xxx") fetches a text; pet.t_list fetches a line array.
        // During plugin loading (LoadFile top level), a key may start with "." to refer to this plugin's convention prefix (e.g. ".say" → item.food.bubbletea.say)
        t["t"] = (Func<string, string>)(key => Core.I18n.T(ScopeKey(key)));
        t["t_list"] = (Func<string, DynValue>)(key =>
        {
            var list = Core.I18n.TList(ScopeKey(key));
            if (list == null) return DynValue.Nil;
            var tbl = DynValue.NewTable(_script);
            foreach (var s in list) tbl.Table.Append(DynValue.NewString(s));
            return tbl;
        });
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
                "sys_probe_interval_ms" => _ctx.Config.SysProbeIntervalMs,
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
                Core.DebugLog.Error("lua", Core.I18n.T("log.lua.store_key_invalid"));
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
                    Core.DebugLog.Error("lua", Core.I18n.T("log.lua.store_value_too_long"));
                    break;
                default:
                    Core.DebugLog.Error("lua", Core.I18n.T("log.lua.store_bad_type", value.Type));
                    break;
            }
        });
        t["store_get"] = (Func<string, DynValue, DynValue>)((name, def) =>
        {
            if (_ctx.Store.TryGetValue(name, out var raw))
                return DecodeStoreDynValue(raw);
            // When default is omitted, MoonSharp fills in Void; returning Void prevents the Lua side from getting nil (tostring errors)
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
        t["register_status_desc"] = (Action<string, DynValue>)((status, desc) =>
            // desc may be omitted: falls back to this plugin's lang status_desc → global status_desc.<status>
            _statusDescriptions[status] =
                (desc.Type == DataType.String ? desc.String : null)
                ?? ConvText("status_desc")
                ?? Core.I18n.TextOr($"status_desc.{status}", status));
        t["set_default_status"] = (Action<string>)(status =>
        {
            DefaultStatus = status;
            Core.DebugLog.Info("lua", Core.I18n.T("log.lua.default_status", status));
        });
        t["register_expression"] = (Action<string, DynValue>)((key, desc) =>
            _expressionDescriptions[key.ToLowerInvariant()] =
                (desc.Type == DataType.String ? desc.String : null)
                ?? ConvText($"expression.{key.ToLowerInvariant()}")
                ?? Core.I18n.TextOr($"expression.{key.ToLowerInvariant()}", ""));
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
            catch (Exception ex) { Core.DebugLog.Error("lua", Core.I18n.T("log.lua.clipboard_failed", ex.Message)); }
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
                Title = GetStr(d, "title") ?? ConvText("title") ?? GetStr(d, "id")
                    ?? Core.I18n.T("interaction.unnamed"),
                DurationSec = Math.Max(1, GetInt(d, "duration", 5)),
                Interruptible = GetBool(d, "interruptible"),
                Effects = GetEffects(d, "effects"),
                InterruptPenalty = GetEffects(d, "interrupt_penalty"),
                RequireLevel = GetInt(d, "require_level"),
                RequireItem = GetStr(d, "require_item"),
                RequireStatus = GetStr(d, "require_status"),
                RequireFlag = GetStr(d, "require_flag"),

                StartSay = GetStr(d, "start_say") ?? ConvText("start_say"),
                StartSayTiers = ConvSayTiers(d, "start_say"),
                StartEmotion = GetStr(d, "start_emotion"),

                EndSay = GetStr(d, "end_say") ?? GetStr(d, "say")
                    ?? ConvText("end_say") ?? ConvText("say"),
                EndSayTiers = ConvSayTiers(d, "end_say").Count > 0
                    ? ConvSayTiers(d, "end_say")
                    : ConvSayTiers(d, "say"),
                EndEmotion = GetStr(d, "end_emotion"),

                InterruptSay = GetStr(d, "interrupt_say") ?? ConvText("interrupt_say"),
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
            var prefix = _currentPrefix ?? "";
            string? iconPath = null;

            // Item plugin directory convention: assets/item/<kind>/<id>/plugin.lua (+ optional icon.png)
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
                            Core.I18n.T("log.lua.item_id_mismatch", id, dirId));
                    if (!string.Equals(dirKind, kind, StringComparison.OrdinalIgnoreCase))
                        Core.DebugLog.Warn("lua",
                            Core.I18n.T("log.lua.item_kind_mismatch", id, kind, dirKind));
                    var icon = Path.Combine(itemDir!, "icon.png");
                    if (File.Exists(icon)) iconPath = icon;
                }
            }

            var onBuy = d.Get("on_buy");
            var onUse = d.Get("on_use");
            _ctx.Shop.Register(new Core.ShopItemDef
            {
                Id = id,
                Title = GetStr(d, "title") ?? Core.I18n.TextOrNull(prefix + "title") ?? id,
                Kind = kind,
                Price = Math.Max(0, GetInt(d, "price")),
                Effects = GetEffects(d, "effects"),
                Flag = GetStr(d, "flag"),
                Status = GetStr(d, "status"),
                Say = GetStr(d, "say") ?? Core.I18n.TextOrDefault(prefix + "say"),
                Description = GetStr(d, "desc") ?? Core.I18n.TextOrDefault(prefix + "desc"),
                Emotion = GetStr(d, "emotion"),
                IconPath = iconPath,
                OnBuy = onBuy.Type == DataType.Function ? () => Call(onBuy) : null,
                OnUse = onUse.Type == DataType.Function ? () => Call(onUse) : null
            });
        });

        _script.Globals["pet"] = pet;
    }

    /// <summary>Store number encoding (R round-trip format + invariant culture, shared by LuaHost and DebugApi)</summary>
    public static string EncodeStoreNumber(double n) =>
        "n:" + n.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Decode a store raw value to a CLR object (double or string, for DebugApi JSON output)</summary>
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

    /// <summary>Fetch a value by the current plugin's convention key (fallback when a registration field is missing; not audited, other fallbacks apply if absent)</summary>
    private string? ConvText(string field) =>
        _currentPrefix != null && Core.I18n.TryText(_currentPrefix + field, out var v) ? v : null;

    /// <summary>say tiers: explicit table takes precedence; otherwise collect from convention keys &lt;prefix&gt;&lt;field&gt;.default/.know/.friend/.love</summary>
    private Dictionary<string, List<string>> ConvSayTiers(Table d, string field)
    {
        var t = GetSayTiers(d, field);
        if (t.Count > 0 || _currentPrefix == null) return t;
        foreach (var tier in new[] { "default", "know", "friend", "love" })
            if (Core.I18n.TryList($"{_currentPrefix}{field}.{tier}", out var list))
                t[tier] = list;
        return t;
    }

    /// <summary>Scope resolution for pet.t/t_list: at plugin load top level, a key starting with "." refers to this plugin's convention prefix</summary>
    private string ScopeKey(string key) =>
        key.StartsWith('.') && _currentPrefix != null ? _currentPrefix + key[1..] : key;

    /// <summary>
    /// Plugin directory → convention key prefix:
    /// assets/item/&lt;kind&gt;/&lt;id&gt; → item.&lt;kind&gt;.&lt;id&gt;.
    /// assets/avatar/&lt;pack&gt;/interaction/&lt;name&gt; → interaction.&lt;name&gt;.
    /// assets/avatar/&lt;pack&gt;/action/&lt;name&gt; → action.&lt;pack&gt;.&lt;name&gt;.
    /// assets/avatar/&lt;pack&gt; (where avatar_rule.lua lives) → avatar.&lt;pack&gt;.
    /// Other paths (scripts/core etc.) return null (no plugin scope).
    /// </summary>
    public static string? PluginPrefixOf(string file)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(file));
        if (dir == null) return null;
        var parts = dir.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar,
            StringSplitOptions.RemoveEmptyEntries);
        // parts[^1] = last directory name; Is(n, name) checks whether the nth-from-last level (parts[^n]) equals name
        bool Is(int fromEnd, string name) =>
            parts.Length > fromEnd && parts[^fromEnd].Equals(name, StringComparison.OrdinalIgnoreCase);
        if (Is(3, "item")) return $"item.{parts[^2]}.{parts[^1]}.";
        if (Is(2, "interaction") && Is(4, "avatar")) return $"interaction.{parts[^1]}.";
        if (Is(2, "action") && Is(4, "avatar")) return $"action.{parts[^3]}.{parts[^1]}.";
        if (Is(2, "avatar")) return $"avatar.{parts[^1]}.";
        return null;
    }

    /// <summary>Preload a plugin directory's lang packs (without executing Lua). Core scripts consume the pack's
    /// "global" texts during their load phase (e.g. menu lines in menus.lua), so this must be called before LoadDirectory(scripts)</summary>
    public static void PreloadPluginLang(string file) => LoadPluginLang(file, PluginPrefixOf(file));

    /// <summary>
    /// Load lang/&lt;code&gt;.json under a plugin directory and merge it into the I18n plugin layer using the convention prefix.
    /// Reserved section "global": its entries (values still limited to string|string[]) are merged without prefix into the global key space
    /// — allowing an avatar pack to contribute persona texts to logical keys referenced by core scripts (e.g. menu.act_cute.says).
    /// </summary>
    private static void LoadPluginLang(string file, string? prefix)
    {
        if (prefix == null) return;
        var dir = Path.GetDirectoryName(file);
        var langDir = dir == null ? null : Path.Combine(dir, "lang");
        if (langDir == null || !Directory.Exists(langDir)) return;
        foreach (var f in Directory.GetFiles(langDir, "*.json").OrderBy(f => f))
        {
            var lang = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
                var bare = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                var global = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

                static void AddEntry(Dictionary<string, object> target, System.Text.Json.JsonProperty e)
                {
                    if (e.Value.ValueKind == System.Text.Json.JsonValueKind.String)
                        target[e.Name] = e.Value.GetString()!;
                    else if (e.Value.ValueKind == System.Text.Json.JsonValueKind.Array)
                        target[e.Name] = e.Value.EnumerateArray()
                            .Where(x => x.ValueKind == System.Text.Json.JsonValueKind.String)
                            .Select(x => x.GetString()!).ToList();
                }

                foreach (var prop in doc.RootElement.EnumerateObject())
                {
                    if (prop.NameEquals("global") &&
                        prop.Value.ValueKind == System.Text.Json.JsonValueKind.Object)
                    {
                        foreach (var e in prop.Value.EnumerateObject()) AddEntry(global, e);
                    }
                    else
                    {
                        AddEntry(bare, prop);
                    }
                }
                if (bare.Count > 0) Core.I18n.AddPluginStrings(prefix, lang, bare);
                if (global.Count > 0) Core.I18n.AddPluginStrings("", lang, global);
            }
            catch (Exception ex)
            {
                Core.DebugLog.Error("lua", Core.I18n.T("log.lua.plugin_lang_failed", f, ex.Message));
            }
        }
    }

    /// <summary>Load a single Lua file (e.g. avatar_rule.lua); on failure, log the error and show a balloon</summary>
    public bool LoadFile(string file)
    {
        try
        {
            _currentFile = file;
            _currentPrefix = PluginPrefixOf(file);
            LoadPluginLang(file, _currentPrefix);
            _script.DoFile(file);
            return true;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", Core.I18n.T("log.lua.load_failed", Path.GetFileName(file), ex.Message));
            _ctx.Tray.ShowBalloon(Core.I18n.T("balloon.lua_load_failed", Path.GetFileName(file), ex.Message));
            return false;
        }
    }

    /// <summary>
    /// Evaluate get_status. Accepts two return shapes: string (status only) or table {status=..., mood=..., say=...}.
    /// The third/fourth arguments are the current status and an options table (sticky/jitter) respectively.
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
            Core.DebugLog.Error("lua", Core.I18n.T("log.lua.get_status_failed", ex.Message));
            _ctx.Tray.ShowBalloon(Core.I18n.T("balloon.lua_get_status_failed", ex.Message));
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
            Core.DebugLog.Error("lua", Core.I18n.T("log.lua.filter_tts_failed", ex.Message));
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
            Core.DebugLog.Error("lua", Core.I18n.T("log.lua.callback_failed", ex.Message));
            _ctx.Tray.ShowBalloon(Core.I18n.T("balloon.lua_callback_failed", ex.Message));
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

    private DynValue RectValue(System.Drawing.Rectangle r)
    {
        var tbl = DynValue.NewTable(_script).Table;
        tbl.Set("x", DynValue.NewNumber(r.X));
        tbl.Set("y", DynValue.NewNumber(r.Y));
        tbl.Set("w", DynValue.NewNumber(r.Width));
        tbl.Set("h", DynValue.NewNumber(r.Height));
        return DynValue.NewTable(tbl);
    }

    /// <summary>Debug-only chunk eval for /api/lua/eval; returns a JSON-friendly result (never throws)</summary>
    public object Eval(string code)
    {
        try
        {
            var v = _script.DoString(code);
            return new { ok = true, type = v.Type.ToString(), value = EvalToJson(v) };
        }
        catch (Exception ex)
        {
            return new { ok = false, error = ex.Message };
        }
    }

    private static object? EvalToJson(DynValue v) => v.Type switch
    {
        DataType.Nil or DataType.Void => null,
        DataType.Boolean => v.Boolean,
        DataType.Number => v.Number,
        DataType.String => v.String,
        DataType.Tuple => v.Tuple.Select(EvalToJson).ToArray(),
        DataType.Table => $"table[{v.Table.Keys.Count()}]",
        _ => v.ToString(),
    };
}
