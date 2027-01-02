using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.Actions;
using FFXIVClientStructs.FFXIV.Client.Game;
using PreEcho;
using ItemRow = Lumina.Excel.Sheets.Item;

namespace NewFolderThree;

internal sealed unsafe class AutoFoodController : IDisposable
{
    private const long InventoryScanIntervalMs = 2000;

    private static readonly InventoryType[] PlayerBagTypes =
    [
        InventoryType.Inventory1,
        InventoryType.Inventory2,
        InventoryType.Inventory3,
        InventoryType.Inventory4,
    ];

    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IObjectTable _objects;
    private readonly IDataManager _data;
    private readonly IPluginLog _log;

    private readonly List<InventoryFoodOption> _inventoryFoods = new(16);
    private long _lastScanTick;
    private long _lastAttemptTick;
    private float _previousWellFedRemaining;
    private bool _disposed;

    public string Status { get; private set; } = "未啟用";
    public string LastEatenSummary { get; private set; } = "尚未進食";
    public float WellFedRemainingSeconds { get; private set; }
    public int SelectedItemCount { get; private set; }
    public long TotalEaten { get; private set; }
    public IReadOnlyList<InventoryFoodOption> InventoryFoods => _inventoryFoods;

    public AutoFoodController(
        Configuration configuration,
        IClientState clientState,
        ICondition condition,
        IObjectTable objects,
        IDataManager data,
        IPluginLog log)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _clientState = clientState ?? throw new ArgumentNullException(nameof(clientState));
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        _objects = objects ?? throw new ArgumentNullException(nameof(objects));
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public void Update(bool connected, bool fsdActive, bool inDeepDungeon, bool isBossFloor = false)
    {
        if (_disposed)
            return;

        if (!connected || !_clientState.IsLoggedIn || _objects.LocalPlayer is not { } player)
        {
            WellFedRemainingSeconds = 0f;
            SelectedItemCount = 0;
            Status = "等待角色登入";
            return;
        }

        // Track current Well Fed status (StatusId 48) and Item Prohibition (StatusId 1094)
        bool hasWellFed = false;
        float wellFedRemaining = 0f;
        bool itemsProhibited = false;
        bool playerIncapacitated = false;
        foreach (var st in player.StatusList)
        {
            uint sid = st.StatusId;
            if (sid == 0) continue;
            if (sid == AutoFoodPolicy.WellFedStatusId)
            {
                hasWellFed = true;
                wellFedRemaining = Math.Max(wellFedRemaining, st.RemainingTime);
            }
            else if (sid == AutoFoodPolicy.ItemsProhibitedStatusId)
            {
                itemsProhibited = true;
            }
            else if (MchStatusIds.IsPlayerIncapacitated(sid))
            {
                playerIncapacitated = true;
            }
        }
        float currentWellFed = hasWellFed ? wellFedRemaining : 0f;
        if (_lastAttemptTick != 0 &&
            Environment.TickCount64 - _lastAttemptTick <= 15_000 &&
            currentWellFed >= _previousWellFedRemaining + 60f)
        {
            TotalEaten++;
            LastEatenSummary = $"{DateTime.Now:HH:mm:ss} · {FormatFoodLabel(_configuration.AutoFoodItemId, _configuration.AutoFoodItemIsHq)}";
            _lastAttemptTick = 0;
        }
        _previousWellFedRemaining = currentWellFed;
        WellFedRemainingSeconds = currentWellFed;

        uint selectedId = _configuration.AutoFoodItemId;
        bool selectedHq = _configuration.AutoFoodItemIsHq;
        int hqCount = selectedId != 0 ? GetBagItemCount(selectedId, isHq: true) : 0;
        int nqCount = selectedId != 0 ? GetBagItemCount(selectedId, isHq: false) : 0;
        var (effectiveHq, count) = AutoFoodPolicy.ResolveAvailableQuality(
            selectedHq, _configuration.AutoFoodFallbackToNq, hqCount, nqCount);
        SelectedItemCount = count;

        if (!_configuration.AutoFoodEnabled)
        {
            Status = "未啟用";
            return;
        }

        if (!AutoFoodPolicy.IsWithinScope(_configuration.AutoFoodOnlyInDeepDungeonOrFsd, fsdActive, inDeepDungeon))
        {
            Status = "僅限深宮/FSD 生效（目前待機）";
            return;
        }

        if (selectedId == 0)
        {
            Status = "已啟用，請選擇背包中的食物";
            return;
        }

        if (count <= 0)
        {
            Status = $"背包中已無 {FormatFoodLabel(selectedId, selectedHq)}";
            return;
        }

        if (!AutoFoodPolicy.NeedsRefresh(hasWellFed, wellFedRemaining, isBossFloor))
        {
            Status = $"進食中（剩餘 {FormatDuration(wellFedRemaining)}）";
            return;
        }

        bool isTransitioning = _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51];
        bool isBusy = _condition[ConditionFlag.OccupiedInEvent] ||
            _condition[ConditionFlag.OccupiedInQuestEvent] ||
            _condition[ConditionFlag.OccupiedInCutSceneEvent] ||
            _condition[ConditionFlag.WatchingCutscene] ||
            _condition[ConditionFlag.Mounted] ||
            _condition[ConditionFlag.Crafting] ||
            _condition[ConditionFlag.Gathering];
        bool inCombat = _condition[ConditionFlag.InCombat];
        bool isCasting = player.IsCasting || _condition[ConditionFlag.Casting];
        bool actionsBlocked = MechanicExecutionState.ActionsBlocked;

