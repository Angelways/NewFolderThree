using System.Numerics;

namespace DeepDungeon.Fsd.Core;

public enum BlmSmartAoeMode
{
    DungeonRecommended = 0,
    SmartAlways = 1,
    SingleTargetOnly = 2,
    AlwaysAllow = 3,
}

public static class BlmActionIds
{
    public const uint BlackMageJobId = 25;

    // Spells (GCD)
    public const uint Fire1 = 141;          // Morphs to Paradox (25797) when Paradox crystal active
    public const uint Blizzard1 = 142;      // Morphs to Paradox (25797) when Paradox crystal active
    public const uint Thunder1 = 144;       // Auto-upgrades: Thunder3 (153) Lv45+, HighThunder (36986) Lv92+
    public const uint Fire2 = 147;          // Auto-upgrades: HighFire2 (25794) Lv82+
    public const uint Fire3 = 152;          // Lv35: grants AF3; instant + 0 MP with Firestarter (165)
    public const uint Thunder3 = 153;       // Lv45
    public const uint Blizzard3 = 154;      // Lv35: grants UI3; half cast in AF3
    public const uint Scathe = 156;         // Lv15: instant 800 MP movement fallback
    public const uint Freeze = 159;         // Lv40: 5m Circle AoE in UI, grants 3 Umbral Hearts + MP
    public const uint Flare = 162;          // Lv50: 5m Circle AoE in AF, +3 Astral Soul Lv100
    public const uint Blizzard4 = 3576;     // Lv58: grants 3 Umbral Hearts + full MP in UI3
    public const uint Fire4 = 3577;         // Lv60: 2.0s cast, 800 MP (UH) / 1600 MP, +1 Astral Soul Lv100
    public const uint Thunder4 = 7420;      // Lv64: 5m Circle AoE DoT
    public const uint Foul = 7422;          // Lv70: instant Lv80+, 5m Circle AoE, 1 Polyglot
    public const uint Thunder2 = 7447;      // Auto-upgrades: Thunder4 (7420) Lv64+, HighThunder2 (36987) Lv92+
    public const uint Despair = 16505;      // Lv72: consumes remaining MP (min 800), instant Lv100
    public const uint UmbralSoul = 16506;   // Lv35: instant Spell in UI; OOC grants UI3 + 3 UH + 10000 MP
    public const uint Xenoglossy = 16507;   // Lv80: instant, 890p single-target, 1 Polyglot
    public const uint Blizzard2 = 25793;    // Auto-upgrades: HighBlizzard2 (25795) Lv82+
    public const uint HighFire2 = 25794;    // Lv82: 5m Circle AoE, grants AF3
    public const uint HighBlizzard2 = 25795;// Lv82: 5m Circle AoE, grants UI3
    public const uint Paradox = 25797;      // Lv90: instant, 540p, 0 MP in UI, 1600 MP + Firestarter in AF
    public const uint HighThunder = 36986;  // Lv92: instant single-target DoT (requires Thunderhead 3870)
    public const uint HighThunder2 = 36987; // Lv92: instant 5m Circle AoE DoT (requires Thunderhead 3870)
    public const uint FlareStar = 36989;    // Lv100: 0 MP, 5m Circle AoE, requires 6 Astral Soul

    // Abilities (oGCD)
    public const uint Transpose = 149;      // Lv4: 5s CD, AF <-> UI1
    public const uint Manaward = 157;       // Lv30: 120s CD, 30% MaxHP shield (20s)
    public const uint Manafont = 158;       // Lv30 (100s CD Lv84+): in AF -> full MP + AF3 + 3 UH + Paradox + Thunderhead
    public const uint LeyLines = 3573;      // Lv52 (2 charges Lv98+): 120s CD, +15% haste (20s)
    public const uint Triplecast = 7421;    // Lv66: 60s CD, 2 charges, next 3 spells instant
    public const uint Addle = 7560;         // Lv8: 90s CD, -10% magic / -5% physical damage (15s)
    public const uint Swiftcast = 7561;     // Lv18: 60s CD, next spell instant
    public const uint Amplifier = 25796;    // Lv86: 120s CD, +1 Polyglot in AF/UI
    public const uint Retrace = 36988;      // Lv96: 40s CD, relocates active Ley Lines to player
}

public static class BlmStatusIds
{
    // Self buffs
    public const uint Firestarter = 165;        // Next Fire3 instant + 0 MP (permanent)
    public const uint Swiftcast = 167;          // Next spell instant
    public const uint Manaward = 168;           // 30% MaxHP shield
    public const uint LeyLines = 737;           // Ley Lines active on ground
    public const uint CircleOfPower = 738;      // Standing inside Ley Lines (+15% haste)
    public const uint Triplecast = 1211;        // Next 3 spells instant
    public const uint Thunderhead = 3870;       // Can cast Thunder spells (permanent)

    // Target debuffs
    public const uint Thunder3Dot = 163;
    public const uint Thunder4Dot = 1210;
    public const uint Addle = 1203;
    public const uint HighThunderDot = 3871;
    public const uint HighThunder2Dot = 3872;

    // Deep Dungeon / Combat restrictions
    public const uint AbilityProhibitionGeneral = 5;
    public const uint AbilityProhibitionDeepDungeon = 1092;
    public const uint AbilityProhibitionExtended = 4210;

    public const uint SilenceGeneral = 7;
    public const uint SilenceDeepDungeon = 1060;
    public const uint SilenceExtended1 = 1347;
    public const uint SilenceExtended2 = 4470;

    public const uint DeepDungeonHaste = 1091;

    public static bool IsAbilityProhibited(uint statusId) =>
        statusId is AbilityProhibitionGeneral or AbilityProhibitionDeepDungeon or AbilityProhibitionExtended;

