using System.Numerics;
using global::Dalamud.Bindings.ImGui;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Runtime;
using DeepDungeon.Fsd.Dalamud.Runtime.Scenarios;

namespace DeepDungeon.Fsd.Dalamud;

internal partial class FsdEngine
{
    private string? _farmingError;
    private const string SaveConfirmationTitle = "確認啟動 FSD";
    private const string SaveConfirmationPopup = SaveConfirmationTitle + "###fsd_save_confirmation";
    private const string ResumableSaveNotice =
        "當前地宮存在可以自動繼續的存檔，\n請移步「目前可以自動繼續的存檔」標籤頁查看。";
    private const string NewSaveWarning =
        "如果您確定要開啟新的存檔，請長按下方的確認按鈕，\n此操作可能導致你的存檔消失。";
    private const string ConfirmNewSaveLabel = "確認（長按 5 秒）";
    private const long SaveConfirmationHoldMs = 5000;
    private (ulong Character, FsdFarmingRequest Request)? _pendingFarmingStart;
    private long? _saveConfirmationHoldStartedAt;
    private int _saveConfirmationHoldFrame;
    private static readonly (uint Id, string Name, string ShortName)[] OrderedFarmingDungeons =
    [
        (1u, "死者宮殿", "死宮"),
        (2u, "天之御柱", "天宮"),
        (3u, "正統優雷卡", "正統"),
        (4u, "朝聖交錯路", "朝聖"),
    ];
    private static readonly string[] HoardFloorsetLabels = ["21–30 層", "31–40 層"];
    private static readonly string[] FullSaveDeletionSlotLabels = ["第 1 槽", "第 2 槽"];

    private static string GetSoloAchievementLabel(uint dungeonId) => dungeonId switch
    {
        1u => "死靈術士（成就）",
        2u => "孤膽英雄（成就）",
        3u => "永恆之王（成就）",
        _  => "光耀之人（成就）",
    };

    private static string GetDungeonDisplayName(uint dungeonId) => dungeonId switch
    {
        1u => "死者宮殿",
        2u => "天之御柱",
        3u => "正統優雷卡",
        _  => "朝聖交錯路",
    };

    private sealed record ModeChoice(string Label, FarmingMode Mode, bool Relic, bool Free);

    private static ModeChoice[] GetModeChoicesForDungeon(uint dungeonId) => dungeonId switch
    {
        1u or 2u =>
        [
            new(GetSoloAchievementLabel(dungeonId), FarmingMode.DeepProgression, false, false),
            new("普通登頂", FarmingMode.NormalSummit, false, false),
            new("強化／聚魔柄", FarmingMode.Hoard, true, false),
            new("自由探索", FarmingMode.DeepProgression, false, true),
        ],
        3u =>
        [
            new(GetSoloAchievementLabel(3u), FarmingMode.DeepProgression, false, false),
            new("普通登頂", FarmingMode.NormalSummit, false, false),
            new("挖寶藏", FarmingMode.Hoard, false, false),
            new("強化／聚魔柄", FarmingMode.Hoard, true, false),
            new("自由探索", FarmingMode.DeepProgression, false, true),
        ],
        _ =>
        [
            new(GetSoloAchievementLabel(4u), FarmingMode.DeepProgression, false, false),
            new("普通登頂", FarmingMode.NormalSummit, false, false),
            new("挖寶藏", FarmingMode.Hoard, false, false),
            new("強化／聚魔柄", FarmingMode.Hoard, true, false),
            new("寶藏發現成就", FarmingMode.HoardDiscovery, false, false),
            new("自由探索", FarmingMode.DeepProgression, false, true),
        ],
    };

    private int GetSelectedModeChoiceIndex(FarmingSettings settings, ModeChoice[] choices)
    {
        var baseMode = settings.GetMode(settings.DungeonId);
        for (int i = 0; i < choices.Length; i++)
        {
            var c = choices[i];
            if (settings.FreeExploration)
            {
                if (c.Free) return i;
            }
            else if (settings.RelicMaterial || (settings.DungeonId == 4u && baseMode == FarmingMode.Aetherpool))
            {
                if (c.Relic) return i;
            }
            else if (!c.Free && !c.Relic)
            {
                if (settings.DungeonId == 3u && IsOrthosHoard && c.Mode == FarmingMode.Hoard) return i;
                if (c.Mode == baseMode) return i;
            }
        }
        return 0;
    }

    public (string DungeonName, string ModeName) GetSelectedDungeonSummary()
    {
        var settings = _configuration.Farming;
        uint id = settings.DungeonId is 1u or 2u or 3u ? settings.DungeonId : 4u;
        var choices = GetModeChoicesForDungeon(id);
        int idx = GetSelectedModeChoiceIndex(settings, choices);
        return (GetDungeonDisplayName(id), choices[idx].Label);
    }

    private bool IsOrthosHoard => _configuration.Farming is
        { DungeonId: 3, OrthosHoard: true, FreeExploration: false, RelicMaterial: false };

    private bool IsPtHoardDiscovery => _configuration.Farming is
        { DungeonId: 4, FreeExploration: false, RelicMaterial: false, Mode: FarmingMode.HoardDiscovery };

