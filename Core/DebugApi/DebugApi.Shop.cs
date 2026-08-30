namespace desq.Core;

/// <summary>Economy endpoints: shop, inventory, their grid windows, and interactions.</summary>
public sealed partial class DebugApi
{
    private void RegisterShop()
    {
        Map("GET", "/api/shop", ShopItems);
        Map("POST", "/api/shop/buy", ShopBuy);
        Map("POST", "/api/shop-window", ShopWindowAction);
        Map("GET", "/api/inventory", InventoryGet);
        Map("POST", "/api/inventory", InventoryPost);
        Map("POST", "/api/inventory/use", InventoryUse);
        Map("POST", "/api/inventory-window", InventoryWindowAction);
        Map("GET", "/api/interactions", Interactions);
        Map("POST", "/api/interaction", InteractionStart);
        Map("POST", "/api/interaction/cancel", InteractionCancel);
    }

    private object ShopItems(ApiRequest _) => Ui(() => _host.Shop.Items.Select(i => new
    {
        i.Id,
        i.Title,
        i.Kind,
        i.Price,
        effects = i.Effects,
        i.Emotion,
        desc = i.Description,
        has_icon = i.IconPath != null
    }).ToList());

    private object ShopBuy(ApiRequest req)
    {
        var id = req.RequireString("id");
        return Ui(() =>
        {
            var r = _host.Shop.Buy(id);
            if (!r.Ok) throw new ApiError(400, r.Reason!);
            _host.ShopWindow?.RefreshView();
            return new { bought = id, r.Price, r.MoneyLeft };
        });
    }

    /// <summary>Shop window state snapshot (must be called on the UI thread)</summary>
    private object ShopWindowState()
    {
        var win = _host.ShopWindow;
        return new
        {
            open = win != null,
            tab = win?.CurrentTab,
            selected = win?.SelectedId,
            selected_inventory = win?.SelectedInventoryCount,
            scroll = win?.ScrollOffset ?? 0,
            hint = win?.Hint
        };
    }

    private object ShopWindowAction(ApiRequest req)
    {
        var action = req.RequireString("action");
        return Ui(() => GridWindowAction(action, req,
            _host.OpenShopWindow, _host.CloseShopWindow, () => _host.ShopWindow,
            "api.shop_window_not_open",
            id => I18n.T("shop.error_not_found", id),
            ShopWindowState));
    }

    private object InventoryGet(ApiRequest _) => Ui(() => _host.Inventory.Items);

    private object InventoryPost(ApiRequest req)
    {
        var doc = req.Body;
        var item = req.RequireString("item");
        var count = doc.TryGetProperty("count", out var c) ? c.GetInt32() : 0;
        return Ui(() =>
        {
            _host.Inventory.Set(item, count);
            return _host.Inventory.Items;
        });
    }

    private object InventoryUse(ApiRequest req)
    {
        var item = req.RequireString("item");
        return Ui(() =>
        {
            var (ok, reason) = _host.Shop.UseItem(item);
            if (!ok) throw new ApiError(400, reason!);
            _host.InventoryWindow?.RefreshView();
            return new { used = item, inventory = _host.Inventory.Items };
        });
    }

    /// <summary>Inventory window state snapshot (must be called on the UI thread)</summary>
    private object InventoryWindowState()
    {
        var win = _host.InventoryWindow;
        return new
        {
            open = win != null,
            tab = win?.CurrentTab,
            selected = win?.SelectedId,
            selected_count = win?.SelectedCount,
            scroll = win?.ScrollOffset ?? 0,
            hint = win?.Hint
        };
    }

    private object InventoryWindowAction(ApiRequest req)
    {
        var action = req.RequireString("action");
        return Ui(() => GridWindowAction(action, req,
            _host.OpenInventoryWindow, _host.CloseInventoryWindow, () => _host.InventoryWindow,
            "api.inventory_window_not_open",
            id => I18n.T("api.item_not_in_inventory", id),
            InventoryWindowState));
    }

    private object Interactions(ApiRequest _) => Ui(() => new
    {
        categories = _host.Interactions.All.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select(d => new
            {
                d.Id,
                d.Title,
                d.DurationSec,
                d.Interruptible,
                effects = d.Effects,
                require_level = d.RequireLevel,
                require_item = d.RequireItem,
                require_status = d.RequireStatus
            }).ToList()),
        active = _host.Interactions.ActiveInfo
    });

    private object InteractionStart(ApiRequest req)
    {
        var category = req.RequireString("category");
        var id = req.RequireString("id");
        return Ui(() =>
        {
            var r = _host.Interactions.Start(category, id);
            if (!r.Ok) throw new ApiError(400, r.Reason!);
            return new { started = true, duration = r.DurationSec };
        });
    }

    private object InteractionCancel(ApiRequest req)
    {
        _ = req.Body; // body required by contract (empty body → 400)
        return Ui(() =>
        {
            // No active interaction → 400; active but not interruptible → 200 with reason (preserves original semantics; do not compare message text)
            if (!_host.Interactions.IsBusy)
                throw new ApiError(400, I18n.T("interaction.none_active"));
            var r = _host.Interactions.Cancel();
            return new
            {
                cancelled = r.Cancelled,
                reason = r.Reason,
                ratio = r.Ratio,
                settled = r.Settled,
                penalty = r.Penalty
            };
        });
    }
}