    public static bool IsSpellProhibited(uint statusId) =>
        statusId is SilenceGeneral or SilenceDeepDungeon or SilenceExtended1 or SilenceExtended2;

    public static bool IsThunderDot(uint statusId) =>
        statusId is Thunder3Dot or Thunder4Dot or HighThunderDot or HighThunder2Dot;

    public static bool IsPlayerIncapacitated(uint statusId) =>
        statusId is
            2 or      // Stun
            3 or      // Sleep
            439 or    // Toad
            441 or    // Toad
            511 or    // Frog transform
            565 or    // Transform (cannot use actions)
            610 or    // Petrification
            613 or    // Kappa
            644 or    // Chicken
            998 or    // Sasquatch transform
            999 or    // Vulture transform
            1103 or   // Kappa
            1356 or   // Kappa
            1546 or   // Otter (HoH)
            2208 or   // Cannot deal damage
            2209 or   // Cannot deal damage
            2671 or   // Frog
            3501 or   // Down for the Count
            3502;     // Owlet (EO)

    public static bool IsPyreticOrAccelBomb(uint statusId) =>
        statusId is
            639 or 960 or 1049 or 1133 or 1599 or 3522 or // Pyretic
            1072 or 1384 or 2657 or 3793 or 3802 or 4144; // Acceleration Bomb

    public static bool IsTargetInvulnerableForBlackMage(uint statusId) =>
        statusId is
            325 or 328 or 409 or 529 or 656 or 671 or 775 or 776 or
            810 or 811 or
            942 or    // Magic Vulnerability / Invulnerability (Magic Reflect / Magic Immune)
            969 or 981 or 1570 or 1697 or 1829 or 1836 or
            2287 or 2670 or 3012 or 3039 or 3255;
}

public readonly record struct BlmSmartAoeEnemy(
    ulong GameObjectId,
    Vector3 Position,
    float HitboxRadius,
    bool InCombat,
    bool IsPrimaryTarget,
    bool IsOrthosDreadBeast = false);

public readonly record struct BlmSmartAoeEvaluation(
    bool CircleAllowed,
    int EngagedInCircle,
    int UnengagedInCircle,
    int EngagedInCombatTotal);

public static class DeepDungeonBlmSmartAoePolicy
{
    public const uint EurekaOrthosDungeonId = 3;
    public const uint PilgrimsTraverseDungeonId = 4;
    public const float CircleRadius = 5.0f;
    public const float VerticalTolerance = 8.0f;
    public const float OrthosDreadSafetyMargin = 4.0f;

    public static bool IsOrthosBossFloor(uint dungeonId, int floor) =>
        dungeonId == EurekaOrthosDungeonId && floor > 0 && (floor % 10 == 0 || floor == 99);

    public static BlmSmartAoeMode ResolveEffectiveMode(BlmSmartAoeMode configuredMode, uint dungeonId, int floor) =>
        configuredMode switch
        {
            BlmSmartAoeMode.DungeonRecommended => dungeonId switch
            {
                // 正統優雷卡：整十首領層與 99 層最終 BOSS 使用完整循環；小怪層預設使用智能 AOE
                EurekaOrthosDungeonId => IsOrthosBossFloor(dungeonId, floor)
                    ? BlmSmartAoeMode.AlwaysAllow
                    : BlmSmartAoeMode.SmartAlways,
                // 朝聖交錯路：預設使用無限制 AOE
                PilgrimsTraverseDungeonId => BlmSmartAoeMode.AlwaysAllow,
                _ => PotdMachinistActionPolicy.IsRestrictedFloor(dungeonId, floor)
                    ? BlmSmartAoeMode.SmartAlways
                    : BlmSmartAoeMode.AlwaysAllow
            },
            _ => configuredMode
        };

    public static BlmSmartAoeEvaluation Evaluate(
        BlmSmartAoeMode mode,
        Vector3 targetPos,
        float safetyBuffer,
        ReadOnlySpan<BlmSmartAoeEnemy> enemies,
        uint dungeonId = 0,
        int floor = 0)
    {
        BlmSmartAoeMode effectiveMode = ResolveEffectiveMode(mode, dungeonId, floor);
        float buffer = float.IsFinite(safetyBuffer) ? Math.Clamp(safetyBuffer, 0.5f, 5.0f) : 2.0f;
        var targetXZ = new Vector2(targetPos.X, targetPos.Z);

        int engagedInCircle = 0;
        int unengagedInCircle = 0;
        int engagedTotal = 0;
        bool unengagedDreadNearTarget = false;

        foreach (var enemy in enemies)
        {
            float hitbox = Math.Max(0f, enemy.HitboxRadius);
            var enemyXZ = new Vector2(enemy.Position.X, enemy.Position.Z);

            if (enemy.InCombat || enemy.IsPrimaryTarget)
                engagedTotal++;

            if (enemy.IsPrimaryTarget)
            {
                engagedInCircle++;
                continue;
            }

            if (MathF.Abs(enemy.Position.Y - targetPos.Y) > VerticalTolerance)
                continue;

            float distFromTarget = Vector2.Distance(targetXZ, enemyXZ);
            if (enemy.InCombat)
            {
                if (distFromTarget <= CircleRadius + hitbox)
                    engagedInCircle++;
            }
            else
            {
                if (distFromTarget <= CircleRadius + hitbox + buffer)
                    unengagedInCircle++;
                if (enemy.IsOrthosDreadBeast && distFromTarget <= CircleRadius + hitbox + OrthosDreadSafetyMargin)
                    unengagedDreadNearTarget = true;
            }
        }

        if (effectiveMode == BlmSmartAoeMode.SingleTargetOnly || unengagedDreadNearTarget)
        {
            return new BlmSmartAoeEvaluation(
                CircleAllowed: false,
                EngagedInCircle: engagedInCircle,
                UnengagedInCircle: unengagedInCircle,
                EngagedInCombatTotal: engagedTotal);
        }

        if (effectiveMode == BlmSmartAoeMode.AlwaysAllow)
        {
            return new BlmSmartAoeEvaluation(
                CircleAllowed: true,
                EngagedInCircle: engagedInCircle,
                UnengagedInCircle: unengagedInCircle,
                EngagedInCombatTotal: engagedTotal);
        }

        return new BlmSmartAoeEvaluation(
            CircleAllowed: unengagedInCircle == 0,
            EngagedInCircle: engagedInCircle,
            UnengagedInCircle: unengagedInCircle,
            EngagedInCombatTotal: engagedTotal);
    }
}