    private bool IsFixedFloorsetHoard => (IsOrthosHoard || _configuration.Farming.DungeonId == 4) &&
        !_configuration.Farming.FreeExploration &&
        (IsOrthosHoard || _configuration.Farming.RelicMaterial ||
         IsPtHoardDiscovery ||
         _fsfScenarioIndex is 0 or 1 && _configuration.Farming.Mode == FarmingMode.Hoard) &&
        _configuration.Farming.GetPreferences(_configuration,
            IsPtHoardDiscovery ? FarmingMode.HoardDiscovery : FarmingMode.Hoard).BandedEnabled == true;

    private string? GetSelectedDetailedMapScenarioKey() =>
        IsFixedFloorsetHoard
            ? IsOrthosHoard ? DetailedMapScenarioCatalog.EurekaOrthos21To30.Key
                : DetailedMapCatalogManager.GetScenarioKey(
                    (_configuration.Farming.RelicMaterial || IsPtHoardDiscovery) ? 0 : _fsfScenarioIndex)
            : null;

    private void DrawFarmingSelection(bool running)
    {
        var settings = _configuration.Farming;
        uint currentDungeonId = settings.DungeonId is 1u or 2u or 3u ? settings.DungeonId : 4u;

        // V3 2x2 Pixel Dungeon Grid (strict order: 死者宮殿 → 天之御柱 → 正統優雷卡 → 朝聖交錯路)
        ImGui.BeginDisabled(running);
        float availW = MathF.Max(220f, ImGui.GetContentRegionAvail().X);
        float tileGap = 6f;
        float tileW = MathF.Floor((availW - tileGap) * 0.5f);
        float tileH = MathF.Round(ImGui.GetFrameHeight() + 6f);
        var dl = ImGui.GetWindowDrawList();

        for (int i = 0; i < OrderedFarmingDungeons.Length; i++)
        {
            if (i % 2 == 1) ImGui.SameLine(0f, tileGap);
            var (dungeonId, name, _) = OrderedFarmingDungeons[i];
            bool selected = currentDungeonId == dungeonId;
            var pos = ImGui.GetCursorScreenPos();
            var min = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
            var max = min + new Vector2(tileW, tileH);

            bool clicked = ImGui.InvisibleButton($"##fsdDungeonTile_{dungeonId}", new Vector2(tileW, tileH));
            bool hovered = ImGui.IsItemHovered();

            uint bg = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(0.29f, 0.22f, 0.12f, 1f)
                : (hovered ? new Vector4(0.16f, 0.13f, 0.09f, 1f) : new Vector4(0.10f, 0.08f, 0.05f, 1f)));
            uint border = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(0.91f, 0.72f, 0.32f, 1f)
                : new Vector4(0.27f, 0.22f, 0.14f, 1f));
            uint textCol = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(1.00f, 0.95f, 0.54f, 1f)
                : (hovered ? new Vector4(0.96f, 0.90f, 0.76f, 1f) : new Vector4(0.75f, 0.66f, 0.51f, 1f)));

            dl.AddRectFilled(min, max, bg);
            dl.AddRect(min, max, border, 0f, ImDrawFlags.None, 2f);
            string displayLabel = selected ? $"▶ {name}" : name;
            var textSz = ImGui.CalcTextSize(displayLabel);
            dl.AddText(new Vector2(MathF.Round(min.X + 10f), MathF.Round(min.Y + (tileH - textSz.Y) * 0.5f)), textCol, displayLabel);

            if (clicked && !selected)
            {
                settings.DungeonId = dungeonId;
                if (settings.DungeonId != 4u)
                {
                    _fsfScenarioIndex = 1;
                    _configuration.NecromancerFsdScenarioIndex = 1;
                }
                _configuration.Save();
                _farmingError = null;
                currentDungeonId = dungeonId;
            }
        }
        ImGui.EndDisabled();

        // Dynamic Pixel Mode Buttons (Solo Achievement & Normal Summit first for all 4 dungeons)
        ImGui.Spacing();
        var choices = GetModeChoicesForDungeon(currentDungeonId);
        int selectedModeIdx = GetSelectedModeChoiceIndex(settings, choices);

        ImGui.BeginDisabled(running);
        float modeStartX = ImGui.GetCursorScreenPos().X;
        float modeRightLimit = modeStartX + MathF.Max(220f, ImGui.GetContentRegionAvail().X);
        float modeBtnH = MathF.Round(ImGui.GetFrameHeight() + 2f);
        for (int i = 0; i < choices.Length; i++)
        {
            var choice = choices[i];
            var textSz = ImGui.CalcTextSize(choice.Label);
            float btnW = MathF.Round(textSz.X + 18f);
            if (i > 0)
            {
                float nextX = ImGui.GetItemRectMax().X + 6f;
                if (nextX + btnW <= modeRightLimit)
                    ImGui.SameLine(0f, 6f);
            }

            var pos = ImGui.GetCursorScreenPos();
            var min = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
            var max = min + new Vector2(btnW, modeBtnH);
            bool clicked = ImGui.InvisibleButton($"##fsdModeBtn_{currentDungeonId}_{i}", new Vector2(btnW, modeBtnH));
            bool hovered = ImGui.IsItemHovered();
            bool selected = selectedModeIdx == i;

            uint bg = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(0.16f, 0.35f, 0.26f, 1f)
                : (hovered ? new Vector4(0.17f, 0.14f, 0.10f, 1f) : new Vector4(0.10f, 0.08f, 0.06f, 1f)));
            uint border = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(0.39f, 0.85f, 0.62f, 1f)
                : new Vector4(0.27f, 0.22f, 0.14f, 1f));
            uint fg = ImGui.ColorConvertFloat4ToU32(selected
                ? new Vector4(0.91f, 1.00f, 0.95f, 1f)
                : (hovered ? new Vector4(0.96f, 0.90f, 0.76f, 1f) : new Vector4(0.75f, 0.66f, 0.51f, 1f)));

            dl.AddRectFilled(min, max, bg);
            dl.AddRect(min, max, border, 0f, ImDrawFlags.None, 2f);
            dl.AddText(
                new Vector2(MathF.Round(min.X + (btnW - textSz.X) * 0.5f), MathF.Round(min.Y + (modeBtnH - textSz.Y) * 0.5f)),
                fg,
                choice.Label);

            if (clicked && !selected)
            {
                settings.FreeExploration = choice.Free;
                settings.RelicMaterial = choice.Relic;
                settings.SetMode(currentDungeonId, choice.Mode);
                _configuration.Save();
                _farmingError = null;
            }
        }
        ImGui.EndDisabled();
        ImGui.Spacing();

        if (settings.FreeExploration)
        {
            DrawFreeExplorationSelection(running);
            return;
        }

        ImGui.BeginDisabled(running);
        bool preparedStrength = DrawStrengthSaveSource();
        var effectiveMode = settings.RelicMaterial ? FarmingMode.Hoard : settings.GetMode(settings.DungeonId);
        if (settings.RelicMaterial)
            DrawRelicPresetSelection();
        else if (IsOrthosHoard)
        {
            ImGui.TextUnformatted("固定層段 21–30 層");
            if (_detailedMapCatalogManager.CurrentCatalog?.ScenarioKey != DetailedMapScenarioCatalog.EurekaOrthos21To30.Key)
                ImGui.TextDisabled("尚無正統優雷卡詳細地圖，將使用一般探索。");
        }
        else if (effectiveMode == FarmingMode.Hoard)
        {
            int floor = _fsfScenarioIndex;
            ImGui.SetNextItemWidth(160);
            if (ImGui.Combo("起始層段##fsdFloorset", ref floor, HoardFloorsetLabels, 2))
            {
                _fsfScenarioIndex = floor;
                _configuration.NecromancerFsdScenarioIndex = floor;
                _configuration.Save();
            }
        }
        else if (preparedStrength)
            ImGui.TextWrapped("準備1份較多跳層松杜香的 1、11 或 21 層起點存檔");
        else if (effectiveMode == FarmingMode.HoardDiscovery)
            ImGui.TextWrapped("準備1份有至少1個感知寶藏的任意起點層存檔");
        else if (effectiveMode == FarmingMode.NormalSummit)
            ImGui.TextUnformatted($"第 {FarmingPlan.SummitStartFloor(settings.DungeonId)} 層開始，直到登頂");
        ImGui.EndDisabled();
        DrawGripExchangeSettings(running, effectiveMode);
        if (FarmingPlan.IsProgressionMode(effectiveMode))
        {
            DrawExternalSaveSelection(running);
            var prefs = settings.GetPreferences(_configuration, effectiveMode);
            if (prefs.KeepSave && prefs.Cycles == 2 &&
                (_currentInDeepDungeon || _useExternalSave && _externalSelected.HasValue))
            {
                ImGui.BeginDisabled(running);
                DrawSecondSaveStart(settings.DungeonId, settings.DungeonId == 1 ? 200 : 100, prefs);
                ImGui.EndDisabled();
            }
        }
    }

    private void DrawFarmingOptions()
    {
        ImGui.Separator();
        ImGui.Text("FSD 選項");
        ImGui.Indent();
        bool running = _ddHost?.FsdActive == true;
        var activePlan = running ? _ddHost?.Context?.FarmingPlan : null;
        var settings = _configuration.Farming;
        var mode = activePlan?.Mode ?? (settings.RelicMaterial ? FarmingMode.Hoard : settings.GetMode(settings.DungeonId));
        bool free = activePlan?.FreeExploration ?? settings.FreeExploration;
        bool relic = activePlan?.RelicMaterial ?? settings.RelicMaterial;
        bool continuing = activePlan?.ContinuesExistingProgress == true;
        var preferences = settings.GetPreferences(_configuration, mode);
        var options = running ? _ddHost?.RunOptionsProvider?.Current : null;
        bool hoard = options?.BandedEnabled ?? (preferences.BandedEnabled == true);
        bool gold = options?.OpenGold ?? preferences.OpenGold;
        bool silver = options?.OpenSilver ?? preferences.OpenSilver;
        bool bronze = options?.OpenBronze ?? preferences.OpenBronze;
        bool editableChests = free || activePlan is { ManagedContinuation: true, IsProgression: true };
        bool changed;
        ImGui.BeginDisabled(ProgressionPauseLocked);
        ImGui.BeginDisabled(running);
        bool autoDeleteSave = settings.AutoDeleteSaveWhenFull;
        if (ImGui.Checkbox("存檔已滿時自動清理", ref autoDeleteSave))
        {
            settings.AutoDeleteSaveWhenFull = autoDeleteSave;
            _configuration.Save();
        }
        ImGui.SameLine();
        ImGui.BeginDisabled(!autoDeleteSave);
        int deletionSlot = settings.FullSaveDeletionSlot is 0 ? 0 : 1;
        ImGui.SetNextItemWidth(100);
        if (ImGui.Combo("##fullSaveDeletionSlot", ref deletionSlot, FullSaveDeletionSlotLabels, 2))
        {
            settings.FullSaveDeletionSlot = deletionSlot;
            _configuration.Save();
        }
        ImGui.EndDisabled();
        DrawHelpMarker("新建存檔時，若兩槽皆有存檔，優先清理所選槽位後繼續。啟用「保留存檔」時會自動避開已達目標層的保留存檔，絕不誤刪。");
        if (mode == FarmingMode.NormalSummit && !free)
        {
            bool restart = activePlan?.RestartSummitAfterFailure ?? settings.RestartSummitAfterFailure;
            if (ImGui.Checkbox("失敗後重新開始", ref restart))
            {
                settings.RestartSummitAfterFailure = restart;
                _configuration.Save();
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("角色持續倒下 30 秒後退本，退本後可移動滿 0.5 秒才開始重試。");
        }
        ImGui.EndDisabled();
        ImGui.BeginDisabled(!free && FarmingTargetPolicy.LocksHoard(mode));
        changed = ImGui.Checkbox("探索埋藏的寶藏", ref hoard);
        ImGui.EndDisabled();
        DrawFreeBlindSearchOptions(running, free, hoard);
        ImGui.BeginDisabled(!editableChests && FarmingTargetPolicy.LocksGold(mode));
        changed |= ImGui.Checkbox("開啟金寶箱", ref gold);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(!editableChests && FarmingTargetPolicy.LocksSilverBronze(mode) ||
            relic || mode == FarmingMode.Aetherpool && silver && !bronze);
        changed |= ImGui.Checkbox("開啟銀寶箱", ref silver);
        ImGui.EndDisabled();
        ImGui.BeginDisabled(!editableChests && FarmingTargetPolicy.LocksSilverBronze(mode) ||
            mode == FarmingMode.Aetherpool && bronze && !silver);
        changed |= ImGui.Checkbox("開啟銅寶箱", ref bronze);
        ImGui.EndDisabled();
        if (settings.DungeonId == 4 && (relic || mode == FarmingMode.Aetherpool) && ImGui.IsItemHovered())
            ImGui.SetTooltip("要刷陶片，請勾選銅寶箱。");
        if (changed)
        {
            if (!continuing)
            {
                preferences.BandedEnabled = hoard;
                preferences.OpenGold = gold; preferences.OpenSilver = silver; preferences.OpenBronze = bronze;
                _configuration.Save();
            }
            _ddHost?.SetFarmingTargets(hoard, gold, silver, bronze);
            _farmingError = null;
        }
        ImGui.BeginDisabled(mode == FarmingMode.HoardDiscovery);
        bool aggressiveChestInteraction = free
            ? settings.GetFreeExplorationPreferences().AggressiveChestInteraction
            : _configuration.AggressiveChestInteraction;
        if (ImGui.Checkbox("我開箱會卡住很久##aggressiveChestInteraction", ref aggressiveChestInteraction))
        {
            if (free)
            {
                settings.GetFreeExplorationPreferences().AggressiveChestInteraction = aggressiveChestInteraction;
                _ddHost?.RunOptionsProvider?.Update(o => o.LocalAggressiveChestInteraction = aggressiveChestInteraction);
            }
            else _configuration.AggressiveChestInteraction = aggressiveChestInteraction;
            _configuration.Save();
        }
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered())
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 32f);
            ImGui.TextUnformatted("啟用該項目會增加開箱的力度, 如幀數較低或戰鬥時很難成功開箱, 請啟用以增加對輸出或其他外掛搶佔成功率. 若沒有遇到這個問題, 請不要啟用");
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
        ImGui.EndDisabled();
        ImGui.Spacing();
        ImGui.BeginDisabled(continuing);
        DrawCycleOptions(preferences, mode);
        if (FarmingPlan.IsProgressionMode(mode) && !free)
            ImGui.TextWrapped("單輪攻略領取最終層獎勵後會留在副本內。多輪或無限循環會在領獎後退本。");
        ImGui.EndDisabled();
        ImGui.EndDisabled();
        if (running)
        {
            if (ProgressionPauseLocked && _ddHost is { } active && !string.IsNullOrEmpty(active.CurrentStatus))
                ImGui.TextWrapped(active.CurrentStatus);
            ImGui.TextDisabled($"完成循環：{_ddHost!.CompletedLoops}/{(_ddHost.Infinite ? "∞" : _ddHost.TargetLoops)}");
            if ((_ddHost.ActiveFarming?.Session.Plan is { } retryPlan && FarmingSessionPolicy.RetriesAfterFailure(retryPlan)) ||
                _ddHost.FarmingFailures > 0)
                ImGui.TextDisabled($"失敗重試：{_ddHost.FarmingFailures}");
            if (mode == FarmingMode.HoardDiscovery)
                ImGui.TextDisabled($"寶藏發現：{_ddHost.HoardDiscoveries}");
            if (_ddHost.Context?.FarmingPlan?.SaveUse == SaveUse.Prepared)
                ImGui.TextDisabled(_ddHost.PreparedSaveDescription);
        }
        ImGui.Unindent();
    }

    private void DrawCycleOptions(FarmingPreferences preferences, FarmingMode mode)
    {
        bool running = _ddHost?.FsdActive == true;
        bool keep = running ? _ddHost?.Context?.FarmingPlan?.KeepSave == true : preferences.KeepSave;
        ImGui.Text("結束 FSD...");
        bool preparedOnly = !_configuration.Farming.RelicMaterial && !_configuration.Farming.FreeExploration &&
            _configuration.Farming.DungeonId == 4 &&
            _configuration.Farming.Mode is FarmingMode.Aetherpool or FarmingMode.HoardDiscovery;
        ImGui.BeginDisabled(running);
        if (ImGui.Checkbox("保留存檔##fsf_keep", ref keep))
        {
            preferences.KeepSave = keep;
            if (keep)
            {
                preferences.Cycles = preparedOnly ? 1 : 2;
                preferences.Infinite = false;
            }
            _configuration.Save();
        }
        ImGui.EndDisabled();
        DrawHelpMarker("到達目標層後保留該存檔不刪除。\n循環次數為1：完成目前這槽並保留後停止。\n循環次數為2：第一槽達標保留後，自動切至另一槽（若已有未達標的舊檔會先清空），從設定的起始層重打至目標層保留，最終保留兩個目標存檔。\n已達標的保留存檔受保護，不會被「存檔已滿時自動清理」誤刪。");
        ImGui.SameLine();
        ImGui.BeginDisabled(keep);
        bool infinite = _ddHost?.FsdActive == true ? _ddHost.Infinite : preferences.Infinite;
        int cycles = _ddHost?.FsdActive == true ? _ddHost.TargetLoops : preferences.Cycles;
        if (keep)
        {
            infinite = false;
            cycles = preparedOnly ? 1 : TaskContinuationPolicy.RetainedCycles(cycles);
        }
        bool changed = ImGui.Checkbox("無限循環##fsf_inf", ref infinite);
        ImGui.SameLine();
        ImGui.EndDisabled();
        ImGui.BeginDisabled(infinite || keep && (running || preparedOnly));
        ImGui.SetNextItemWidth(64);
        changed |= ImGui.InputInt("循環次數##fsf_loops", ref cycles);
        ImGui.EndDisabled();
        if (mode != FarmingMode.NormalSummit && !keep)
        {
            bool retry = _ddHost?.ActiveFarming?.Session.Plan.ContinueOnFailure ?? preferences.ContinueOnFailure;
            if (ImGui.Checkbox("失敗後繼續##fsf_retry_fail", ref retry))
            {
                preferences.ContinueOnFailure = retry;
                if (_ddHost?.ActiveFarming is { } active)
                {
                    active.Session.SetContinueOnFailure(retry);
                    if (_ddHost.Context is { } ctx) ctx.FarmingPlan = active.Session.Plan;
                }
                _configuration.Save();
            }
        }
        if (changed)
        {
            cycles = keep ? Math.Clamp(cycles, 1, 2) : Math.Max(1, cycles);
            preferences.Cycles = cycles;
            preferences.Infinite = infinite;
            _configuration.Save();
            _ddHost?.SetCycleTargets(cycles, infinite);
        }
    }

    private static void DrawHelpMarker(string text)
    {
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
        {
            ImGui.BeginTooltip();
            ImGui.PushTextWrapPos(ImGui.GetFontSize() * 30f);
            ImGui.TextUnformatted(text);
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }

    public FsdControlResult StartSelectedFarming(FsdStartRequest request)
    {
        if (Service.ClientState.TerritoryType == PreEcho.EncounterCatalog.StandalonePt99Territory)
        {
            if (request.StopAfterFloor.HasValue || request.DiagnosticStartFloor.HasValue || request.ResumeSlot.HasValue ||
                request.Scenario == FsdStartScenario.ControlledSurvey)
                return new(false, "單 99 王戰沒有十層組起點或存檔槽位。");
            if (_dutyState is not { IsInDuty: true, IsTransitioning: false, DungeonId: 4, Floor: 99, PassageOpen: false } ||
                Service.LocalPlayer is not { IsDead: false })
                return new(false, "等待已載入且尚未結束的單 99 王戰。");
            if (!TryStartOutsideDutyFsd(() => new StandalonePt99Scenario(), 1, false, null, out var standaloneError))
                return new(false, standaloneError);
            return new(true, Scenario: StandalonePt99Scenario.Title);
        }
        if (request.Scenario == FsdStartScenario.ControlledSurvey)
            return new FsdControlResult(false, "妖宮受控採集已移除。");
        var settings = _configuration.Farming;
        uint dungeonId = settings.DungeonId is 1 or 2 or 3 ? settings.DungeonId : 4u;
        if (settings.RelicMaterial) return StartRelicFarming(request, dungeonId);
        if (settings.FreeExploration) return StartFreeExploration(request, dungeonId);
        var effectiveMode = settings.GetMode(dungeonId);
        if (FarmingPlan.IsProgressionMode(effectiveMode) && _useExternalSave)
            return StartExternalSave(request, dungeonId);
        bool started = TryStartFarming(CreateSelectedFarmingRequest(request), out string error);
        return new FsdControlResult(started, error);
    }

    private FsdFarmingRequest CreateSelectedFarmingRequest(FsdStartRequest request)
    {
        var settings = _configuration.Farming;
        uint dungeonId = settings.DungeonId is 1 or 2 or 3 ? settings.DungeonId : 4u;
        var effectiveMode = settings.GetMode(dungeonId);
        var p = settings.GetPreferences(_configuration, effectiveMode);
        bool prepared = effectiveMode is FarmingMode.Aetherpool or FarmingMode.HoardDiscovery;
        int startFloor = effectiveMode switch
        {
            FarmingMode.DeepProgression => 1,
            FarmingMode.NormalSummit => FarmingPlan.SummitStartFloor(dungeonId),
            _ => dungeonId == 3 || _fsfScenarioIndex == 0 ? 21 : 31
        };
        return new FsdFarmingRequest(effectiveMode, prepared ? SaveUse.Prepared : SaveUse.Create,
            startFloor, p.Cycles, p.Infinite,
            new FarmingTargets(p.BandedEnabled == true, p.OpenGold, p.OpenSilver, p.OpenBronze),
            request, DungeonId: dungeonId) { ContinueOnFailure = p.ContinueOnFailure, KeepSave = p.KeepSave };
    }

    private void OnFarmingStartClicked()
    {
        if (Service.ClientState.TerritoryType == PreEcho.EncounterCatalog.StandalonePt99Territory)
        {
            var result = StartSelectedFarming(new FsdStartRequest());
            _farmingError = result.Ok ? null : result.Error;
            if (!result.Ok)
                Service.Log.Warning($"[Necromancer] FSD start rejected: {result.Error}");
            return;
        }
        var settings = _configuration.Farming;
        uint dungeonId = settings.DungeonId is 1 or 2 or 3 ? settings.DungeonId : 4u;
        if (settings.RelicMaterial || settings.FreeExploration || _useExternalSave)
        {
            ConfirmPilgrimsJob(dungeonId, () =>
            {
                var result = StartSelectedFarming(new FsdStartRequest());
                _farmingError = result.Ok ? null : result.Error;
                if (!result.Ok)
                    Service.Log.Warning($"[Necromancer] FSD start rejected: {result.Error}");
            }, FarmingJobPopup, ref _pendingFarmingJob);
            return;
        }
        var request = CreateSelectedFarmingRequest(new FsdStartRequest());
        ConfirmPilgrimsJob(request.DungeonId, () => ConfirmFarmingSave(request), FarmingJobPopup, ref _pendingFarmingJob);
    }

    private void ConfirmFarmingSave(FsdFarmingRequest request)
    {
        ulong character = Service.PlayerState.ContentId;
        if (character == 0 || !HasResumableSave(character, request.DungeonId))
        {
            StartFarmingFromUi(request);
            return;
        }

        _pendingFarmingStart = (character, request);
        _saveConfirmationHoldStartedAt = null;
        ImGui.OpenPopup(SaveConfirmationPopup);
    }

    private void DrawFarmingSaveConfirmation(bool startDisabled)
    {
        if (!ImGui.IsPopupOpen(SaveConfirmationPopup))
        {
            _pendingFarmingStart = null;
            _saveConfirmationHoldStartedAt = null;
            return;
        }

        float font = ImGui.GetFontSize();
        var padding = new Vector2(font * 1.3f, font);
        var viewport = ImGui.GetMainViewport();
        float width = Math.Clamp(viewport.WorkSize.X - 4 * padding.X, 14 * font, 35 * font);
        var center = viewport.WorkPos + viewport.WorkSize * 0.5f;
        ImGui.SetNextWindowPos(center, ImGuiCond.Appearing, new Vector2(0.5f));
        float windowWidth = width + 2 * padding.X;
        ImGui.SetNextWindowSizeConstraints(new Vector2(windowWidth, 0), new Vector2(windowWidth, float.MaxValue));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, padding);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, font * 0.7f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, font * 0.7f);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 1f);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, font * 0.4f);
        ImGui.PushStyleColor(ImGuiCol.PopupBg, 0xff382821);
        ImGui.PushStyleColor(ImGuiCol.Border, 0xff82624b);

        bool visible = ImGui.BeginPopupModal(SaveConfirmationPopup,
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoMove);
        try
        {
            if (!visible)
            {
                _saveConfirmationHoldStartedAt = null;
                return;
            }
            if (_pendingFarmingStart is not { } pending || pending.Character != Service.PlayerState.ContentId)
            {
                CloseFarmingSaveConfirmation();
                return;
            }

            DrawSaveConfirmationNotice(width, font);
            ImGui.Spacing();
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + width);
            ImGui.TextUnformatted(NewSaveWarning);
            ImGui.PopTextWrapPos();
            ImGui.Spacing();

            const string cancelLabel = "取消";
            float cancelWidth = ImGui.CalcTextSize(cancelLabel).X + 2.4f * font;
            float confirmWidth = ImGui.CalcTextSize(ConfirmNewSaveLabel).X + 2.4f * font;
            float gap = font * 0.65f;
            float height = ImGui.GetFrameHeight() + font * 0.8f;
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, width - cancelWidth - gap - confirmWidth));
            ImGui.PushStyleColor(ImGuiCol.Button, 0xff47352c);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0xff5b493b);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, 0xff45392e);
            bool cancelled = ImGui.Button(cancelLabel, new Vector2(cancelWidth, height));
            ImGui.PopStyleColor(3);
            if (cancelled)
            {
                CloseFarmingSaveConfirmation();
                return;
            }

            ImGui.SameLine(0, gap);
            ImGui.BeginDisabled(startDisabled);
            ImGui.PushStyleColor(ImGuiCol.Button, 0xff865831);
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, 0xffa37144);
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, 0xff9b6635);
            ImGui.Button(ConfirmNewSaveLabel, new Vector2(confirmWidth, height));
            bool holding = !startDisabled && ImGui.IsItemActive() && ImGui.IsItemHovered() &&
                ImGui.IsMouseDown(ImGuiMouseButton.Left);
            float progress = UpdateSaveConfirmationHold(holding, ImGui.IsMouseClicked(ImGuiMouseButton.Left),
                ImGui.GetFrameCount(), Environment.TickCount64);
            DrawSaveConfirmationProgress(progress, font);
            ImGui.PopStyleColor(3);
            ImGui.EndDisabled();

            if (progress < 1f)
                return;

            CloseFarmingSaveConfirmation();
            StartFarmingFromUi(pending.Request);
        }
        finally
        {
            if (visible) ImGui.EndPopup();
            ImGui.PopStyleColor(2);
            ImGui.PopStyleVar(5);
        }
    }

    private static void DrawSaveConfirmationNotice(float width, float font)
    {
        var draw = ImGui.GetWindowDrawList();
        Vector2 header = ImGui.GetCursorScreenPos();
        float iconSize = 2 * font;
        float iconFont = font * 1.17f;
        draw.AddRectFilled(header, header + new Vector2(iconSize), ImGui.GetColorU32(0xff734e30), font * 0.45f);
        Vector2 iconTextSize = ImGui.CalcTextSize("i") * (iconFont / font);
        draw.AddText(ImGui.GetFont(), iconFont, header + (new Vector2(iconSize) - iconTextSize) * 0.5f,
            ImGui.GetColorU32(0xfffed6bb), "i");
        draw.AddText(ImGui.GetFont(), font * 1.22f, header + new Vector2(iconSize + font * 0.7f, font * 0.39f),
            ImGui.GetColorU32(ImGuiCol.Text), SaveConfirmationTitle);
        ImGui.Dummy(new Vector2(width, iconSize));
        ImGui.Spacing();

        float inset = font * 0.75f;
        float wrapWidth = width - 2 * inset;
        Vector2 card = ImGui.GetCursorScreenPos();
        float cardHeight = ImGui.CalcTextSize(ResumableSaveNotice, false, wrapWidth).Y + 2 * inset;
        draw.AddRectFilled(card, card + new Vector2(width, cardHeight), ImGui.GetColorU32(0xff4e3728), font * 0.45f);
        ImGui.SetCursorScreenPos(card + new Vector2(inset));
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + wrapWidth);
        ImGui.TextUnformatted(ResumableSaveNotice);
        ImGui.PopTextWrapPos();
        ImGui.SetCursorScreenPos(new Vector2(card.X, card.Y + cardHeight));
        ImGui.Dummy(Vector2.Zero);
    }

    private static void DrawSaveConfirmationProgress(float progress, float font)
    {
        Vector2 min = ImGui.GetItemRectMin();
        Vector2 max = ImGui.GetItemRectMax();
        float inset = font * 0.22f;
        float height = font * 0.24f;
        var left = new Vector2(min.X + inset, max.Y - inset - height);
        var right = new Vector2(max.X - inset, max.Y - inset);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(left, right, ImGui.GetColorU32(0xff4b3322), height * 0.5f);
        if (progress > 0)
        {
            right.X = left.X + (right.X - left.X) * progress;
            draw.AddRectFilled(left, right, ImGui.GetColorU32(0xffffc791), height * 0.5f);
        }
    }

    private float UpdateSaveConfirmationHold(bool holding, bool pressed, int frame, long now)
    {
        if (!holding || _saveConfirmationHoldFrame != frame - 1)
            _saveConfirmationHoldStartedAt = null;
        if (holding && pressed)
            _saveConfirmationHoldStartedAt = now;
        _saveConfirmationHoldFrame = frame;
        return _saveConfirmationHoldStartedAt is { } startedAt
            ? Math.Clamp((now - startedAt) / (float)SaveConfirmationHoldMs, 0f, 1f)
            : 0f;
    }

    private void CloseFarmingSaveConfirmation()
    {
        _pendingFarmingStart = null;
        _saveConfirmationHoldStartedAt = null;
        ImGui.CloseCurrentPopup();
    }

    private void StartFarmingFromUi(FsdFarmingRequest request)
    {
        try
        {
            bool started = TryStartFarming(request, out string error);
            _farmingError = started ? null : error;
            if (!started)
                Service.Log.Warning($"[Necromancer] FSD start rejected: {error}");
        }
        catch (Exception ex)
        {
            _farmingError = "啟動 FSD 時發生錯誤，請檢查日誌。";
            Service.Log.Error($"[Necromancer] FSD start failed: {ex}");
        }
    }

    public bool TryStartFarming(FsdFarmingRequest request, out string error)
    {
        var (mode, saveUse, startFloor, cycles, infinite, targets, checkpointOptions, dungeonId) = request;
        if (mode == FarmingMode.DeepProgression && dungeonId is 1 or 2 &&
            Service.LocalPlayer?.ClassJob.RowId is not (23 or 31 or 38))
        {
            error = "死宮／天宮死靈術士（成就）模式僅支援機工士、吟遊詩人、舞者。請切換職業後再啟動。";
            return false;
        }
        var (hoard, gold, silver, bronze) = targets;
        var (stopAfterFloor, diagnosticStartFloor, resumeSlot, holdOnFailure, _) = checkpointOptions ?? new FsdStartRequest();
        bool holdAfterClear = checkpointOptions?.HoldAfterClear == true;
        int maxFloor = dungeonId == 1 ? 200 : 100;
        int terminalEntry = maxFloor - 9;
        bool hoardReview = holdAfterClear && dungeonId == 4 && mode == FarmingMode.Hoard &&
            diagnosticStartFloor is 21 or 31 && !stopAfterFloor.HasValue;
        if (stopAfterFloor.HasValue && (!FarmingPlan.IsProgressionMode(mode) ||
            stopAfterFloor.Value < startFloor + 9 || stopAfterFloor.Value > maxFloor || stopAfterFloor.Value % 10 != 0))
        {
            error = $"停止層數只支援深層攻略模式，且必須為 10 至 {maxFloor} 的十層邊界。";
            return false;
        }
        if (!FarmingPlan.TryCreate(mode, saveUse, startFloor, cycles, infinite, hoard, gold, silver, bronze,
                out var plan, out error, dungeonId)) return false;
        if (!hoardReview && (holdOnFailure || resumeSlot.HasValue) && (mode != FarmingMode.DeepProgression ||
            (!stopAfterFloor.HasValue && (!diagnosticStartFloor.HasValue || resumeSlot.HasValue && !holdOnFailure)) ||
            (resumeSlot.HasValue && (resumeSlot.Value < 0 || !diagnosticStartFloor.HasValue))))
        {
            error = "保留現場須指定深層測試起點或停止層；續用槽位須指定起點，並設定停止層或保留失敗現場。";
            return false;
        }
        bool validDiagnosticStart = dungeonId switch
        {
            1 => diagnosticStartFloor is 1 or 51,
            2 or 3 => diagnosticStartFloor is 1 or 21,
            _ => diagnosticStartFloor is 1 or 21 or 31 or 51 or 71
        };
        if (!hoardReview && diagnosticStartFloor is { } checkpoint && (mode != FarmingMode.DeepProgression ||
            (resumeSlot.HasValue ? checkpoint < 1 || checkpoint > terminalEntry || checkpoint % 10 != 1
                : !validDiagnosticStart) ||
            stopAfterFloor is { } endFloor && endFloor < checkpoint + 9))
        {
            error = "新建測試起點與地宮設定不符；指定續用槽位須為十層組起點，且停止層數如有指定須為組末或之後。";
            return false;
        }
        plan = plan! with { StopAfterFloor = stopAfterFloor, StartFloor = diagnosticStartFloor ?? plan.StartFloor,
            ContinueOnFailure = request.ContinueOnFailure, HoldOnFailure = holdOnFailure,
            HoldAfterClear = holdAfterClear,
            RestartSummitAfterFailure = _configuration.Farming.RestartSummitAfterFailure };
        if (_dutyState is { IsInDuty: true } duty &&
            ((!holdOnFailure && !hoardReview) || !resumeSlot.HasValue || resumeSlot is < 0 or > 1 ||
            duty.IsTransitioning || duty.DungeonId != dungeonId ||
            duty.Floor < plan.StartFloor || duty.Floor >= plan.StartFloor + 10))
        {
            error = "原副本接續只支援保留現場的測試，須指定來源槽位與目前所在層段起點。";
            return false;
        }
        plan = TaskContinuationPolicy.WithRetention(ConfigureGripExchange(plan), request.KeepSave);
        cycles = plan.TargetCycles;
        infinite = plan.Infinite;
        var session = new FarmingSession(plan, resumeSlot ?? -1)
        {
            IsPausedSlotProtected = slot => IsPausedSlotProtected(dungeonId, slot)
        };
        string? key = DetailedMapUsagePolicy.ScenarioKey(plan!);
        bool started = TryStartOutsideDutyFsd(() => CreateLocalFarmingScenario(session), cycles, infinite, key, out error);
        if (started)
        {
            _farmingError = null;
            _configuration.Farming.DungeonId = dungeonId;
            _configuration.Farming.RelicMaterial = false;
            _configuration.Farming.FreeExploration = false;
            _configuration.Farming.SetMode(dungeonId, mode);
            _fsfScenarioIndex = dungeonId == 4 && mode == FarmingMode.Hoard && startFloor == 21 ? 0 : 1;
            _configuration.NecromancerFsdScenarioIndex = _fsfScenarioIndex;
            var p = _configuration.Farming.GetPreferences(_configuration, mode);
            p.BandedEnabled = hoard; p.OpenGold = gold; p.OpenSilver = silver; p.OpenBronze = bronze;
            p.ContinueOnFailure = plan.ContinueOnFailure; p.Cycles = cycles; p.Infinite = infinite;
            _configuration.Save();
        }
        return started;
    }
}
