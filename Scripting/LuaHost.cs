using MoonSharp.Interpreter;

namespace desq.Scripting;

public sealed class PetContext
{
    public required Core.Stats Stats { get; init; }
    public required Core.Animator Animator { get; init; }
    public required Core.TrayService Tray { get; init; }
    public Core.BubbleService? Bubble { get; set; }
    public Dictionary<string, bool> Flags { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class LuaHost
{
    private readonly Script _script;
    private readonly PetContext _ctx;
    private readonly Dictionary<string, List<DynValue>> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public LuaHost(PetContext ctx)
    {
        _ctx = ctx;
        _script = new Script(CoreModules.Basic | CoreModules.String |
            CoreModules.Table | CoreModules.Math | CoreModules.GlobalConsts);
        RegisterPetApi();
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
        t["add_stat"] = (Action<string, int>)((name, delta) =>
        {
            var s = _ctx.Stats;
            switch (name.ToLowerInvariant())
            {
                case "energy": s.Energy += delta; break;
                case "mood": s.Mood += delta; break;
                case "favorability": s.Favorability += delta; break;
                case "exp": s.Exp += delta; break;
            }
        });
        t["register_menu"] = (Action<string, DynValue>)((title, fn) =>
        {
            if (fn.Type != DataType.Function) return;
            _ctx.Tray.AddScriptMenuItem(title, () => Call(fn));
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

        _script.Globals["pet"] = pet;
    }

    public void LoadDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var file in Directory.GetFiles(dir, "*.lua",
                     SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                _script.DoFile(file);
            }
            catch (Exception ex)
            {
                Core.DebugLog.Error("lua", $"加载失败 {Path.GetFileName(file)}: {ex.Message}");
                _ctx.Tray.ShowBalloon($"Lua 加载失败 {Path.GetFileName(file)}: {ex.Message}");
            }
        }
    }

    public string? EvalStatus()
    {
        var fn = _script.Globals.Get("get_status");
        if (fn.Type != DataType.Function) return null;
        try
        {
            var result = _script.Call(fn, BuildStatsTable(), BuildFlagsTable());
            return result.Type == DataType.String ? result.String : null;
        }
        catch (Exception ex)
        {
            Core.DebugLog.Error("lua", $"get_status 执行失败: {ex.Message}");
            _ctx.Tray.ShowBalloon($"get_status 执行失败: {ex.Message}");
            return null;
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

    private Table BuildStatsTable()
    {
        var tbl = DynValue.NewTable(_script).Table;
        foreach (var (k, v) in _ctx.Stats.Snapshot())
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