public readonly record struct BlmSkillState(
    bool Unlocked,
    bool ReadyForUse,
    float CooldownRemaining,
    float CooldownToFull,
    float Charges,
    float MaxCharges);

public readonly record struct BlackMageRotationInput(
    byte PlayerLevel,
    bool InCombat,
    bool HasValidTarget,
    bool IsBossTarget,
    bool IsPreBossFloor,
    bool PassageOpen,
    bool IsMoving,
    float StandingStillSeconds,
    bool YAxisOffsetActive,
    uint PlayerCurrentHp,
    uint PlayerMaxHp,
    uint CurrentMp,
    uint TargetCurrentHp,
    uint TargetMaxHp,
    bool AbilitiesProhibited,
    bool SpellsProhibited,
    bool PlayerIncapacitated,
    bool TargetInvulnerable,
    bool ActionsBlocked,
    bool CanWeaveOgcd,
    bool CanEmergencyOgcd,
    bool CanUseGcd,
    float GcdRemaining,
    float GcdTotal,
    // Job gauge (Patch 7.2+ infinite AF/UI)
    bool InAstralFire,
    bool InUmbralIce,
    byte AstralFireStacks,
    byte UmbralIceStacks,
    byte UmbralHearts,
    byte PolyglotStacks,
    byte AstralSoulStacks,
    bool IsParadoxActive,
    int EnochianTimerMs,
    // Self / Target statuses
    bool HasFirestarter,
    bool HasThunderhead,
    bool HasTriplecast,
    bool HasSwiftcast,
    bool HasManaward,
    bool HasLeyLines,
    float LeyLinesRemaining,
    bool HasCircleOfPower,
    bool TargetHasAddle,
    float TargetThunderRemaining,
    // Short dispatch hold guards
    bool RecentlyUsedManafont,
    bool RecentlyUsedTranspose,
    bool RecentlyUsedTriplecast,
    bool RecentlyUsedSwiftcast,
    bool RecentlyUsedLeyLines,
    bool RecentlyUsedRetrace,
    bool RecentlyUsedManaward,
    bool RecentlyUsedAddle,
    bool RecentlyUsedAmplifier,
    BlmSmartAoeEvaluation SmartAoe,
    // Spells
    BlmSkillState Fire3,
    BlmSkillState Fire4,
    BlmSkillState Blizzard3,
    BlmSkillState Blizzard4,
    BlmSkillState Despair,
    BlmSkillState FlareStar,
    BlmSkillState Paradox,
    BlmSkillState Xenoglossy,
    BlmSkillState Foul,
    BlmSkillState ThunderSingle,
    BlmSkillState ThunderAoe,
    BlmSkillState HighFire2,
    BlmSkillState HighBlizzard2,
    BlmSkillState Freeze,
    BlmSkillState Flare,
    BlmSkillState UmbralSoul,
    BlmSkillState Scathe,
    // Abilities
    BlmSkillState Transpose,
    BlmSkillState Manafont,
    BlmSkillState Amplifier,
    BlmSkillState LeyLines,
    BlmSkillState Retrace,
    BlmSkillState Triplecast,
    BlmSkillState Swiftcast,
    BlmSkillState Manaward,
    BlmSkillState Addle);

public readonly record struct BlackMageRotationDecision(
    uint ActionId,
    bool IsOgcd,
    bool TargetsSelf,
    string Reason)
{
    public static BlackMageRotationDecision None(string reason) => new(0, false, false, reason);
}

public static class DeepDungeonBlackMagePolicy
{
    public const float GcdQueueWindowSeconds = 0.45f;
    public const float OgcdWeaveMinGcdRemaining = 0.35f;
    public const float FastOgcdWeaveMinGcdRemaining = 0.30f;
    public const float EmergencyManawardHpRatio = 0.55f;
    public const float ProactiveManawardHpRatio = 0.82f;
    public const float BossManawardHpRatio = 0.92f;
    public const float RetraceMinRemainingSeconds = 3.5f;
    public const float RetraceMinStandingSeconds = 0.55f;
    public const float LeyLinesMinStandingSeconds = 0.60f;