        long now = Environment.TickCount64;
        if (!AutoFoodPolicy.ShouldAttemptEat(
                enabled: true,
                selectedItemId: selectedId,
                availableCount: count,
                isPvP: _clientState.IsPvP,
                isDead: player.IsDead,
                isTransitioning: isTransitioning,
                isBusyOrOccupied: isBusy,
                inCombat: inCombat,
                isCasting: isCasting,
                actionsBlocked: actionsBlocked,
                itemsProhibited: itemsProhibited,
                playerIncapacitated: playerIncapacitated,
                hasWellFed: hasWellFed,
                wellFedRemainingSeconds: wellFedRemaining,
                nowTickMs: now,
                lastAttemptTickMs: _lastAttemptTick,
                isBossFloor: isBossFloor))
        {
            Status = itemsProhibited ? "禁止使用道具中"
                : inCombat ? "待脫戰後自動補食物"
                : isTransitioning || isBusy ? "等待轉場/忙碌結束"
                : "等待使用食物";
            return;
        }

        var manager = ActionManager.Instance();
        uint resolvedItemId = effectiveHq ? selectedId + 1_000_000u : selectedId;
        if (manager == null ||
            manager->AnimationLock > 0.05f ||
            manager->ActionQueued ||
            manager->GetActionStatus(ActionType.Item, resolvedItemId) != 0)
        {
            Status = "等待道具就緒";
            return;
        }

