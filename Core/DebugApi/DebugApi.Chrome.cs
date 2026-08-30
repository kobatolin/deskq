using System.Text.Json;

namespace desq.Core;

/// <summary>Chrome endpoints: pet window, overlay bounds, hover card, theme, tray &amp; avatar menus.</summary>
public sealed partial class DebugApi
{
    private void RegisterChrome()
    {
        Map("POST", "/api/window", WindowSet);
        Map("GET", "/api/overlays", Overlays);
        Map("GET", "/api/hover-card", HoverCardGet);
        Map("POST", "/api/hover-card", HoverCardPost);
        Map("GET", "/api/hover-card/snapshot", HoverCardSnapshot);
        Map("GET", "/api/theme", ThemeGet);
        Map("POST", "/api/theme", ThemePost);
        Map("GET", "/api/menu", MenuList);
        Map("POST", "/api/menu", MenuClick);
        Map("GET", "/api/avatar-menu", AvatarMenuList);
        Map("POST", "/api/avatar-menu/click", AvatarMenuClick);
    }

    private object WindowSet(ApiRequest req)
    {
        var doc = req.Body;
        return Ui(() =>
        {
            if (doc.TryGetProperty("x", out var x) || doc.TryGetProperty("y", out var y))
                _host.Window.Location = new Point(
                    doc.TryGetProperty("x", out var xv) ? xv.GetInt32() : _host.Window.Location.X,
                    doc.TryGetProperty("y", out var yv) ? yv.GetInt32() : _host.Window.Location.Y);
            if (doc.TryGetProperty("visible", out var vis)) _host.Window.Visible = vis.GetBoolean();
            if (doc.TryGetProperty("topmost", out var top)) _host.Window.SetTopMost(top.GetBoolean());
            return new
            {
                x = _host.Window.Location.X,
                y = _host.Window.Location.Y,
                visible = _host.Window.Visible,
                topmost = _host.Window.TopMostCurrent
            };
        });
    }

    private object Overlays(ApiRequest _) => Ui(() =>
    {
        static object? Bounds(Rectangle? r) => r == null
            ? null
            : new { x = r.Value.X, y = r.Value.Y, width = r.Value.Width, height = r.Value.Height };
        return new
        {
            bubble = Bounds(_host.Bubble.CurrentBounds),
            expression = Bounds(_host.Expressions.CurrentBounds),
            status_card = Bounds(_host.StatusCard.CardBounds),
            progress = Bounds(_host.Interactions.ProgressBounds)
        };
    });

    private object HoverCardGet(ApiRequest _) => Ui(() =>
    {
        var bounds = _host.StatusCard.CardBounds;
        return new
        {
            visible = _host.StatusCard.Visible,
            bounds = bounds == null
                ? null
                : new { x = bounds.Value.X, y = bounds.Value.Y,
                        width = bounds.Value.Width, height = bounds.Value.Height },
            theme = _host.StatusCard.ThemeName,
            data = _host.StatusCard.CurrentData()
        };
    });

    private object HoverCardPost(ApiRequest req)
    {
        var doc = req.Body;
        var visible = doc.TryGetProperty("visible", out var v) && v.GetBoolean();
        return Ui(() =>
        {
            if (visible) _host.StatusCard.Show();
            else _host.StatusCard.Hide();
            return new { visible = _host.StatusCard.Visible };
        });
    }

    private object HoverCardSnapshot(ApiRequest _) =>
        new RawResponse("image/png", Ui(() => _host.StatusCard.RenderSnapshotPng()));

    private object ThemeGet(ApiRequest _) => Ui(() => new
    {
        themes = _host.StatusCard.AvailableThemes,
        current = _host.StatusCard.ThemeName
    });

    private object ThemePost(ApiRequest req)
    {
        var name = req.RequireString("name");
        return Ui(() =>
        {
            if (!_host.SetUiTheme(name))
                throw new ApiError(400, I18n.T("api.unknown_theme", name));
            return new { applied = true, current = _host.StatusCard.ThemeName };
        });
    }

    private object MenuList(ApiRequest _) => Ui(() => _host.Tray.ListMenuTitles());

    private object MenuClick(ApiRequest req)
    {
        var title = req.RequireString("title");
        return Ui(() => new { clicked = _host.Tray.ClickMenuItem(title) });
    }

    private object AvatarMenuList(ApiRequest _)
    {
        var menu = _host.AvatarMenu;
        if (menu == null) return Ui(() => Array.Empty<object>());
        return Ui(() => menu.List());
    }

    private object AvatarMenuClick(ApiRequest req)
    {
        var doc = req.Body;
        var pathList = doc.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.Array
            ? p.EnumerateArray().Select(e => e.GetString()!).Where(s => s != null).ToList()
            : new List<string>();
        if (pathList.Count == 0 && doc.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String)
            pathList.Add(t.GetString()!);

        return Ui(() =>
        {
            var menu = _host.AvatarMenu;
            if (menu == null) throw new ApiError(400, I18n.T("api.avatar_menu_not_ready"));
            var ok = menu.Click(pathList, out var reason);
            if (!ok) throw new ApiError(400, reason ?? I18n.T("api.click_failed"));
            return new { clicked = true };
        });
    }
}