    public static BlackMageRotationDecision Decide(in BlackMageRotationInput s)
    {
        if (s.ActionsBlocked)
            return BlackMageRotationDecision.None("機制禁止行動");
        if (s.PlayerIncapacitated)
            return BlackMageRotationDecision.None("角色受限/變身");

        // Out-of-combat downtime preparation (no combatant target yet): keep UI3 + 3 UH + 10000 MP ready.
        if (!s.InCombat && !s.HasValidTarget)
            return SelectOutOfCombatPrep(s);

        if (!s.HasValidTarget)
            return BlackMageRotationDecision.None("等待目標");
        if (s.TargetInvulnerable)
            return BlackMageRotationDecision.None("目標無敵/魔法無效");

        byte maxPolyglot = s.PlayerLevel >= 98 ? (byte)3 : (byte)2;
        float playerHpRatio = s.PlayerMaxHp > 0 ? (float)s.PlayerCurrentHp / s.PlayerMaxHp : 1f;
        float targetHpRatio = s.TargetMaxHp > 0 ? (float)s.TargetCurrentHp / s.TargetMaxHp : 1f;

        // 0. Emergency Manaward (<= 55% HP): bypass normal weave delay so we survive heavy bursts.
        if (s.InCombat && !s.AbilitiesProhibited && (s.CanWeaveOgcd || s.CanEmergencyOgcd) &&
            playerHpRatio <= EmergencyManawardHpRatio &&
            !s.HasManaward && !s.RecentlyUsedManaward && s.Manaward.ReadyForUse)
        {
            return new(BlmActionIds.Manaward, true, true, "危急魔罩護盾");
        }

        // 0.5. Moving without any preferred instant spell (including pre-pull walk-in!):
        // pop Triplecast / Swiftcast BEFORE falling back to weak 100p Scathe.
        bool hasInstantCastBuff = s.HasTriplecast || s.HasSwiftcast ||
            s.RecentlyUsedTriplecast || s.RecentlyUsedSwiftcast;
        if (!s.AbilitiesProhibited && s.IsMoving && !hasInstantCastBuff &&
            (s.CanWeaveOgcd || (s.CanUseGcd && s.GcdRemaining <= 0.05f)) &&
            !HasPreferredInstantSpell(s, targetHpRatio))
        {
            if (s.Triplecast.ReadyForUse)
                return new(BlmActionIds.Triplecast, true, true, "移動三連詠唱");
            if (s.Swiftcast.ReadyForUse)
                return new(BlmActionIds.Swiftcast, true, true, "移動即刻詠唱");
        }

        // 1. oGCD Weave Window (STRICTLY skipped during Ability Prohibition!)
        if (s.InCombat && !s.AbilitiesProhibited && s.CanWeaveOgcd)
        {
            var ogcd = SelectOgcd(s, maxPolyglot, playerHpRatio, targetHpRatio);
            if (ogcd.ActionId != 0)
                return ogcd;
        }

        // 2. Spell (GCD) Window (works 100% independently even under Ability Prohibition!)
        if (!s.SpellsProhibited && s.CanUseGcd)
        {
            var gcd = SelectSpell(s, maxPolyglot, targetHpRatio);
            if (gcd.ActionId != 0)
                return gcd;
        }

        if (s.AbilitiesProhibited && s.SpellsProhibited)
            return BlackMageRotationDecision.None("能力與魔法皆被封印");

        return BlackMageRotationDecision.None(
            s.AbilitiesProhibited ? "能力封印（僅執行魔法循環）" : "等待下次技能窗口");
    }

    private static BlackMageRotationDecision SelectOutOfCombatPrep(in BlackMageRotationInput s)
    {
        // In Umbral Ice: one Umbral Soul OOC grants UI3 + 3 Umbral Hearts + 10000 MP (Spell, works even under Ability Ban!).
        if (s.InUmbralIce && !s.SpellsProhibited && s.CanUseGcd &&
            (s.UmbralIceStacks < 3 || s.UmbralHearts < 3 || s.CurrentMp < 10000) &&
            s.UmbralSoul.ReadyForUse)
        {
            return new(BlmActionIds.UmbralSoul, false, true, "脫戰靈極魂滿藍滿冰針");
        }

        // In Astral Fire with depleted MP OOC: Transpose -> Umbral Soul next GCD to walk into next mob at 100% MP + 3 UH.
        if (s.InAstralFire && !s.AbilitiesProhibited && !s.RecentlyUsedTranspose &&
            (s.CanWeaveOgcd || s.CanUseGcd) &&
            s.CurrentMp < 4800 && s.AstralSoulStacks < 6 &&
            s.Transpose.ReadyForUse)
        {
            return new(BlmActionIds.Transpose, true, true, "脫戰星靈移位轉冰回藍");
        }

        return BlackMageRotationDecision.None("脫戰待機");
    }