        _lastAttemptTick = now;
        bool dispatched = FsdItemExecutor.UseItem(selectedId, effectiveHq);
        string label = FormatFoodLabel(selectedId, effectiveHq);
        Status = dispatched ? $"已使用 {label}" : $"已送出使用 {label}，等待進食狀態生效";
        _log.Info("[AutoFood] 已送出自動使用食物：{Label}（剩餘進食時間 {Remain:F1}s，dispatched={Dispatched}）",
            label, wellFedRemaining, dispatched);
    }

    public void RefreshInventoryFoods()
    {
        _inventoryFoods.Clear();
        _lastScanTick = Environment.TickCount64;

        var inv = InventoryManager.Instance();
        var itemSheet = _data.GetExcelSheet<ItemRow>();
        if (inv == null || itemSheet == null)
            return;

        var totals = new Dictionary<(uint ItemId, bool IsHq), int>();
        foreach (var bagType in PlayerBagTypes)
        {
            InventoryContainer* container = inv->GetInventoryContainer(bagType);
            if (container == null || !container->IsLoaded || container->Items == null)
                continue;

            int size = container->Size;
            for (int i = 0; i < size; i++)
            {
                InventoryItem* slot = &container->Items[i];
                if (slot->ItemId == 0 || slot->Quantity <= 0)
                    continue;

                uint baseId = slot->ItemId;
                var row = itemSheet.GetRowOrDefault(baseId);
                if (row == null)
                    continue;

                if (row.Value.ItemUICategory.RowId != AutoFoodPolicy.MealItemUiCategoryId ||
                    row.Value.ItemAction.RowId == 0)
                    continue;

                bool isHq = slot->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality);
                var key = (baseId, isHq);
                totals[key] = totals.TryGetValue(key, out int prev) ? prev + slot->Quantity : slot->Quantity;
            }
        }

        foreach (var ((itemId, isHq), qty) in totals)
        {
            var row = itemSheet.GetRowOrDefault(itemId);
            if (row == null)
                continue;
            string name = row.Value.Name.ToString();
            uint ilvl = row.Value.LevelItem.RowId;
            _inventoryFoods.Add(new InventoryFoodOption(itemId, isHq, qty, ilvl, name));
        }

        _inventoryFoods.Sort(static (a, b) =>
        {
            int cmp = b.ItemLevel.CompareTo(a.ItemLevel);
            if (cmp != 0) return cmp;
            cmp = b.IsHq.CompareTo(a.IsHq);
            if (cmp != 0) return cmp;
            return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        });
    }

    public string GetCompactSummary()
    {
        if (!_configuration.AutoFoodEnabled)
            return "未啟用";
        uint selectedId = _configuration.AutoFoodItemId;
        if (selectedId == 0)
            return "未選擇食物";
        bool selectedHq = _configuration.AutoFoodItemIsHq;
        string name = FormatFoodLabel(selectedId, selectedHq);
        if (WellFedRemainingSeconds > 0.5f)
            return $"{name} · {FormatDuration(WellFedRemainingSeconds)}";
        int count = GetBagItemCount(selectedId, selectedHq);
        if (count == 0 && selectedHq && _configuration.AutoFoodFallbackToNq)
            count = GetBagItemCount(selectedId, isHq: false);
        return count > 0 ? $"{name} · x{count}" : $"{name} · 已耗盡";
    }

    public void Draw()
    {
        long now = Environment.TickCount64;
        if (now - _lastScanTick >= InventoryScanIntervalMs)
            RefreshInventoryFoods();

        bool enabled = _configuration.AutoFoodEnabled;
        if (ImGui.Checkbox("自動使用食物（剩餘 < 5 分鐘自動補吃）", ref enabled))
        {
            _configuration.AutoFoodEnabled = enabled;
            // Auto-pick the top food in inventory if none was selected yet.
            if (enabled && _configuration.AutoFoodItemId == 0 && _inventoryFoods.Count > 0)
            {
                _configuration.AutoFoodItemId = _inventoryFoods[0].ItemId;
                _configuration.AutoFoodItemIsHq = _inventoryFoods[0].IsHq;
            }
            _configuration.SavePluginConfig();
        }

        uint selectedId = _configuration.AutoFoodItemId;
        bool selectedHq = _configuration.AutoFoodItemIsHq;
        string preview;
        if (selectedId == 0)
        {
            preview = _inventoryFoods.Count == 0 ? "（背包中未檢測到食物）" : "請選擇食物...";
        }
        else
        {
            int bagCount = GetBagItemCount(selectedId, selectedHq);
            preview = $"{FormatFoodLabel(selectedId, selectedHq)} (x{bagCount})";
        }

        ImGui.SetNextItemWidth(MathF.Max(120f, ImGui.GetContentRegionAvail().X - 134f));
        if (ImGui.BeginCombo("背包食物##autoFoodCombo", preview))
        {
            if (ImGui.Selectable("（不選擇）##autoFoodNone", selectedId == 0))
            {
                _configuration.AutoFoodItemId = 0;
                _configuration.AutoFoodItemIsHq = false;
                _configuration.SavePluginConfig();
            }

            foreach (var food in _inventoryFoods)
            {
                bool isSelected = food.ItemId == selectedId && food.IsHq == selectedHq;
                string label = $"{food.Name}{(food.IsHq ? " [HQ]" : "")} (x{food.Quantity}) [ILv {food.ItemLevel}]##food_{food.ItemId}_{(food.IsHq ? 1 : 0)}";
                if (ImGui.Selectable(label, isSelected))
                {
                    _configuration.AutoFoodItemId = food.ItemId;
                    _configuration.AutoFoodItemIsHq = food.IsHq;
                    _configuration.SavePluginConfig();
                }
                if (isSelected)
                    ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }
        ImGui.SameLine();
        if (ImGui.Button("刷新##refreshAutoFood"))
            RefreshInventoryFoods();

        bool onlyDdOrFsd = _configuration.AutoFoodOnlyInDeepDungeonOrFsd;
        bool fallbackNq = _configuration.AutoFoodFallbackToNq;
        bool optChanged = ImGui.Checkbox("僅在深宮內或 FSD 運行時自動補食物##autoFoodScope", ref onlyDdOrFsd);
        optChanged |= ImGui.Checkbox("HQ 耗盡時回退同款 NQ##autoFoodFallbackNq", ref fallbackNq);
        if (optChanged)
        {
            _configuration.AutoFoodOnlyInDeepDungeonOrFsd = onlyDdOrFsd;
            _configuration.AutoFoodFallbackToNq = fallbackNq;
            _configuration.SavePluginConfig();
        }

        ImGui.PushStyleColor(ImGuiCol.Text, new System.Numerics.Vector4(0.71f, 0.62f, 0.45f, 1f));
        ImGui.TextWrapped($"食物狀態：{Status} | 累計進食：{TotalEaten} 次（上次：{LastEatenSummary}）");
        ImGui.PopStyleColor();
    }

    private int GetBagItemCount(uint itemId, bool isHq)
    {
        var inv = InventoryManager.Instance();
        if (inv == null || itemId == 0)
            return 0;
        return inv->GetInventoryItemCount(itemId, isHq, checkEquipped: false, checkArmory: false);
    }

    private string FormatFoodLabel(uint itemId, bool isHq)
    {
        string name = _data.GetExcelSheet<ItemRow>()?.GetRowOrDefault(itemId)?.Name.ToString() is { Length: > 0 } n
            ? n
            : $"道具 #{itemId}";
        return isHq ? $"{name} [HQ]" : name;
    }

    private static string FormatDuration(float seconds)
    {
        int total = Math.Max(0, (int)MathF.Floor(seconds));
        int mins = total / 60;
        int secs = total % 60;
        return $"{mins}分{secs:D2}秒";
    }

    public void Dispose()
    {
        _disposed = true;
    }

    public readonly record struct InventoryFoodOption(
        uint ItemId,
        bool IsHq,
        int Quantity,
        uint ItemLevel,
        string Name);
}
