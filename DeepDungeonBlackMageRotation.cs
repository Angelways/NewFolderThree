using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Runtime;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using PreEcho;
using ActionRow = Lumina.Excel.Sheets.Action;
using BattleNpcSubKind = Dalamud.Game.ClientState.Objects.Enums.BattleNpcSubKind;
using GameActionType = FFXIVClientStructs.FFXIV.Client.Game.ActionType;
using ObjectKind = Dalamud.Game.ClientState.Objects.Enums.ObjectKind;

namespace NewFolderThree;

internal sealed unsafe class DeepDungeonBlackMageRotation : IDisposable
{
    private const int GlobalRecastGroup = 57;
    private const long DispatchCooldownMs = 150;
    private const long ManafontHoldMs = 400;
    private const long TransposeHoldMs = 400;
    private const long TriplecastHoldMs = 600;
    private const long SwiftcastHoldMs = 600;
    private const long LeyLinesHoldMs = 1200;
    private const long RetraceHoldMs = 1200;
    private const long ManawardHoldMs = 1500;
    private const long AddleHoldMs = 1500;
    private const long AmplifierHoldMs = 800;
    private const long ExternalAcrDisableRetryMs = 5000;
    private const long MovingGraceMs = 150;

    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IObjectTable _objects;
    private readonly ITargetManager _targets;
    private readonly IJobGauges _jobGauges;
    private readonly IDataManager _data;
    private readonly ICommandManager _commands;
    private readonly IPluginLog _log;
    private readonly List<BlmSmartAoeEnemy> _enemyBuffer = new(32);

    private long _lastDispatchTick;
    private long _lastManafontTick;
    private long _lastTransposeTick;
    private long _lastTriplecastTick;
    private long _lastSwiftcastTick;
    private long _lastLeyLinesTick;
    private long _lastRetraceTick;
    private long _lastManawardTick;
    private long _lastAddleTick;
    private long _lastAmplifierTick;
    private long _lastIceRefillNearFinishTick;
    private long _lastFire3NearFinishTick;
    private long _lastBlizzard3NearFinishTick;
    private long _lastFlareStarNearFinishTick;
    private long _nextExternalDisableAttemptTick;
    private bool _externalAcrDisabledForSession;
    private bool _disposed;

    // Movement tracking
    private Vector3 _lastPlayerPos;
    private bool _hasLastPlayerPos;
    private long _lastMovedTick;
    private long _standingSinceTick;

    // Diagnostics for live UI & MCP inspection
    public string Status { get; private set; } = "待機中";
    public string LastActionSummary { get; private set; } = "尚未施放";
    public uint LastDispatchedActionId { get; private set; }
    public long TotalDispatches { get; private set; }
    public long OgcdDispatches { get; private set; }
    public long GcdDispatches { get; private set; }
    public long ManawardDispatches { get; private set; }
    public long RetraceDispatches { get; private set; }
    public long LeyLinesDispatches { get; private set; }
    public long LeyLinesYOffsetBlocks { get; private set; }
    public long AbilityBanSkips { get; private set; }
    public long AbilityBanSpellDispatches { get; private set; }
    public bool LastAbilitiesProhibited { get; private set; }
    public bool LastSpellsProhibited { get; private set; }
    public bool LastYAxisOffsetActive { get; private set; }
    public bool LastIsMoving { get; private set; }
    public bool LastHasLeyLines { get; private set; }
    public bool LastHasCircleOfPower { get; private set; }
    public BlmSmartAoeMode LastEffectiveAoeMode { get; private set; } = BlmSmartAoeMode.AlwaysAllow;
    public BlmSmartAoeEvaluation LastSmartAoe { get; private set; }
    public byte LastAstralFire { get; private set; }
    public byte LastUmbralIce { get; private set; }
    public byte LastUmbralHearts { get; private set; }
    public byte LastAstralSoul { get; private set; }
    public byte LastPolyglot { get; private set; }
    public bool IsActiveForBlackMage { get; private set; }

    public DeepDungeonBlackMageRotation(
        Configuration configuration,
        IClientState clientState,
        ICondition condition,
        IObjectTable objects,
        ITargetManager targets,
        IJobGauges jobGauges,
        IDataManager data,
        ICommandManager commands,
        IPluginLog log)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _clientState = clientState ?? throw new ArgumentNullException(nameof(clientState));
        _condition = condition ?? throw new ArgumentNullException(nameof(condition));
        _objects = objects ?? throw new ArgumentNullException(nameof(objects));
        _targets = targets ?? throw new ArgumentNullException(nameof(targets));
        _jobGauges = jobGauges ?? throw new ArgumentNullException(nameof(jobGauges));
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _commands = commands ?? throw new ArgumentNullException(nameof(commands));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    public bool ShouldSuppressExternalAcr(bool fsdActive, bool connected)
    {
        if (!_configuration.BuiltInBlackMageRotationEnabled || !connected || _clientState.IsPvP)
            return false;
        var player = _objects.LocalPlayer;
        if (player == null || player.ClassJob.RowId != BlmActionIds.BlackMageJobId || player.Level < 80)
            return false;
        return fsdActive || (_configuration.BlackMageActiveOutsideFsdInDeepDungeon && _condition[ConditionFlag.InDeepDungeon]);
    }