    private static BlackMageRotationDecision SelectOgcd(
        in BlackMageRotationInput s,
        byte maxPolyglot,
        float playerHpRatio,
        float targetHpRatio)
    {
        bool targetHealthy = s.IsBossTarget ||
            (targetHpRatio >= 0.35f && s.TargetCurrentHp >= s.PlayerMaxHp * 0.40f);
        bool saveLongCdForBoss = s.IsPreBossFloor && !s.IsBossTarget && (s.PassageOpen || targetHpRatio <= 0.65f);
        bool isAoe3 = s.SmartAoe.CircleAllowed && s.SmartAoe.EngagedInCircle >= 3;

        // 1. Proactive Manaward (30% MaxHP shield)
        bool wantManaward = playerHpRatio <= ProactiveManawardHpRatio ||
            (s.IsBossTarget && playerHpRatio <= BossManawardHpRatio) ||
            s.SmartAoe.EngagedInCombatTotal >= 2;
        if (wantManaward && !s.HasManaward && !s.RecentlyUsedManaward && s.Manaward.ReadyForUse)
            return new(BlmActionIds.Manaward, true, true, "魔罩減傷護盾");

        // 2. Addle (-10% magic / -5% physical) on Boss or when taking damage
        bool wantAddle = s.IsBossTarget || playerHpRatio <= 0.85f || s.SmartAoe.EngagedInCombatTotal >= 2;
        if (wantAddle && !s.TargetHasAddle && !s.RecentlyUsedAddle && s.Addle.ReadyForUse)
            return new(BlmActionIds.Addle, true, false, "昏亂減傷");

        // 3. Manafont (in AF after emptying MP & spending 6-stack Flare Star -> instant full AF3 + 3 UH + Paradox + Thunderhead!)
        if (!saveLongCdForBoss && s.InAstralFire && s.CurrentMp < 800 && s.AstralSoulStacks < 6 &&
            !s.RecentlyUsedManafont && s.Manafont.ReadyForUse && targetHealthy)
        {
            return new(BlmActionIds.Manafont, true, true, "魔泉滿藍爆發");
        }

        // 4. Transpose UI3 -> AF1 when full MP + 3 UH + Paradox already spent + (Firestarter ready OR 3+ AoE Flare)
        if (s.InUmbralIce && s.UmbralIceStacks >= 3 && s.UmbralHearts >= 3 && s.CurrentMp >= 9200 &&
            !s.IsParadoxActive && !s.RecentlyUsedTranspose && s.Transpose.ReadyForUse &&
            (s.HasFirestarter || isAoe3))
        {
            return new(BlmActionIds.Transpose, true, true, s.HasFirestarter ? "移位接瞬發火苗爆炎" : "移位轉火核爆");
        }

        // 5. Amplifier (+1 Polyglot without overcapping)
        bool nearPolyglotCap = s.PolyglotStacks >= maxPolyglot ||
            (s.PolyglotStacks == maxPolyglot - 1 && s.EnochianTimerMs is > 0 and <= 3500);
        if (!saveLongCdForBoss && (s.InAstralFire || s.InUmbralIce) && !nearPolyglotCap &&
            !s.RecentlyUsedAmplifier && s.Amplifier.ReadyForUse)
        {
            return new(BlmActionIds.Amplifier, true, true, "詳述補充通曉");
        }

        // 6. Retrace (Lv96+): relocate active Ley Lines when outside Circle of Power, standing still, AND Y-offset is OFF!
        if (!s.YAxisOffsetActive &&
            s.HasLeyLines && s.LeyLinesRemaining >= RetraceMinRemainingSeconds &&
            !s.HasCircleOfPower &&
            !s.IsMoving && s.StandingStillSeconds >= RetraceMinStandingSeconds &&
            !s.RecentlyUsedLeyLines && !s.RecentlyUsedRetrace &&
            s.Retrace.ReadyForUse)
        {
            return new(BlmActionIds.Retrace, true, true, "魔紋重置歸位");
        }

        // 7. Ley Lines: ONLY when Y-axis offset is OFF and standing still on a healthy target (or near 2-charge cap)
        bool leyLinesWorthwhile = s.IsBossTarget ||
            (targetHpRatio >= 0.40f && s.TargetCurrentHp >= s.PlayerMaxHp * 0.45f) ||
            (s.LeyLines.MaxCharges >= 2f && s.LeyLines.Charges >= 1.85f && targetHpRatio >= 0.25f);
        if (!saveLongCdForBoss && !s.YAxisOffsetActive &&
            !s.HasLeyLines &&
            !s.IsMoving && s.StandingStillSeconds >= LeyLinesMinStandingSeconds &&
            !s.RecentlyUsedLeyLines && s.LeyLines.ReadyForUse && leyLinesWorthwhile)
        {
            return new(BlmActionIds.LeyLines, true, true, "黑魔紋加速");
        }

        // 8. Triplecast & Swiftcast (for mobility OR AF3 burst acceleration)
        bool hasInstantCastBuff = s.HasTriplecast || s.HasSwiftcast || s.RecentlyUsedTriplecast || s.RecentlyUsedSwiftcast;
        if (!hasInstantCastBuff)
        {
            bool hasFreeInstantSpell = HasPreferredInstantSpell(s, targetHpRatio);
            if (s.IsMoving && !hasFreeInstantSpell)
            {
                if (s.Triplecast.ReadyForUse)
                    return new(BlmActionIds.Triplecast, true, true, "移動三連詠唱");
                if (s.Swiftcast.ReadyForUse)
                    return new(BlmActionIds.Swiftcast, true, true, "移動即刻詠唱");
            }

            // Offensive Triplecast in AF3: on Bosses keep 1 charge reserved for AoE dodges (spend offensively >= 1.75 charges)
            // so we avoid 100p Scathe during mechanics; on mob floors spend freely for fast kills.
            bool tripleNearCap = s.Triplecast.MaxCharges >= 2f && s.Triplecast.Charges >= 1.75f;
            bool allowOffensiveTriple = s.IsBossTarget
                ? (tripleNearCap || s.Triplecast.MaxCharges < 2f)
                : (targetHealthy || tripleNearCap);
            if (!saveLongCdForBoss && s.InAstralFire && s.AstralFireStacks == 3 &&
                (s.CurrentMp >= 3200 || s.AstralSoulStacks >= 6) &&
                allowOffensiveTriple &&
                s.Triplecast.ReadyForUse)
            {
                return new(BlmActionIds.Triplecast, true, true, "火階段三連爆發");
            }

            // Offensive Swiftcast for hardcast high-value spells: on Bosses keep Swiftcast for movement
            // if Triplecast has no charge left, so long mechanic dodges don't stall AF3.
            bool bossHasMobilityBackup = !s.IsBossTarget || s.Triplecast.ReadyForUse;
            bool wantOffensiveSwift = s.InAstralFire &&
                ((s.AstralSoulStacks >= 6 && s.SmartAoe.CircleAllowed && s.FlareStar.ReadyForUse) ||
                 (isAoe3 && s.CurrentMp >= 800) ||
                 (s.PlayerLevel < 100 && s.UmbralHearts == 0 && s.CurrentMp >= 800 && s.CurrentMp < 2400) ||
                 (s.CurrentMp < 800 && !s.Manafont.ReadyForUse && bossHasMobilityBackup));
            if (!saveLongCdForBoss && wantOffensiveSwift && (s.IsBossTarget || targetHpRatio >= 0.30f) &&
                s.Swiftcast.ReadyForUse)
            {
                return new(BlmActionIds.Swiftcast, true, true, "即刻瞬發強法術");
            }
        }

        return BlackMageRotationDecision.None("無可用能力技");
    }

    private static BlackMageRotationDecision SelectSpell(
        in BlackMageRotationInput s,
        byte maxPolyglot,
        float targetHpRatio)
    {
        // Brief hold after Manafont / Transpose so server updates MP/element before committing next spell.
        if (s.RecentlyUsedManafont && s.CurrentMp < 800)
            return BlackMageRotationDecision.None("等待魔泉回藍生效");
        if (s.RecentlyUsedTranspose)
            return BlackMageRotationDecision.None("等待星靈移位生效");

        bool canHardcast = !s.IsMoving || s.HasTriplecast || s.HasSwiftcast ||
            s.RecentlyUsedTriplecast || s.RecentlyUsedSwiftcast;
        bool isAoe2 = s.SmartAoe.CircleAllowed && s.SmartAoe.EngagedInCircle >= 2;
        bool isAoe3 = s.SmartAoe.CircleAllowed && s.SmartAoe.EngagedInCircle >= 3;

        // Moving without Triplecast/Swiftcast -> pick best instant spell (never stall GCD!)
        if (!canHardcast)
            return SelectMovementInstantSpell(s, isAoe2, targetHpRatio);

        // 1. Neutral (neither Astral Fire nor Umbral Ice)
        if (!s.InAstralFire && !s.InUmbralIce)
        {
            if (isAoe3 && s.CurrentMp >= 1500 && s.HighFire2.ReadyForUse)
                return new(BlmActionIds.Fire2, false, false, $"起手高烈炎（{s.SmartAoe.EngagedInCircle}目標）");
            if ((s.HasFirestarter || s.CurrentMp >= 6000) && s.Fire3.ReadyForUse)
                return new(BlmActionIds.Fire3, false, false, s.HasFirestarter ? "瞬發火苗爆炎起手" : "爆炎進火起手");
            if (s.Blizzard3.ReadyForUse)
                return new(BlmActionIds.Blizzard3, false, false, "低藍冰封起手");
            return new(BlmActionIds.Fire1, false, false, "火炎起手");
        }

        // 2. Umbral Ice Phase
        if (s.InUmbralIce)
            return SelectUmbralIceSpell(s, maxPolyglot, isAoe2, isAoe3, targetHpRatio);

        // 3. Astral Fire Phase
        return SelectAstralFireSpell(s, maxPolyglot, isAoe2, isAoe3, targetHpRatio);
    }

    private static BlackMageRotationDecision SelectUmbralIceSpell(
        in BlackMageRotationInput s,
        byte maxPolyglot,
        bool isAoe2,
        bool isAoe3,
        float targetHpRatio)
    {
        // Prevent Polyglot overcap
        if (s.PolyglotStacks >= maxPolyglot && s.EnochianTimerMs is > 0 and <= 5000)
        {
            var poly = PickPolyglotSpell(s, isAoe2, "防通曉溢出");
            if (poly.ActionId != 0)
                return poly;
        }

        // Ensure UI3 before Blizzard IV / Freeze if MP is not yet full (UI1 only restores 2500 MP vs UI3 10000 MP!)
        if (s.UmbralIceStacks < 3 && (s.CurrentMp < 8000 || s.UmbralHearts < 3))
        {
            if (isAoe3 && s.HighBlizzard2.ReadyForUse)
                return new(BlmActionIds.Blizzard2, false, false, $"高冰凍進滿冰（{s.SmartAoe.EngagedInCircle}目標）");
            if (s.Blizzard3.ReadyForUse)
                return new(BlmActionIds.Blizzard3, false, false, "冰封補滿靈極冰");
        }

        // Refill MP + 3 Umbral Hearts
        if (s.UmbralHearts < 3 || s.CurrentMp < 9200)
        {
            if (isAoe3 && s.Freeze.ReadyForUse)
                return new(BlmActionIds.Freeze, false, false, $"玄冰回藍補冰針（{s.SmartAoe.EngagedInCircle}目標）");
            if (s.Blizzard4.ReadyForUse)
                return new(BlmActionIds.Blizzard4, false, false, "冰澈回藍補冰針");
            if (s.UmbralSoul.ReadyForUse)
                return new(BlmActionIds.UmbralSoul, false, true, "靈極魂回藍");
        }

        // Spend free instant Ice Paradox (0 MP, 540p, opens weave slot for Transpose/Amplifier/LeyLines!)
        if (s.IsParadoxActive && s.Paradox.ReadyForUse)
            return new(BlmActionIds.Fire1, false, false, "冰階段瞬發悖論");

        // Refresh Thunder if missing / low while in Ice
        if (s.HasThunderhead && s.TargetThunderRemaining <= 6.0f &&
            (s.IsBossTarget || targetHpRatio >= 0.25f))
        {
            var thunder = PickThunderSpell(s, isAoe2, "冰階段補雷");
            if (thunder.ActionId != 0)
                return thunder;
        }

        // Transition UI3 -> AF3
        if (isAoe3 && s.HighFire2.ReadyForUse)
            return new(BlmActionIds.Fire2, false, false, $"高烈炎轉火（{s.SmartAoe.EngagedInCircle}目標）");
        if (s.Fire3.ReadyForUse)
            return new(BlmActionIds.Fire3, false, false, s.HasFirestarter ? "瞬發火苗爆炎轉火" : "爆炎轉火");

        return BlackMageRotationDecision.None("冰階段無可用魔法");
    }