    public void Update(
        bool fsdActive,
        bool canAttack,
        bool canBossAttack,
        bool connected,
        in DeepDungeonStateSnapshot duty,
        bool yAxisOffsetActive = false)
    {
        IsActiveForBlackMage = false;
        LastYAxisOffsetActive = yAxisOffsetActive;

        if (_disposed || !_configuration.BuiltInBlackMageRotationEnabled)
        {
            Status = "已關閉";
            _externalAcrDisabledForSession = false;
            return;
        }

        if (!connected || !_clientState.IsLoggedIn)
        {
            Status = "未登入";
            _externalAcrDisabledForSession = false;
            return;
        }

        if (_clientState.IsPvP)
        {
            Status = "僅支援 PvE";
            return;
        }

        var player = _objects.LocalPlayer;
        if (player == null || player.ClassJob.RowId != BlmActionIds.BlackMageJobId)
        {
            Status = "目前職業非黑魔法師";
            _externalAcrDisabledForSession = false;
            return;
        }

        if (player.Level < 80)
        {
            Status = $"僅支援 80–100 級（目前 Lv.{player.Level}）";
            return;
        }

        bool inDeepDungeon = duty.IsInDuty || _condition[ConditionFlag.InDeepDungeon];
        bool allowedByScope = fsdActive || (_configuration.BlackMageActiveOutsideFsdInDeepDungeon && inDeepDungeon);
        if (!allowedByScope)
        {
            Status = "等待 FSD 運行";
            _externalAcrDisabledForSession = false;
            return;
        }

        IsActiveForBlackMage = true;
        long now = Environment.TickCount64;
        EnsureExternalAcrDisabledIfConfigured(now);

        // Update player movement state
        Vector3 curPos = player.Position;
        if (!_hasLastPlayerPos)
        {
            _lastPlayerPos = curPos;
            _hasLastPlayerPos = true;
            _standingSinceTick = now;
        }
        else
        {
            float movedSq = Vector3.DistanceSquared(
                new Vector3(_lastPlayerPos.X, 0f, _lastPlayerPos.Z),
                new Vector3(curPos.X, 0f, curPos.Z));
            _lastPlayerPos = curPos;
            if (movedSq > 0.0001f)
            {
                _lastMovedTick = now;
                _standingSinceTick = now;
            }
        }
        bool isMoving = now - _lastMovedTick < MovingGraceMs;
        float standingStillSeconds = isMoving ? 0f : (now - _standingSinceTick) / 1000f;
        LastIsMoving = isMoving;

        if (_condition[ConditionFlag.BetweenAreas] ||
            _condition[ConditionFlag.BetweenAreas51] ||
            _condition[ConditionFlag.OccupiedInEvent] ||
            _condition[ConditionFlag.OccupiedInQuestEvent] ||
            _condition[ConditionFlag.Occupied30] ||
            _condition[ConditionFlag.Occupied33] ||
            _condition[ConditionFlag.Occupied39] ||
            _condition[ConditionFlag.WatchingCutscene] ||
            _condition[ConditionFlag.Mounted] ||
            player.IsDead)
        {
            Status = player.IsDead ? "角色已倒下" : "等待轉場/交互結束";
            return;
        }

        if (fsdActive && !canAttack)
        {
            Status = "等待 FSD 允許輸出";
            return;
        }

        bool inCombat = _condition[ConditionFlag.InCombat];
        uint dungeonId = duty.IsValid ? duty.DungeonId : 0;
        int floor = duty.IsValid ? duty.Floor : 0;
        bool isBossFloor = duty.IsValid &&
            (duty.FloorKind == DeepDungeonFloorKind.Boss ||
             ((dungeonId is 3 or 4) && floor == 99));
        if (fsdActive && isBossFloor && !inCombat && !canBossAttack)
        {
            Status = "等待首領戰就位";
            return;
        }

        if (MechanicExecutionState.ActionsBlocked)
        {
            Status = "機制鎖定行動";
            return;
        }

        if (player.IsCasting)
        {
            Status = "詠唱中";
            return;
        }

        var manager = ActionManager.Instance();
        if (manager == null)
        {
            Status = "ActionManager 不可用";
            return;
        }

        if (now - _lastDispatchTick < DispatchCooldownMs)
            return;

        // Read player statuses
        bool abilitiesProhibited = false;
        bool spellsProhibited = false;
        bool playerIncapacitated = false;
        bool isDeepDungeonHaste = false;
        bool hasFirestarter = false;
        bool hasThunderhead = false;
        bool hasTriplecast = false;
        bool hasSwiftcast = false;
        bool hasManaward = false;
        bool hasLeyLines = false;
        float leyLinesRemaining = 0f;
        bool hasCircleOfPower = false;

        foreach (var st in player.StatusList)
        {
            uint sid = st.StatusId;
            if (sid == 0) continue;
            if (BlmStatusIds.IsAbilityProhibited(sid)) abilitiesProhibited = true;
            if (BlmStatusIds.IsSpellProhibited(sid)) spellsProhibited = true;
            if (BlmStatusIds.IsPlayerIncapacitated(sid)) playerIncapacitated = true;
            if (BlmStatusIds.IsPyreticOrAccelBomb(sid) && st.RemainingTime is > 0f and <= 1.6f)
                playerIncapacitated = true;
            if (sid == BlmStatusIds.DeepDungeonHaste) isDeepDungeonHaste = true;
            if (sid == BlmStatusIds.Firestarter) hasFirestarter = true;
            if (sid == BlmStatusIds.Thunderhead) hasThunderhead = true;
            if (sid == BlmStatusIds.Triplecast) hasTriplecast = true;
            if (sid == BlmStatusIds.Swiftcast) hasSwiftcast = true;
            if (sid == BlmStatusIds.Manaward) hasManaward = true;
            if (sid == BlmStatusIds.LeyLines)
            {
                hasLeyLines = true;
                leyLinesRemaining = Math.Max(leyLinesRemaining, st.RemainingTime);
            }
            if (sid == BlmStatusIds.CircleOfPower) hasCircleOfPower = true;
        }

        LastAbilitiesProhibited = abilitiesProhibited;
        LastSpellsProhibited = spellsProhibited;
        LastHasLeyLines = hasLeyLines;
        LastHasCircleOfPower = hasCircleOfPower;

        // Read BLM job gauge & project in-flight casts within the 0.55s slidecast/queue window
        var gauge = _jobGauges.Get<BLMGauge>();
        bool nearCastFinish = player.IsCasting && player.TotalCastTime > 0.1f &&
            (player.TotalCastTime - player.CurrentCastTime) <= 0.55f;
        uint castId = nearCastFinish ? player.CastActionId : 0u;
        if (castId is BlmActionIds.Blizzard4 or BlmActionIds.Freeze)
            _lastIceRefillNearFinishTick = now;
        else if (castId is BlmActionIds.Fire3 or BlmActionIds.HighFire2)
            _lastFire3NearFinishTick = now;
        else if (castId is BlmActionIds.Blizzard3 or BlmActionIds.HighBlizzard2)
            _lastBlizzard3NearFinishTick = now;
        else if (castId == BlmActionIds.FlareStar)
            _lastFlareStarNearFinishTick = now;

        bool iceRefillPending = castId is BlmActionIds.Blizzard4 or BlmActionIds.Freeze ||
            (now - _lastIceRefillNearFinishTick < 400);
        bool fire3Pending = castId is BlmActionIds.Fire3 or BlmActionIds.HighFire2 ||
            (now - _lastFire3NearFinishTick < 350);
        bool blizzard3Pending = castId is BlmActionIds.Blizzard3 or BlmActionIds.HighBlizzard2 ||
            (now - _lastBlizzard3NearFinishTick < 350);
        bool flareStarPending = castId == BlmActionIds.FlareStar ||
            (now - _lastFlareStarNearFinishTick < 350);
        bool fire4Pending = castId == BlmActionIds.Fire4;

        bool effectiveInAf = fire3Pending ? true : blizzard3Pending ? false : gauge.InAstralFire;
        bool effectiveInUi = blizzard3Pending ? true : fire3Pending ? false : gauge.InUmbralIce;
        byte effectiveAfStacks = fire3Pending ? (byte)3 : blizzard3Pending ? (byte)0 : gauge.AstralFireStacks;
        byte effectiveUiStacks = blizzard3Pending ? (byte)3 : fire3Pending ? (byte)0 : gauge.UmbralIceStacks;
        byte effectiveUh = iceRefillPending ? (byte)3 : gauge.UmbralHearts;
        uint effectiveMp = iceRefillPending ? Math.Max(player.CurrentMp, 10_000u) : player.CurrentMp;
        byte rawAstralSoul = (byte)Math.Clamp(gauge.AstralSoulStacks, 0, 6);
        byte effectiveAstralSoul = flareStarPending
            ? (byte)0
            : (fire4Pending ? (byte)Math.Min(6, rawAstralSoul + 1) : rawAstralSoul);

        LastAstralFire = gauge.AstralFireStacks;
        LastUmbralIce = gauge.UmbralIceStacks;
        LastUmbralHearts = gauge.UmbralHearts;
        LastAstralSoul = rawAstralSoul;
        LastPolyglot = gauge.PolyglotStacks;

        // Read GCD & animation lock
        float animLock = manager->AnimationLock;
        bool actionQueued = manager->ActionQueued;
        RecastDetail* gcdDetail = manager->GetRecastGroupDetail(GlobalRecastGroup);
        float gcdTotal = gcdDetail != null && gcdDetail->Total > 0.5f
            ? gcdDetail->Total
            : Math.Max(1.5f, ActionManager.GetAdjustedRecastTime(GameActionType.Action, BlmActionIds.Fire1, true) / 1000f);
        float gcdRemaining = gcdDetail != null && gcdDetail->IsActive
            ? Math.Max(0f, gcdDetail->Total - gcdDetail->Elapsed)
            : 0f;

        float minWeaveGcd = (isDeepDungeonHaste || hasCircleOfPower)
            ? DeepDungeonBlackMagePolicy.FastOgcdWeaveMinGcdRemaining
            : DeepDungeonBlackMagePolicy.OgcdWeaveMinGcdRemaining;
        bool canUseGcd = !actionQueued && gcdRemaining <= DeepDungeonBlackMagePolicy.GcdQueueWindowSeconds && animLock <= 0.15f;
        bool canWeaveOgcd = !actionQueued && animLock <= 0.05f && (gcdRemaining >= minWeaveGcd || gcdRemaining <= 0.01f);
        bool emergencyManawardNeeded = player.MaxHp > 0 &&
            (float)player.CurrentHp / player.MaxHp <= DeepDungeonBlackMagePolicy.EmergencyManawardHpRatio;
        bool canEmergencyOgcd = !actionQueued && animLock <= 0.05f && inCombat && !abilitiesProhibited &&
            emergencyManawardNeeded && !hasManaward;

        // Check combatant target
        var target = _targets.Target as IBattleChara;
        bool hasValidTarget = target != null &&
            target.ObjectKind == ObjectKind.BattleNpc &&
            (BattleNpcSubKind)target.SubKind == BattleNpcSubKind.Combatant &&
            target.IsTargetable &&
            !target.IsDead &&
            target.CurrentHp > 0 &&
            target.Address != 0;

        byte level = player.Level;
        ulong playerId = player.GameObjectId;
        var nativePlayer = (GameObject*)player.Address;
        ulong targetId = hasValidTarget ? target!.GameObjectId : 0;
        var nativeTarget = hasValidTarget ? (GameObject*)target!.Address : null;

        // Out-of-combat downtime prep: enter combat at 100% MP + UI3 + 3 Umbral Hearts
        uint rangeCheck = hasValidTarget
            ? ActionManager.GetActionInRangeOrLoS(BlmActionIds.Scathe, nativePlayer, nativeTarget)
            : 1u;
        bool targetInRange = hasValidTarget && rangeCheck is (0 or 565);
        bool needsOocPrep = !inCombat && inDeepDungeon && (canUseGcd || canWeaveOgcd) &&
            (!targetInRange ||
             (gauge.InUmbralIce && (gauge.UmbralIceStacks < 3 || gauge.UmbralHearts < 3 || player.CurrentMp < 9200)) ||
             (gauge.InAstralFire && player.CurrentMp < 2400 && gauge.AstralSoulStacks < 6));
        if (needsOocPrep)
        {
            var oocInput = new BlackMageRotationInput(
                PlayerLevel: level,
                InCombat: false,
                HasValidTarget: false,
                IsBossTarget: false,
                IsPreBossFloor: false,
                PassageOpen: false,
                IsMoving: isMoving,
                StandingStillSeconds: standingStillSeconds,
                YAxisOffsetActive: yAxisOffsetActive,
                PlayerCurrentHp: player.CurrentHp,
                PlayerMaxHp: player.MaxHp,
                CurrentMp: player.CurrentMp,
                TargetCurrentHp: 0,
                TargetMaxHp: 0,
                AbilitiesProhibited: abilitiesProhibited,
                SpellsProhibited: spellsProhibited,
                PlayerIncapacitated: playerIncapacitated,
                TargetInvulnerable: false,
                ActionsBlocked: false,
                CanWeaveOgcd: canWeaveOgcd,
                CanEmergencyOgcd: false,
                CanUseGcd: canUseGcd,
                GcdRemaining: gcdRemaining,
                GcdTotal: gcdTotal,
                InAstralFire: gauge.InAstralFire,
                InUmbralIce: gauge.InUmbralIce,
                AstralFireStacks: gauge.AstralFireStacks,
                UmbralIceStacks: gauge.UmbralIceStacks,
                UmbralHearts: gauge.UmbralHearts,
                PolyglotStacks: gauge.PolyglotStacks,
                AstralSoulStacks: (byte)Math.Clamp(gauge.AstralSoulStacks, 0, 6),
                IsParadoxActive: gauge.IsParadoxActive,
                EnochianTimerMs: gauge.EnochianTimer,
                HasFirestarter: hasFirestarter,
                HasThunderhead: hasThunderhead,
                HasTriplecast: hasTriplecast,
                HasSwiftcast: hasSwiftcast,
                HasManaward: hasManaward,
                HasLeyLines: hasLeyLines,
                LeyLinesRemaining: leyLinesRemaining,
                HasCircleOfPower: hasCircleOfPower,
                TargetHasAddle: false,
                TargetThunderRemaining: 0f,
                RecentlyUsedManafont: now - _lastManafontTick < ManafontHoldMs,
                RecentlyUsedTranspose: now - _lastTransposeTick < TransposeHoldMs,
                RecentlyUsedTriplecast: now - _lastTriplecastTick < TriplecastHoldMs,
                RecentlyUsedSwiftcast: now - _lastSwiftcastTick < SwiftcastHoldMs,
                RecentlyUsedLeyLines: now - _lastLeyLinesTick < LeyLinesHoldMs,
                RecentlyUsedRetrace: now - _lastRetraceTick < RetraceHoldMs,
                RecentlyUsedManaward: now - _lastManawardTick < ManawardHoldMs,
                RecentlyUsedAddle: now - _lastAddleTick < AddleHoldMs,
                RecentlyUsedAmplifier: now - _lastAmplifierTick < AmplifierHoldMs,
                SmartAoe: default,
                Fire3: default,
                Fire4: default,
                Blizzard3: default,
                Blizzard4: default,
                Despair: default,
                FlareStar: default,
                Paradox: default,
                Xenoglossy: default,
                Foul: default,
                ThunderSingle: default,
                ThunderAoe: default,
                HighFire2: default,
                HighBlizzard2: default,
                Freeze: default,
                Flare: default,
                UmbralSoul: ProbeSkill(manager, level, BlmActionIds.UmbralSoul, nativePlayer, null, playerId, isOgcd: false, targetsSelf: true, gcdRemaining),
                Scathe: default,
                Transpose: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Transpose, nativePlayer, null, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
                Manafont: default,
                Amplifier: default,
                LeyLines: default,
                Retrace: default,
                Triplecast: default,
                Swiftcast: default,
                Manaward: default,
                Addle: default);

            var oocDecision = DeepDungeonBlackMagePolicy.Decide(oocInput);
            if (oocDecision.ActionId != 0)
            {
                DispatchDecision(manager, oocDecision, playerId, 0, nativePlayer, null, now, abilitiesProhibited);
                return;
            }
        }

        if (!hasValidTarget)
        {
            Status = "等待目標";
            return;
        }

        if (!canUseGcd && !canWeaveOgcd && !canEmergencyOgcd)
        {
            Status = abilitiesProhibited ? "能力封印（等待魔法CD）" : "等待技能窗口";
            return;
        }

        if (!targetInRange)
        {
            Status = "目標超出射程或無視線";
            return;
        }

        // Read target statuses
        bool targetInvulnerable = false;
        bool targetHasAddle = false;
        float targetThunderRemaining = 0f;
        foreach (var st in target!.StatusList)
        {
            uint sid = st.StatusId;
            if (sid == 0) continue;
            if (BlmStatusIds.IsTargetInvulnerableForBlackMage(sid)) targetInvulnerable = true;
            if (sid == BlmStatusIds.Addle) targetHasAddle = true;
            if (BlmStatusIds.IsThunderDot(sid) && st.SourceId == player.EntityId)
                targetThunderRemaining = Math.Max(targetThunderRemaining, st.RemainingTime);
        }

        LastEffectiveAoeMode = DeepDungeonBlmSmartAoePolicy.ResolveEffectiveMode(
            _configuration.BlackMageSmartAoeMode, dungeonId, floor);
        BlmSmartAoeEvaluation smartAoe = EvaluateSmartAoe(target, dungeonId, floor);
        LastSmartAoe = smartAoe;

        bool isBossTarget = isBossFloor || target.MaxHp >= player.MaxHp * 8;
        bool isPreBossFloor = duty.IsValid && !isBossFloor && floor > 0 &&
            (floor % 10 == 9 || ((dungeonId is 3 or 4) && floor == 98));
        bool passageOpen = false;
        if (isPreBossFloor)
        {
            var efw = EventFramework.Instance();
            var dd = efw != null ? efw->GetInstanceContentDeepDungeon() : null;
            passageOpen = dd != null && dd->PassageProgress >= 11;
        }

        // Track Ley Lines suppressed by Y-axis offset for live diagnostics
        if (yAxisOffsetActive && inCombat && !abilitiesProhibited && !hasLeyLines &&
            canWeaveOgcd && standingStillSeconds >= DeepDungeonBlackMagePolicy.LeyLinesMinStandingSeconds)
        {
            var llProbe = ProbeSkill(manager, level, BlmActionIds.LeyLines, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining);
            if (llProbe.ReadyForUse)
                LeyLinesYOffsetBlocks++;
        }

        // Probe Paradox via Fire1 adjusted ID (which morphs to 25797 when Paradox crystal active)
        bool paradoxMorphed = gauge.IsParadoxActive &&
            manager->GetAdjustedActionId(BlmActionIds.Fire1) == BlmActionIds.Paradox;

        var input = new BlackMageRotationInput(
            PlayerLevel: level,
            InCombat: inCombat,
            HasValidTarget: true,
            IsBossTarget: isBossTarget,
            IsPreBossFloor: isPreBossFloor,
            PassageOpen: passageOpen,
            IsMoving: isMoving,
            StandingStillSeconds: standingStillSeconds,
            YAxisOffsetActive: yAxisOffsetActive,
            PlayerCurrentHp: player.CurrentHp,
            PlayerMaxHp: player.MaxHp,
            CurrentMp: effectiveMp,
            TargetCurrentHp: target.CurrentHp,
            TargetMaxHp: target.MaxHp,
            AbilitiesProhibited: abilitiesProhibited,
            SpellsProhibited: spellsProhibited,
            PlayerIncapacitated: playerIncapacitated,
            TargetInvulnerable: targetInvulnerable,
            ActionsBlocked: false,
            CanWeaveOgcd: canWeaveOgcd,
            CanEmergencyOgcd: canEmergencyOgcd,
            CanUseGcd: canUseGcd,
            GcdRemaining: gcdRemaining,
            GcdTotal: gcdTotal,
            InAstralFire: effectiveInAf,
            InUmbralIce: effectiveInUi,
            AstralFireStacks: effectiveAfStacks,
            UmbralIceStacks: effectiveUiStacks,
            UmbralHearts: effectiveUh,
            PolyglotStacks: gauge.PolyglotStacks,
            AstralSoulStacks: effectiveAstralSoul,
            IsParadoxActive: paradoxMorphed,
            EnochianTimerMs: gauge.EnochianTimer,
            HasFirestarter: hasFirestarter,
            HasThunderhead: hasThunderhead,
            HasTriplecast: hasTriplecast,
            HasSwiftcast: hasSwiftcast,
            HasManaward: hasManaward,
            HasLeyLines: hasLeyLines,
            LeyLinesRemaining: leyLinesRemaining,
            HasCircleOfPower: hasCircleOfPower,
            TargetHasAddle: targetHasAddle,
            TargetThunderRemaining: targetThunderRemaining,
            RecentlyUsedManafont: now - _lastManafontTick < ManafontHoldMs,
            RecentlyUsedTranspose: now - _lastTransposeTick < TransposeHoldMs,
            RecentlyUsedTriplecast: now - _lastTriplecastTick < TriplecastHoldMs,
            RecentlyUsedSwiftcast: now - _lastSwiftcastTick < SwiftcastHoldMs,
            RecentlyUsedLeyLines: now - _lastLeyLinesTick < LeyLinesHoldMs,
            RecentlyUsedRetrace: now - _lastRetraceTick < RetraceHoldMs,
            RecentlyUsedManaward: now - _lastManawardTick < ManawardHoldMs,
            RecentlyUsedAddle: now - _lastAddleTick < AddleHoldMs,
            RecentlyUsedAmplifier: now - _lastAmplifierTick < AmplifierHoldMs,
            SmartAoe: smartAoe,
            Fire3: ProbeSkill(manager, level, BlmActionIds.Fire3, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Fire4: ProbeSkill(manager, level, BlmActionIds.Fire4, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Blizzard3: ProbeSkill(manager, level, BlmActionIds.Blizzard3, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Blizzard4: ProbeSkill(manager, level, BlmActionIds.Blizzard4, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Despair: ProbeSkill(manager, level, BlmActionIds.Despair, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            FlareStar: ProbeSkill(manager, level, BlmActionIds.FlareStar, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Paradox: paradoxMorphed ? ProbeSkill(manager, level, BlmActionIds.Fire1, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining) : default,
            Xenoglossy: ProbeSkill(manager, level, BlmActionIds.Xenoglossy, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Foul: ProbeSkill(manager, level, BlmActionIds.Foul, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            ThunderSingle: ProbeSkill(manager, level, BlmActionIds.Thunder1, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            ThunderAoe: ProbeSkill(manager, level, BlmActionIds.Thunder2, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            HighFire2: ProbeSkill(manager, level, BlmActionIds.Fire2, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            HighBlizzard2: ProbeSkill(manager, level, BlmActionIds.Blizzard2, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Freeze: ProbeSkill(manager, level, BlmActionIds.Freeze, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Flare: ProbeSkill(manager, level, BlmActionIds.Flare, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            UmbralSoul: ProbeSkill(manager, level, BlmActionIds.UmbralSoul, nativePlayer, nativeTarget, playerId, isOgcd: false, targetsSelf: true, gcdRemaining),
            Scathe: ProbeSkill(manager, level, BlmActionIds.Scathe, nativePlayer, nativeTarget, targetId, isOgcd: false, targetsSelf: false, gcdRemaining),
            Transpose: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Transpose, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Manafont: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Manafont, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Amplifier: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Amplifier, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            LeyLines: (abilitiesProhibited || yAxisOffsetActive) ? default : ProbeSkill(manager, level, BlmActionIds.LeyLines, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Retrace: (abilitiesProhibited || yAxisOffsetActive) ? default : ProbeSkill(manager, level, BlmActionIds.Retrace, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Triplecast: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Triplecast, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Swiftcast: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Swiftcast, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Manaward: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Manaward, nativePlayer, nativeTarget, playerId, isOgcd: true, targetsSelf: true, gcdRemaining),
            Addle: abilitiesProhibited ? default : ProbeSkill(manager, level, BlmActionIds.Addle, nativePlayer, nativeTarget, targetId, isOgcd: true, targetsSelf: false, gcdRemaining));

        if (abilitiesProhibited && inCombat && canWeaveOgcd)
            AbilityBanSkips++;

        var decision = DeepDungeonBlackMagePolicy.Decide(input);
        if (decision.ActionId == 0)
        {
            Status = decision.Reason;
            return;
        }

        DispatchDecision(manager, decision, playerId, targetId, nativePlayer, nativeTarget, now, abilitiesProhibited);
    }

    private void DispatchDecision(
        ActionManager* manager,
        in BlackMageRotationDecision decision,
        ulong playerId,
        ulong targetId,
        GameObject* nativePlayer,
        GameObject* nativeTarget,
        long now,
        bool abilitiesProhibited)
    {
        uint adjustedId = manager->GetAdjustedActionId(decision.ActionId);
        if (adjustedId == 0)
            adjustedId = decision.ActionId;

        ulong useTargetId = decision.TargetsSelf ? playerId : targetId;
        if (!decision.TargetsSelf)
        {
            if (nativeTarget == null ||
                !ActionManager.CanUseActionOnTarget(adjustedId, nativeTarget) ||
                ActionManager.GetActionInRangeOrLoS(adjustedId, nativePlayer, nativeTarget) is not (0 or 565))
            {
                Status = $"目標不符合 {SkillName(adjustedId)} 施放條件";
                return;
            }
        }

        bool dispatched = manager->UseAction(
            GameActionType.Action,
            adjustedId,
            useTargetId,
            0,
            ActionManager.UseActionMode.None,
            0,
            null);

        if (!dispatched)
        {
            Status = $"{SkillName(adjustedId)} 未被接受";
            return;
        }

        _lastDispatchTick = now;
        LastDispatchedActionId = adjustedId;
        TotalDispatches++;
        if (decision.IsOgcd) OgcdDispatches++;
        else
        {
            GcdDispatches++;
            if (abilitiesProhibited)
                AbilityBanSpellDispatches++;
        }

        if (decision.ActionId == BlmActionIds.Manafont) _lastManafontTick = now;
        else if (decision.ActionId == BlmActionIds.Transpose) _lastTransposeTick = now;
        else if (decision.ActionId == BlmActionIds.Triplecast) _lastTriplecastTick = now;
        else if (decision.ActionId == BlmActionIds.Swiftcast) _lastSwiftcastTick = now;
        else if (decision.ActionId == BlmActionIds.LeyLines) { _lastLeyLinesTick = now; LeyLinesDispatches++; }
        else if (decision.ActionId == BlmActionIds.Retrace) { _lastRetraceTick = now; RetraceDispatches++; }
        else if (decision.ActionId == BlmActionIds.Manaward) { _lastManawardTick = now; ManawardDispatches++; }
        else if (decision.ActionId == BlmActionIds.Addle) _lastAddleTick = now;
        else if (decision.ActionId == BlmActionIds.Amplifier) _lastAmplifierTick = now;

        string name = SkillName(adjustedId);
        LastActionSummary = $"{name} ({decision.Reason})";
        Status = abilitiesProhibited
            ? $"能力封印中 · {name}"
            : $"運行中 · {name}";
    }

    private BlmSmartAoeEvaluation EvaluateSmartAoe(IBattleChara primaryTarget, uint dungeonId, int floor)
    {
        _enemyBuffer.Clear();
        ulong primaryId = primaryTarget.GameObjectId;

        foreach (var obj in _objects)
        {
            if (obj is not IBattleNpc { IsTargetable: true, IsDead: false, CurrentHp: > 0, Address: not 0 } npc ||
                (BattleNpcSubKind)npc.SubKind != BattleNpcSubKind.Combatant)
            {
                continue;
            }

            bool isPrimary = npc.GameObjectId == primaryId;
            var native = (Character*)npc.Address;
            bool enemyInCombat = native != null && native->InCombat;
            bool isDread = dungeonId == DeepDungeonBlmSmartAoePolicy.EurekaOrthosDungeonId &&
                MobPullPolicy.IsOrthosDreadBeast(dungeonId, npc.NameId);
            _enemyBuffer.Add(new BlmSmartAoeEnemy(
                npc.GameObjectId,
                npc.Position,
                npc.HitboxRadius,
                enemyInCombat,
                isPrimary,
                isDread));
        }

        return DeepDungeonBlmSmartAoePolicy.Evaluate(
            _configuration.BlackMageSmartAoeMode,
            primaryTarget.Position,
            _configuration.BlackMageSmartAoeBuffer,
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_enemyBuffer),
            dungeonId,
            floor);
    }

    private BlmSkillState ProbeSkill(
        ActionManager* manager,
        byte playerLevel,
        uint baseActionId,
        GameObject* nativePlayer,
        GameObject* nativeTarget,
        ulong targetId,
        bool isOgcd,
        bool targetsSelf,
        float gcdRemaining)
    {
        uint adjustedId = manager->GetAdjustedActionId(baseActionId);
        if (adjustedId == 0)
            return default;

        var row = _data.GetExcelSheet<ActionRow>()?.GetRowOrDefault(adjustedId);
        if (row == null || row.Value.ClassJobLevel > playerLevel)
            return default;

        uint statusIgnoreRecast = manager->GetActionStatus(
            GameActionType.Action, adjustedId, targetId, checkRecastActive: false, checkCastingActive: true);

        ushort maxCharges = Math.Max(ActionManager.GetMaxCharges(adjustedId, playerLevel), (ushort)1);
        ushort fullCharges = Math.Max(ActionManager.GetMaxCharges(adjustedId, 100u), (ushort)1);
        int singleMs = ActionManager.GetAdjustedRecastTime(GameActionType.Action, adjustedId, true);
        float singleCharge = singleMs > 0 ? singleMs / 1000f : 0f;

        int recastGroup = manager->GetRecastGroup((int)GameActionType.Action, adjustedId);
        RecastDetail* detail = recastGroup >= 0 && recastGroup != GlobalRecastGroup
            ? manager->GetRecastGroupDetail(recastGroup)
            : null;

        float charges;
        float cooldownToNext;
        float cooldownToFull;

        if (detail == null || !detail->IsActive || singleCharge <= 0.01f)
        {
            charges = maxCharges;
            cooldownToNext = 0f;
            cooldownToFull = 0f;
        }
        else
        {
            ushort curIntCharges;
            if (fullCharges > 1 && maxCharges == 1)
                curIntCharges = detail->Elapsed >= singleCharge ? (ushort)1 : (ushort)0;
            else
                curIntCharges = (ushort)Math.Clamp((int)manager->GetCurrentCharges(adjustedId), 0, maxCharges);

            if (curIntCharges >= maxCharges)
            {
                charges = maxCharges;
                cooldownToNext = 0f;
                cooldownToFull = 0f;
            }
            else
            {
                float elapsedInCurrent = detail->Elapsed % singleCharge;
                cooldownToNext = Math.Max(0f, singleCharge - elapsedInCurrent);
                charges = Math.Min(maxCharges, curIntCharges + elapsedInCurrent / singleCharge);
                cooldownToFull = Math.Max(0f, (maxCharges - curIntCharges - 1) * singleCharge + cooldownToNext);
            }
        }

        float cooldownRemaining = charges >= 1f ? 0f : cooldownToNext;

        bool readyNow;
        if (isOgcd)
        {
            readyNow = statusIgnoreRecast == 0 &&
                charges >= 1f &&
                manager->GetActionStatus(GameActionType.Action, adjustedId, targetId, checkRecastActive: true, checkCastingActive: true) == 0;
        }
        else
        {
            bool ownRecastReady = charges >= 1f || cooldownToNext <= Math.Max(gcdRemaining, DeepDungeonBlackMagePolicy.GcdQueueWindowSeconds);
            readyNow = statusIgnoreRecast == 0 && ownRecastReady;
        }

        if (readyNow && !targetsSelf)
        {
            if (nativeTarget == null ||
                !ActionManager.CanUseActionOnTarget(adjustedId, nativeTarget) ||
                ActionManager.GetActionInRangeOrLoS(adjustedId, nativePlayer, nativeTarget) is not (0 or 565))
            {
                readyNow = false;
            }
        }

        return new BlmSkillState(
            Unlocked: true,
            ReadyForUse: readyNow,
            CooldownRemaining: cooldownRemaining,
            CooldownToFull: cooldownToFull,
            Charges: charges,
            MaxCharges: maxCharges);
    }

    private void EnsureExternalAcrDisabledIfConfigured(long now)
    {
        if (!_configuration.BlackMageAutoDisableExternalAcr || _externalAcrDisabledForSession || now < _nextExternalDisableAttemptTick)
            return;

        bool anyFailed = false;
        try
        {
            if (_commands.Commands.ContainsKey("/rsr"))
            {
                if (_commands.ProcessCommand("/rsr off"))
                    _log.Info("[BuiltInBLM] 已自動送出 /rsr off 以避免與內建黑魔循環衝突。");
                else
                    anyFailed = true;
            }
            if (_commands.Commands.ContainsKey("/aestop"))
            {
                if (_commands.ProcessCommand("/aestop"))
                    _log.Info("[BuiltInBLM] 已自動送出 /aestop 以避免與內建黑魔循環衝突。");
                else
                    anyFailed = true;
            }
        }
        catch (Exception ex)
        {
            anyFailed = true;
            _log.Warning(ex, "[BuiltInBLM] 關閉外部輸出插件失敗。");
        }

        if (anyFailed)
            _nextExternalDisableAttemptTick = now + ExternalAcrDisableRetryMs;
        else
            _externalAcrDisabledForSession = true;
    }

    private string SkillName(uint actionId) =>
        _data.GetExcelSheet<ActionRow>()?.GetRowOrDefault(actionId)?.Name.ToString() is { Length: > 0 } name
            ? name
            : $"技能 #{actionId}";

    private static readonly string[] SmartAoeModeLabels =
    [
        "按深宮推薦預設（正統優雷卡智能 AOE／整十與 99 層完整循環；朝聖無限制 AOE）",
        "全程智能 AOE（所有樓層均檢測未進戰怪）",
        "純單體（強制禁用全部 AOE 技能）",
        "無限制 AOE（全深宮無限制，僅避開 EO 未入戰稀有強敵）"
    ];

    public void Draw()
    {
        ImGui.TextColored(new Vector4(0.45f, 0.85f, 0.6f, 1f), "適用深宮：正統優雷卡、朝聖交錯路");
        ImGui.Spacing();

        bool enabled = _configuration.BuiltInBlackMageRotationEnabled;
        bool changed = ImGui.Checkbox("啟用內建深宮黑魔循環##blmEnabled", ref enabled);

        int mode = (int)_configuration.BlackMageSmartAoeMode;
        if (mode < 0 || mode >= SmartAoeModeLabels.Length) mode = 0;
        ImGui.SetNextItemWidth(MathF.Max(360f, ImGui.GetContentRegionAvail().X - 96f));
        if (ImGui.Combo("AOE 策略##blmAoe", ref mode, SmartAoeModeLabels, SmartAoeModeLabels.Length))
        {
            _configuration.BlackMageSmartAoeMode = (BlmSmartAoeMode)mode;
            changed = true;
        }

        float buffer = _configuration.BlackMageSmartAoeBuffer;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.SliderFloat("智能 AOE 安全緩衝距離 (m)##blmBuf", ref buffer, 0.5f, 5.0f, "%.1f m"))
        {
            _configuration.BlackMageSmartAoeBuffer = float.IsFinite(buffer) ? Math.Clamp(buffer, 0.5f, 5.0f) : 2.0f;
            changed = true;
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("檢測目標周圍未進戰怪物時額外預留的安全半徑（默認 2.0m），防止巡邏怪走入 5m 圓形 AOE 範圍誤引。");

        bool autoDisableExt = _configuration.BlackMageAutoDisableExternalAcr;
        if (ImGui.Checkbox("啟動時自動停用外部輸出插件（/rsr off、/aestop）##blmExt", ref autoDisableExt))
        {
            _configuration.BlackMageAutoDisableExternalAcr = autoDisableExt;
            _externalAcrDisabledForSession = false;
            changed = true;
        }

        bool outsideFsd = _configuration.BlackMageActiveOutsideFsdInDeepDungeon;
        if (ImGui.Checkbox("深宮手動遊玩時也啟用（不限 FSD 運行中）##blmManual", ref outsideFsd))
        {
            _configuration.BlackMageActiveOutsideFsdInDeepDungeon = outsideFsd;
            changed = true;
        }

        if (changed)
        {
            _configuration.BuiltInBlackMageRotationEnabled = enabled;
            _configuration.SavePluginConfig();
        }
    }

    public void Dispose()
    {
        _disposed = true;
    }
}