    private static BlackMageRotationDecision SelectAstralFireSpell(
        in BlackMageRotationInput s,
        byte maxPolyglot,
        bool isAoe2,
        bool isAoe3,
        float targetHpRatio)
    {
        // 1. Flare Star (Lv100): 6 Astral Soul -> 900p 0 MP! Never drop it!
        if (s.AstralSoulStacks >= 6 && s.FlareStar.ReadyForUse && s.SmartAoe.CircleAllowed)
            return new(BlmActionIds.FlareStar, false, false, "滿星極魂耀星");

        // 2. Upgrade AF1 / AF2 -> AF3
        if (s.AstralFireStacks < 3)
        {
            if (s.HasFirestarter && s.Fire3.ReadyForUse)
                return new(BlmActionIds.Fire3, false, false, "瞬發火苗爆炎滿火");
            if (isAoe3 && s.CurrentMp >= 800 && s.Flare.ReadyForUse)
                return new(BlmActionIds.Flare, false, false, $"核爆進滿火（{s.SmartAoe.EngagedInCircle}目標）");
            if (s.Fire3.ReadyForUse)
                return new(BlmActionIds.Fire3, false, false, "爆炎補滿星極火");
        }

        // 3. Polyglot management: prevent overcap, spend surplus (>=2 stacks), or instant execute dying mob
        bool polyOvercapSoon = s.PolyglotStacks >= maxPolyglot &&
            (s.EnochianTimerMs is > 0 and <= 5500 ||
             (!s.AbilitiesProhibited && s.Amplifier.Unlocked && s.Amplifier.CooldownRemaining <= 3.0f));
        bool polyExecute = s.PolyglotStacks >= 1 && !s.IsBossTarget &&
            targetHpRatio <= 0.22f && s.TargetCurrentHp <= s.PlayerMaxHp * 0.45f;
        bool polySurplus = s.PolyglotStacks >= 2 && (s.IsBossTarget || targetHpRatio >= 0.20f);
        if (polyOvercapSoon || polyExecute || polySurplus)
        {
            var poly = PickPolyglotSpell(s, isAoe2, polyOvercapSoon ? "防通曉溢出" : polyExecute ? "瞬發斬殺" : "消耗通曉");
            if (poly.ActionId != 0)
                return poly;
        }

        // 4. Thunder refresh (Thunderhead instant)
        if (s.HasThunderhead && s.TargetThunderRemaining <= 3.5f &&
            (s.IsBossTarget || targetHpRatio >= 0.25f))
        {
            var thunder = PickThunderSpell(s, isAoe2, "火階段補雷");
            if (thunder.ActionId != 0)
                return thunder;
        }

        // 5. Multi-target AF3 AoE (3+ engaged & CircleAllowed): Flare -> Flare -> Flare Star!
        if (isAoe3 && s.CurrentMp >= 800 && s.Flare.ReadyForUse)
            return new(BlmActionIds.Flare, false, false, $"群怪核爆（{s.SmartAoe.EngagedInCircle}目標）");

        // 6. Single-target AF3: Fire Paradox (grants permanent Firestarter for next AF entry + instant weave window!)
        if (s.IsParadoxActive && !s.HasFirestarter && s.Paradox.ReadyForUse && s.CurrentMp >= 2400)
            return new(BlmActionIds.Fire1, false, false, "火階段瞬發悖論（存火苗）");

        // 7. Single-target AF3: Fire IV (builds Astral Soul to 6 while preserving 800 MP for Despair)
        bool canFire4 = s.Fire4.ReadyForUse &&
            ((s.UmbralHearts > 0 && s.CurrentMp >= 1600) ||
             (s.UmbralHearts == 0 && s.CurrentMp >= 2400) ||
             (s.PlayerLevel >= 100 && s.AstralSoulStacks == 5 && s.CurrentMp >= 1600 && s.SmartAoe.CircleAllowed));
        if (canFire4)
            return new(BlmActionIds.Fire4, false, false, "熾炎輸出");

        // 8. Despair (spend remaining MP >= 800; instant at Lv100!)
        if (s.CurrentMp >= 800 && s.Despair.ReadyForUse)
            return new(BlmActionIds.Despair, false, false, "絕望收尾");

        // 9. Empty MP (< 800): if Manafont is ready and we have Polyglot, use instant Polyglot to weave Manafont cleanly!
        bool targetHealthyForManafont = s.IsBossTarget ||
            (targetHpRatio >= 0.35f && s.TargetCurrentHp >= s.PlayerMaxHp * 0.40f);
        bool saveLongCdForBoss = s.IsPreBossFloor && !s.IsBossTarget && (s.PassageOpen || targetHpRatio <= 0.65f);
        if (!s.AbilitiesProhibited && !saveLongCdForBoss && s.Manafont.ReadyForUse && targetHealthyForManafont &&
            s.PolyglotStacks >= 1)
        {
            var poly = PickPolyglotSpell(s, isAoe2, "開窗接魔泉");
            if (poly.ActionId != 0)
                return poly;
        }

        // 10. Transition AF3 -> UI3 (pure Spell — works seamlessly under Ability Prohibition!)
        if (isAoe3 && s.HighBlizzard2.ReadyForUse)
            return new(BlmActionIds.Blizzard2, false, false, $"高冰凍轉冰（{s.SmartAoe.EngagedInCircle}目標）");
        if (s.Blizzard3.ReadyForUse)
            return new(BlmActionIds.Blizzard3, false, false, "冰封轉冰回藍");

        return BlackMageRotationDecision.None("火階段無可用魔法");
    }

    private static BlackMageRotationDecision SelectMovementInstantSpell(
        in BlackMageRotationInput s,
        bool isAoe2,
        float targetHpRatio)
    {
        // 1. Upgrade AF1/AF2 -> AF3 immediately with instant Firestarter Fire III BEFORE Paradox/Thunder
        if (s.InAstralFire && s.AstralFireStacks < 3 && s.HasFirestarter && s.Fire3.ReadyForUse)
            return new(BlmActionIds.Fire3, false, false, "移動瞬發火苗爆炎滿火");

        // 2. Thunder refresh while moving
        if (s.HasThunderhead && s.TargetThunderRemaining <= 8.0f &&
            (s.IsBossTarget || targetHpRatio >= 0.20f))
        {
            var thunder = PickThunderSpell(s, isAoe2, "移動瞬發補雷");
            if (thunder.ActionId != 0)
                return thunder;
        }

        // 3. Polyglot (Xenoglossy / Foul) — always instant at Lv80+!
        if (s.PolyglotStacks >= 1)
        {
            var poly = PickPolyglotSpell(s, isAoe2, "移動瞬發通曉");
            if (poly.ActionId != 0)
                return poly;
        }

        // 4. Paradox — always instant at Lv90+!
        if (s.IsParadoxActive && s.Paradox.ReadyForUse && (s.InUmbralIce || s.CurrentMp >= 1600))
            return new(BlmActionIds.Fire1, false, false, "移動瞬發悖論");

        // 5. Firestarter Fire III (neutral / UI3 -> AF3) — instant + 0 MP!
        if (s.HasFirestarter && s.Fire3.ReadyForUse &&
            ((!s.InAstralFire && !s.InUmbralIce) ||
             (s.InUmbralIce && s.CurrentMp >= 9200 && s.UmbralHearts >= 3)))
        {
            return new(BlmActionIds.Fire3, false, false, "移動瞬發火苗爆炎");
        }

        // 6. Lv100 Despair — instant!
        if (s.PlayerLevel >= 100 && s.InAstralFire && s.AstralSoulStacks < 6 &&
            s.UmbralHearts == 0 && s.CurrentMp >= 800 && s.CurrentMp < 2400 && s.Despair.ReadyForUse)
        {
            return new(BlmActionIds.Despair, false, false, "移動瞬發絕望");
        }

        // 7. Any available Thunderhead proc beats Scathe
        if (s.HasThunderhead)
        {
            var thunder = PickThunderSpell(s, isAoe2, "移動瞬發雷雲");
            if (thunder.ActionId != 0)
                return thunder;
        }

        // 8. Last resort movement filler: Scathe — NEVER burn AF3 MP needed for 6 Astral Soul (Flare Star) + Despair
        bool protectAfMp = s.InAstralFire && (s.IsBossTarget || targetHpRatio > 0.15f) &&
            WouldScatheStarveAstralFireCycle(s.PlayerLevel, s.CurrentMp, s.UmbralHearts, s.AstralSoulStacks);
        if (!protectAfMp && s.CurrentMp >= 800 && s.Scathe.ReadyForUse)
            return new(BlmActionIds.Scathe, false, false, "移動崩潰補傷");

        return BlackMageRotationDecision.None(protectAfMp ? "移動保留星極火魔力" : "移動中無瞬發魔法");
    }

    private static bool WouldScatheStarveAstralFireCycle(
        byte playerLevel,
        uint currentMp,
        byte umbralHearts,
        byte astralSoulStacks)
    {
        if (playerLevel < 100)
            return currentMp < 1600u;
        int neededFire4 = Math.Max(0, 6 - astralSoulStacks);
        int discounted = Math.Min(neededFire4, (int)umbralHearts);
        int fullCost = neededFire4 - discounted;
        uint minMpForFullCycle = (uint)(discounted * 800 + fullCost * 1600 + 800);
        return currentMp < minMpForFullCycle + 800u;
    }

    private static bool HasPreferredInstantSpell(in BlackMageRotationInput s, float targetHpRatio)
    {
        if (s.PolyglotStacks >= 1 && (s.Xenoglossy.ReadyForUse || (s.SmartAoe.CircleAllowed && s.Foul.ReadyForUse)))
            return true;
        if (s.IsParadoxActive && s.Paradox.ReadyForUse && (s.InUmbralIce || s.CurrentMp >= 1600))
            return true;
        if (s.HasThunderhead && s.TargetThunderRemaining <= 8.0f && (s.IsBossTarget || targetHpRatio >= 0.20f) &&
            (s.ThunderSingle.ReadyForUse || (s.SmartAoe.CircleAllowed && s.ThunderAoe.ReadyForUse)))
            return true;
        if (s.HasFirestarter && s.Fire3.ReadyForUse &&
            ((!s.InAstralFire && !s.InUmbralIce) ||
             (s.InAstralFire && s.AstralFireStacks < 3) ||
             (s.InUmbralIce && s.CurrentMp >= 9200 && s.UmbralHearts >= 3)))
            return true;
        if (s.PlayerLevel >= 100 && s.InAstralFire && s.AstralSoulStacks < 6 &&
            s.UmbralHearts == 0 && s.CurrentMp >= 800 && s.CurrentMp < 2400 && s.Despair.ReadyForUse)
            return true;
        return false;
    }

    private static BlackMageRotationDecision PickPolyglotSpell(in BlackMageRotationInput s, bool isAoe2, string tag)
    {
        if (isAoe2 && s.Foul.ReadyForUse)
            return new(BlmActionIds.Foul, false, false, $"{tag}：穢濁（{s.SmartAoe.EngagedInCircle}目標）");
        if (s.Xenoglossy.ReadyForUse)
            return new(BlmActionIds.Xenoglossy, false, false, $"{tag}：異言");
        if (s.SmartAoe.CircleAllowed && s.Foul.ReadyForUse)
            return new(BlmActionIds.Foul, false, false, $"{tag}：穢濁");
        return BlackMageRotationDecision.None("無可用通曉魔法");
    }

    private static BlackMageRotationDecision PickThunderSpell(in BlackMageRotationInput s, bool isAoe2, string tag)
    {
        if (isAoe2 && s.ThunderAoe.ReadyForUse)
            return new(BlmActionIds.Thunder2, false, false, $"{tag}：高震雷（{s.SmartAoe.EngagedInCircle}目標）");
        if (s.ThunderSingle.ReadyForUse)
            return new(BlmActionIds.Thunder1, false, false, $"{tag}：高閃雷");
        return BlackMageRotationDecision.None("無可用雷系魔法");
    }
}
