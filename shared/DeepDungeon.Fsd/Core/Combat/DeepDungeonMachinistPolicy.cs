using System.Numerics;

namespace DeepDungeon.Fsd.Core;

public enum SmartAoeMode
{
    SmartOnRestrictedFloors = 0,
    SmartAlways = 1,
    SingleTargetOnly = 2,
    AlwaysAllow = 3,
}

public static class MchActionIds
{
    // Weaponskills (GCD)
    public const uint SplitShot = 2866;
    public const uint HeatedSplitShot = 7411;
    public const uint SlugShot = 2868;
    public const uint HeatedSlugShot = 7412;
    public const uint CleanShot = 2873;
    public const uint HeatedCleanShot = 7413;

    public const uint HotShot = 2872;
    public const uint AirAnchor = 16500;
    public const uint Drill = 16498;
    public const uint Bioblaster = 16499;
    public const uint ChainSaw = 25788;
    public const uint Excavator = 36981;
    public const uint FullMetalField = 36982;

    public const uint SpreadShot = 2870;
    public const uint Scattergun = 25786;
    public const uint HeatBlast = 7410;
    public const uint BlazingShot = 36978;
    public const uint AutoCrossbow = 16497;

    // Abilities (oGCD)
    public const uint Reassemble = 2876;
    public const uint GaussRound = 2874;
    public const uint DoubleCheck = 36979;
    public const uint Ricochet = 2890;
    public const uint Checkmate = 36980;
    public const uint Hypercharge = 17209;
    public const uint Wildfire = 2878;
    public const uint RookAutoturret = 2864;
    public const uint AutomatonQueen = 16501;
    public const uint BarrelStabilizer = 7414;

    // Utility / Defensive oGCDs
    public const uint HeadGraze = 7551;
    public const uint SecondWind = 7541;
    public const uint Tactician = 16889;
    public const uint Dismantle = 2887;
}

public static class MchStatusIds
{
    // Machinist self buffs
    public const uint Reassembled = 851;
    public const uint WildfireTarget = 861;
    public const uint WildfireSelf = 1946;
    public const uint Hypercharged = 3864;
    public const uint ExcavatorReady = 3865;
    public const uint FullMetalMachinist = 3866;

    // Mitigation / Debuffs
    public const uint Dismantled = 860;
    public const uint Tactician = 1951;
    public const uint ShieldSamba = 1826;
    public const uint Troubadour = 1934;

    // Deep Dungeon floor & combat restrictions
    public const uint AbilityProhibitionGeneral = 5;
    public const uint AbilityProhibitionDeepDungeon = 1092;
    public const uint PacificationGeneral = 6;
    public const uint PacificationDeepDungeon = 620;
    public const uint DeepDungeonHaste = 1091;

    public static bool IsAbilityProhibited(uint statusId) =>
        statusId is AbilityProhibitionGeneral or AbilityProhibitionDeepDungeon;

    public static bool IsWeaponskillProhibited(uint statusId) =>
        statusId is PacificationGeneral or PacificationDeepDungeon;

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

    public static bool IsTargetInvulnerableForMachinist(uint statusId) =>
        statusId is
            325 or 328 or 409 or 529 or 656 or 671 or 775 or 776 or
            810 or 811 or 941 or // 941 = Ranged Physical Invulnerability
            969 or 981 or 1570 or 1697 or 1829 or 1836 or
            2287 or 2670 or 3012 or 3039 or 3255;

    public static bool IsRangedMitigation(uint statusId) =>
        statusId is Tactician or ShieldSamba or Troubadour;
}

public readonly record struct SmartAoeEnemy(
    ulong GameObjectId,
    Vector3 Position,
    float HitboxRadius,
    bool InCombat,
    bool IsPrimaryTarget);

public readonly record struct SmartAoeEvaluation(
    bool CircleAllowed,
    bool LineAllowed,
    bool ConeAllowed,
    int UnengagedInCircle,
    int UnengagedInLine,
    int UnengagedInCone,
    int EngagedInCone);

public static class DeepDungeonSmartAoePolicy
{
    public const float CircleRadius = 5.0f;
    public const float LineLength = 25.0f;
    public const float LineHalfWidth = 2.0f;
    public const float ConeRange = 12.0f;
    public const float VerticalTolerance = 8.0f;

    // 45 deg half-angle for 90 deg cone; slightly narrower for engaged hit-count and wider for unengaged safety.
    private const float ConeHitCosThreshold = 0.7431448f;     // cos(42 deg)
    private const float ConeSafetyCosThreshold = 0.5735764f;  // cos(55 deg)

    public static SmartAoeMode ResolveEffectiveMode(SmartAoeMode configuredMode, uint dungeonId, int floor) =>
        configuredMode switch
        {
            SmartAoeMode.SmartOnRestrictedFloors =>
                PotdMachinistActionPolicy.IsRestrictedFloor(dungeonId, floor)
                    ? SmartAoeMode.SmartAlways
                    : SmartAoeMode.AlwaysAllow,
            _ => configuredMode
        };

    public static SmartAoeEvaluation Evaluate(
        SmartAoeMode mode,
        Vector3 playerPos,
        Vector3 targetPos,
        float targetHitboxRadius,
        float safetyBuffer,
        ReadOnlySpan<SmartAoeEnemy> enemies,
        uint dungeonId = 0,
        int floor = 0,
        bool yAxisOffsetActive = false)
    {
        SmartAoeMode effectiveMode = ResolveEffectiveMode(mode, dungeonId, floor);
        float buffer = float.IsFinite(safetyBuffer) ? Math.Clamp(safetyBuffer, 0.5f, 5.0f) : 2.0f;

        var playerXZ = new Vector2(playerPos.X, playerPos.Z);
        var targetXZ = new Vector2(targetPos.X, targetPos.Z);
        var toTarget = targetXZ - playerXZ;
        float toTargetLen = toTarget.Length();
        var dir = toTargetLen > 0.001f ? toTarget / toTargetLen : new Vector2(0f, 1f);

        int unengagedInCircle = 0;
        int unengagedInLine = 0;
        int unengagedInCone = 0;
        int engagedInCone = 0;

        foreach (var enemy in enemies)
        {
            float hitbox = Math.Max(0f, enemy.HitboxRadius);
            var enemyXZ = new Vector2(enemy.Position.X, enemy.Position.Z);

            // 1. Primary target: counts toward engaged cone count if within cone range.
            if (enemy.IsPrimaryTarget)
            {
                float distToPrimary = Vector2.Distance(playerXZ, enemyXZ);
                if (distToPrimary <= ConeRange + hitbox &&
                    MathF.Abs(enemy.Position.Y - playerPos.Y) <= VerticalTolerance)
                {
                    engagedInCone++;
                }
                continue;
            }

            // 2. Circle AoE centered on primary target (5m: Ricochet, Checkmate, DoubleCheck, Excavator, FullMetalField)
            if (!enemy.InCombat && MathF.Abs(enemy.Position.Y - targetPos.Y) <= VerticalTolerance)
            {
                float distFromTarget = Vector2.Distance(targetXZ, enemyXZ);
                // Include a generous safety radius around target + enemy hitbox + buffer.
                if (distFromTarget <= CircleRadius + hitbox + buffer)
                    unengagedInCircle++;
            }

            // 3. Player-to-target Line AoE (25m x 4m: Chain Saw) & Cone AoE (12m 90 deg: SpreadShot/Scattergun/Bioblaster/AutoCrossbow)
            if (MathF.Abs(enemy.Position.Y - playerPos.Y) > VerticalTolerance)
                continue;

            var rel = enemyXZ - playerXZ;
            float distFromPlayer = rel.Length();
            float along = Vector2.Dot(rel, dir);
            float perp = MathF.Abs(rel.X * dir.Y - rel.Y * dir.X);

            if (!enemy.InCombat)
            {
                if (along >= -(hitbox + buffer) &&
                    along <= LineLength + hitbox + buffer &&
                    perp <= LineHalfWidth + hitbox + buffer)
                {
                    unengagedInLine++;
                }

                if (distFromPlayer <= ConeRange + hitbox + buffer)
                {
                    // Very close enemies can clip any cone direction due to hitbox overlap.
                    if (distFromPlayer <= hitbox + buffer + 1.0f)
                    {
                        unengagedInCone++;
                    }
                    else
                    {
                        float cosAngle = along / distFromPlayer;
                        if (cosAngle >= ConeSafetyCosThreshold)
                            unengagedInCone++;
                    }
                }
            }
            else
            {
                if (distFromPlayer <= ConeRange + hitbox)
                {
                    if (distFromPlayer <= hitbox + 1.5f)
                    {
                        engagedInCone++;
                    }
                    else
                    {
                        float cosAngle = along / distFromPlayer;
                        if (cosAngle >= ConeHitCosThreshold)
                            engagedInCone++;
                    }
                }
            }
        }

        if (effectiveMode == SmartAoeMode.SingleTargetOnly)
        {
            return new SmartAoeEvaluation(
                CircleAllowed: false,
                LineAllowed: false,
                ConeAllowed: false,
                UnengagedInCircle: unengagedInCircle,
                UnengagedInLine: unengagedInLine,
                UnengagedInCone: unengagedInCone,
                EngagedInCone: engagedInCone);
        }

        // Player-originated cone AoEs (Spread Shot / Scattergun, Auto Crossbow, Bioblaster) miss ground-level
        // targets when Y-axis position offset (e.g., -7m / +11m) is active.
        if (effectiveMode == SmartAoeMode.AlwaysAllow)
        {
            return new SmartAoeEvaluation(
                CircleAllowed: true,
                LineAllowed: true,
                ConeAllowed: !yAxisOffsetActive,
                UnengagedInCircle: unengagedInCircle,
                UnengagedInLine: unengagedInLine,
                UnengagedInCone: unengagedInCone,
                EngagedInCone: engagedInCone);
        }

        return new SmartAoeEvaluation(
            CircleAllowed: unengagedInCircle == 0,
            LineAllowed: unengagedInLine == 0,
            ConeAllowed: !yAxisOffsetActive && unengagedInCone == 0,
            UnengagedInCircle: unengagedInCircle,
            UnengagedInLine: unengagedInLine,
            UnengagedInCone: unengagedInCone,
            EngagedInCone: engagedInCone);
    }
}

public readonly record struct MachinistSkillState(
    bool Unlocked,
    bool ReadyForUse,
    float CooldownRemaining,
    float CooldownToFull,
    float Charges,
    float MaxCharges);

public readonly record struct MachinistRotationInput(
    byte PlayerLevel,
    bool InCombat,
    bool IsBossTarget,
    bool IsPreBossFloor,
    bool PassageOpen,
    bool IsDeepDungeonHaste,
    uint PlayerCurrentHp,
    uint PlayerMaxHp,
    uint TargetCurrentHp,
    uint TargetMaxHp,
    bool TargetCastInterruptible,
    bool TargetHasDismantle,
    bool PlayerHasRangedMitigation,
    bool AbilitiesProhibited,
    bool WeaponskillsProhibited,
    bool PlayerIncapacitated,
    bool TargetInvulnerable,
    bool ActionsBlocked,
    bool CanWeaveOgcd,
    bool CanUseGcd,
    float GcdRemaining,
    float GcdTotal,
    uint ComboAction,
    float ComboRemaining,
    byte Heat,
    byte Battery,
    bool IsOverheated,
    float OverheatRemaining,
    bool IsRobotActive,
    bool HasReassembled,
    float HyperchargedRemaining,
    float ExcavatorReadyRemaining,
    float FullMetalMachinistRemaining,
    bool HasWildfireActive,
    bool RecentlyUsedHypercharge,
    bool RecentlyUsedReassemble,
    bool RecentlyUsedWildfire,
    bool RecentlyUsedBioblaster,
    bool RecentlyUsedMitigation,
    SmartAoeEvaluation SmartAoe,
    MachinistSkillState HotShotOrAirAnchor,
    MachinistSkillState Drill,
    MachinistSkillState Bioblaster,
    MachinistSkillState ChainSaw,
    MachinistSkillState Excavator,
    MachinistSkillState FullMetalField,
    MachinistSkillState SpreadShotOrScattergun,
    MachinistSkillState HeatBlastOrBlazingShot,
    MachinistSkillState AutoCrossbow,
    MachinistSkillState Reassemble,
    MachinistSkillState GaussOrDoubleCheck,
    MachinistSkillState RicochetOrCheckmate,
    MachinistSkillState Hypercharge,
    MachinistSkillState Wildfire,
    MachinistSkillState QueenOrRook,
    MachinistSkillState BarrelStabilizer,
    MachinistSkillState HeadGraze,
    MachinistSkillState SecondWind,
    MachinistSkillState Tactician,
    MachinistSkillState Dismantle,
    bool CanEmergencyOgcd = false);

public readonly record struct MachinistRotationDecision(
    uint ActionId,
    bool IsOgcd,
    bool TargetsSelf,
    string Reason)
{
    public static MachinistRotationDecision None(string reason) => new(0, false, false, reason);
}

public static class DeepDungeonMachinistPolicy
{
    public const float GcdQueueWindowSeconds = 0.45f;
    public const float OgcdWeaveMinGcdRemaining = 0.62f;
    public const float FastOgcdWeaveMinGcdRemaining = 0.48f;
    public const float EmergencyHealHpRatio = 0.40f;

    public static MachinistRotationDecision Decide(in MachinistRotationInput s)
    {
        if (s.ActionsBlocked)
            return MachinistRotationDecision.None("機制禁止行動");
        if (s.PlayerIncapacitated)
            return MachinistRotationDecision.None("角色受限/變身");
        if (s.TargetInvulnerable)
            return MachinistRotationDecision.None("目標無敵/遠敏無效");

        float gcdTotal = s.GcdTotal > 0.5f ? s.GcdTotal : 2.5f;
        uint nextStrongGcd = SelectNextStrongGcd(s, gcdTotal);

        // 0. Emergency oGCDs (interrupt lethal cast / emergency Second Wind <= 40% HP):
        //    bypass normal GCD weave gate so we never miss a fatal interrupt or die waiting for the next GCD.
        if (s.InCombat && !s.AbilitiesProhibited && (s.CanWeaveOgcd || s.CanEmergencyOgcd))
        {
            if (s.TargetCastInterruptible && s.HeadGraze.ReadyForUse)
                return new(MchActionIds.HeadGraze, true, false, "打斷目標讀條");
            float hpRatio = s.PlayerMaxHp > 0 ? (float)s.PlayerCurrentHp / s.PlayerMaxHp : 1f;
            if (hpRatio <= EmergencyHealHpRatio && s.SecondWind.ReadyForUse)
                return new(MchActionIds.SecondWind, true, true, "危急內丹自療");
        }

        // 1. oGCD Weave Window (only in combat, never when Ability Prohibition is active!)
        if (s.InCombat && !s.AbilitiesProhibited && s.CanWeaveOgcd)
        {
            var ogcd = SelectOgcd(s, gcdTotal, nextStrongGcd);
            if (ogcd.ActionId != 0)
                return ogcd;
        }

        // 2. GCD Window (never when Pacified / Weaponskills Prohibited)
        if (!s.WeaponskillsProhibited && s.CanUseGcd)
        {
            var gcd = SelectGcd(s, gcdTotal, nextStrongGcd);
            if (gcd.ActionId != 0)
                return gcd;
        }

        if (s.AbilitiesProhibited && s.WeaponskillsProhibited)
            return MachinistRotationDecision.None("能力與戰技皆被封印");

        return MachinistRotationDecision.None(
            s.AbilitiesProhibited ? "能力封印（僅執行戰技）" : "等待下次技能窗口");
    }

    private static MachinistRotationDecision SelectOgcd(
        in MachinistRotationInput s,
        float gcdTotal,
        uint nextStrongGcd)
    {
        // 1. Interrupt interruptible enemy casts immediately (massive solo DD lifesaver)
        if (s.TargetCastInterruptible && s.HeadGraze.ReadyForUse)
            return new(MchActionIds.HeadGraze, true, false, "打斷目標讀條");

        float playerHpRatio = s.PlayerMaxHp > 0 ? (float)s.PlayerCurrentHp / s.PlayerMaxHp : 1f;
        float targetHpRatio = s.TargetMaxHp > 0 ? (float)s.TargetCurrentHp / s.TargetMaxHp : 1f;
        // Deep Dungeon solo mobs often have 0.5x-1.5x player MaxHp (especially with food active),
        // so base burst gates primarily on target HP ratio with a light floor to skip 1-shot low-floor trash.
        bool targetHealthyForBurst = s.IsBossTarget ||
            (targetHpRatio >= 0.50f && s.TargetCurrentHp >= s.PlayerMaxHp * 0.45f);
        bool targetHealthyForHypercharge = s.IsBossTarget ||
            s.Heat >= 85 ||
            targetHpRatio >= 0.35f;
        bool targetHealthyForReassemble = s.IsBossTarget ||
            targetHpRatio >= 0.20f;
        bool targetHealthyForQueen = s.IsBossTarget ||
            s.Battery >= 80 ||
            targetHpRatio >= 0.45f;

        // 2. Survival oGCDs (Second Wind / Tactician / Dismantle)
        if (playerHpRatio <= 0.60f && s.SecondWind.ReadyForUse)
            return new(MchActionIds.SecondWind, true, true, "內丹自療");

        bool wantMitigation = playerHpRatio <= 0.78f || (s.IsBossTarget && playerHpRatio <= 0.90f);
        if (wantMitigation && !s.PlayerHasRangedMitigation && !s.TargetHasDismantle && !s.RecentlyUsedMitigation)
        {
            if (s.Tactician.ReadyForUse)
                return new(MchActionIds.Tactician, true, true, "策動減傷");
            if (s.Dismantle.ReadyForUse)
                return new(MchActionIds.Dismantle, true, false, "武裝解除減傷");
        }

        // 3. Forced expiring Hypercharged buff (from Barrel Stabilizer)
        if (!s.IsOverheated && s.HyperchargedRemaining > 0f && s.HyperchargedRemaining <= Math.Max(2.5f, gcdTotal) &&
            s.Hypercharge.ReadyForUse)
        {
            return new(MchActionIds.Hypercharge, true, true, "超荷預備即將過期");
        }

        // On pre-boss floors (F9/19/.../189), hold long burst CDs (Wildfire, Barrel Stabilizer, Queen/Rook)
        // when the passage is already open or the mob is below 65% HP so we enter the Boss floor with full burst ready.
        bool saveBurstForBoss = s.IsPreBossFloor && !s.IsBossTarget && (s.PassageOpen || targetHpRatio <= 0.65f);

        // 4. Barrel Stabilizer (grants Hypercharged + Full Metal Machinist at Lv100)
        bool dualChargeCapped = IsDualOgcdCapped(s);
        if (!saveBurstForBoss && s.BarrelStabilizer.ReadyForUse && !dualChargeCapped &&
            (s.IsBossTarget || s.TargetCurrentHp > s.PlayerMaxHp * 0.6f || targetHpRatio > 0.35f))
        {
            return new(MchActionIds.BarrelStabilizer, true, true, "槍管加熱");
        }

        // 5. Wildfire (right before Overheat window, matching Aki's timing; never re-cast while active to avoid Detonator!)
        bool hasHeatOrProcForOverheat = s.Heat >= 50 || s.HyperchargedRemaining > 0f || s.IsOverheated;
        bool canEnterOverheatSoon = CanEnterOverheatWithoutDrift(s, gcdTotal);
        if (!saveBurstForBoss && !s.HasWildfireActive && !s.RecentlyUsedWildfire &&
            s.Wildfire.ReadyForUse && targetHealthyForBurst && hasHeatOrProcForOverheat && canEnterOverheatSoon)
        {
            // If a strong GCD is queued next, wait for the second weave slot (late weave) so WF catches 6 GCDs.
            bool okWeaveTiming = nextStrongGcd == 0 || s.GcdRemaining <= gcdTotal * 0.50f;
            bool comboSafe = s.ComboRemaining <= 0f || s.ComboRemaining >= 9.5f;
            if (okWeaveTiming && comboSafe)
                return new(MchActionIds.Wildfire, true, false, "野火爆發");
        }

        // 6. Hypercharge (enter Overheat when tools won't drift, or immediately during Wildfire / near Heat cap)
        byte preBossHeatCap = s.PassageOpen ? (byte)95 : (byte)90;
        if (!s.IsOverheated && !s.RecentlyUsedHypercharge && s.Hypercharge.ReadyForUse &&
            (s.Heat >= 50 || s.HyperchargedRemaining > 0f) && targetHealthyForHypercharge &&
            (!saveBurstForBoss || s.Heat >= preBossHeatCap || s.HyperchargedRemaining > 0f))
        {
            bool wildfireActiveNow = s.HasWildfireActive || s.RecentlyUsedWildfire;
            bool shouldHoldForWildfire = !saveBurstForBoss && s.Wildfire.Unlocked &&
                targetHealthyForBurst &&
                ((s.Wildfire.ReadyForUse && !wildfireActiveNow) ||
                 (s.Wildfire.CooldownRemaining > 0f &&
                  s.Wildfire.CooldownRemaining <= gcdTotal * 3f &&
                  s.Heat <= 80 &&
                  s.HyperchargedRemaining <= 0f));
            bool comboSafe = s.ComboRemaining <= 0f || s.ComboRemaining >= 9.5f || wildfireActiveNow || s.Heat >= 95;
            if (!shouldHoldForWildfire && comboSafe && (wildfireActiveNow || s.Heat >= 95 || canEnterOverheatSoon))
                return new(MchActionIds.Hypercharge, true, true, wildfireActiveNow ? "野火超荷" : "超荷");
        }

        // 7. Reassemble (before Drill / Air Anchor / Chain Saw / Excavator; or Clean Shot / Hot Shot at low levels)
        if (!s.IsOverheated && !s.HasReassembled && !s.RecentlyUsedReassemble &&
            s.Reassemble.ReadyForUse && targetHealthyForReassemble && !dualChargeCapped &&
            ShouldReassembleNextGcd(s, nextStrongGcd))
        {
            return new(MchActionIds.Reassemble, true, true, "整備強化戰技");
        }

        // 8. Automaton Queen / Rook Autoturret
        if (!s.IsRobotActive && s.Battery >= 50 && s.QueenOrRook.ReadyForUse && targetHealthyForQueen &&
            (!saveBurstForBoss || s.Battery >= 95))
            return new(MchActionIds.RookAutoturret, true, true, "召喚人偶/炮塔");

        // 9. Gauss Round / Double Check & Ricochet / Checkmate (Smart AoE gated!)
        // Wait briefly after Wildfire before spending filler oGCDs if Hypercharge is about to fire.
        if (s.RecentlyUsedWildfire && !s.IsOverheated && s.Hypercharge.ReadyForUse)
            return MachinistRotationDecision.None("野火後優先超荷");

        // At Lv92+, Double Check (36979) becomes a 5m Circle AoE just like Ricochet/Checkmate!
        bool gaussIsAoe = s.PlayerLevel >= 92;
        bool gaussSafe = s.GaussOrDoubleCheck.ReadyForUse && (!gaussIsAoe || s.SmartAoe.CircleAllowed);
        bool ricochetSafe = s.RicochetOrCheckmate.ReadyForUse && s.SmartAoe.CircleAllowed;

        if (gaussSafe || ricochetSafe)
        {
            if (gaussSafe && ricochetSafe)
            {
                bool pickRicochet = s.RicochetOrCheckmate.Charges > s.GaussOrDoubleCheck.Charges;
                return pickRicochet
                    ? new(MchActionIds.Ricochet, true, false, "彈射/將軍（智能AOE安全）")
                    : new(MchActionIds.GaussRound, true, false, gaussIsAoe ? "雙重檢驗（智能AOE安全）" : "虹吸彈");
            }
            if (ricochetSafe)
                return new(MchActionIds.Ricochet, true, false, "彈射/將軍（智能AOE安全）");

            return new(MchActionIds.GaussRound, true, false, gaussIsAoe ? "雙重檢驗（智能AOE安全）" : "虹吸彈");
        }

        return MachinistRotationDecision.None("無可用能力技");
    }

    private static MachinistRotationDecision SelectGcd(
        in MachinistRotationInput s,
        float gcdTotal,
        uint nextStrongGcd)
    {
        // Hold GCD briefly right after firing Hypercharge so server flips IsOverheated before we commit a filler.
        if (s.RecentlyUsedHypercharge && !s.IsOverheated && s.HeatBlastOrBlazingShot.Unlocked)
            return MachinistRotationDecision.None("等待超荷生效");

        // 1. Overheated GCDs (1.5s fast GCDs)
        if (s.IsOverheated)
        {
            int crossbowMinTargets = s.PlayerLevel >= 92 ? 4 : 3;
            if (s.AutoCrossbow.ReadyForUse &&
                s.SmartAoe.ConeAllowed &&
                s.SmartAoe.EngagedInCone >= crossbowMinTargets)
            {
                return new(MchActionIds.AutoCrossbow, false, false, $"自動弩（智能扇形 {s.SmartAoe.EngagedInCone}目標）");
            }

            if (s.HeatBlastOrBlazingShot.ReadyForUse)
                return new(MchActionIds.HeatBlast, false, false, "熱衝擊/烈焰彈");
        }

        // 2. Combo expiry save (adapted from RSR: never drop Slug/Clean combo when timer <= 2 GCDs)
        if (!s.IsOverheated && s.ComboRemaining > 0f && s.ComboRemaining <= gcdTotal * 2.0f)
        {
            if (s.PlayerLevel >= 26 && s.ComboAction == MchActionIds.SlugShot)
                return new(MchActionIds.CleanShot, false, false, "續連擊：狙擊彈");
            if (s.PlayerLevel >= 2 && s.ComboAction == MchActionIds.SplitShot)
                return new(MchActionIds.SlugShot, false, false, "續連擊：獨頭彈");
        }

        // 3. Bioblaster (Cone AoE DoT, 3+ engaged & 0 unengaged, don't waste Reassemble on DoT)
        bool hasReassembled = s.HasReassembled || s.RecentlyUsedReassemble;
        float targetHpRatio = s.TargetMaxHp > 0 ? (float)s.TargetCurrentHp / s.TargetMaxHp : 1f;
        if (!s.IsOverheated && !hasReassembled && !s.RecentlyUsedBioblaster &&
            s.Bioblaster.ReadyForUse &&
            s.SmartAoe.ConeAllowed &&
            s.SmartAoe.EngagedInCone >= 3 &&
            (s.IsBossTarget || targetHpRatio >= 0.30f))
        {
            return new(MchActionIds.Bioblaster, false, false, $"毒菌衝擊（智能扇形 {s.SmartAoe.EngagedInCone}目標）");
        }

        // 4. Strong GCDs (Drill / Air Anchor / Hot Shot / Chain Saw / Excavator / Full Metal Field)
        if (nextStrongGcd != 0)
        {
            string label = nextStrongGcd switch
            {
                MchActionIds.FullMetalField => "全金屬爆發（智能圓形安全）",
                MchActionIds.Excavator => "掘地飛輪（智能圓形安全）",
                MchActionIds.ChainSaw => "回轉飛鋸（智能直線安全）",
                MchActionIds.AirAnchor => "空氣錨",
                MchActionIds.HotShot => "熱彈",
                MchActionIds.Drill => "鑽頭",
                _ => "強戰技"
            };
            return new(nextStrongGcd, false, false, label);
        }

        // 5. Cone AoE filler (Spread Shot / Scattergun: 3+ engaged & 0 unengaged, don't waste Clean Shot or Reassemble)
        if (!s.IsOverheated && !hasReassembled &&
            s.SpreadShotOrScattergun.ReadyForUse &&
            s.SmartAoe.ConeAllowed &&
            s.SmartAoe.EngagedInCone >= 3 &&
            !(s.PlayerLevel >= 26 && s.ComboAction == MchActionIds.SlugShot && s.ComboRemaining > 0f))
        {
            return new(MchActionIds.SpreadShot, false, false, $"散射/霰彈槍（智能扇形 {s.SmartAoe.EngagedInCone}目標）");
        }

        // 6. Base 1-2-3 single-target combo
        if (s.PlayerLevel >= 26 && s.ComboRemaining > 0f && s.ComboAction == MchActionIds.SlugShot)
            return new(MchActionIds.CleanShot, false, false, "狙擊彈");
        if (s.PlayerLevel >= 2 && s.ComboRemaining > 0f && s.ComboAction == MchActionIds.SplitShot)
            return new(MchActionIds.SlugShot, false, false, "獨頭彈");
        return new(MchActionIds.SplitShot, false, false, "分裂彈");
    }

    internal static uint SelectNextStrongGcd(in MachinistRotationInput s, float gcdTotal)
    {
        if (s.IsOverheated)
            return 0;

        bool hasReassembled = s.HasReassembled || s.RecentlyUsedReassemble;

        // Expiring procs first (Full Metal Field / Excavator) — only if Smart Circle AoE is safe!
        if (!hasReassembled && s.FullMetalField.ReadyForUse && s.SmartAoe.CircleAllowed &&
            s.FullMetalMachinistRemaining > 0f && s.FullMetalMachinistRemaining < 3f * gcdTotal)
        {
            return MchActionIds.FullMetalField;
        }

        if (s.Excavator.ReadyForUse && s.SmartAoe.CircleAllowed &&
            s.ExcavatorReadyRemaining > 0f && s.ExcavatorReadyRemaining < 3f * gcdTotal)
        {
            return MchActionIds.Excavator;
        }

        // Level-scaled priority matching AkiACR (Drill vs Air Anchor / Hot Shot)
        if (s.PlayerLevel >= 94)
        {
            if (s.Drill.ReadyForUse)
                return MchActionIds.Drill;
            if (s.HotShotOrAirAnchor.ReadyForUse)
                return MchActionIds.AirAnchor;
        }
        else if (s.PlayerLevel >= 76)
        {
            if (s.HotShotOrAirAnchor.ReadyForUse)
                return MchActionIds.AirAnchor;
            if (s.Drill.ReadyForUse)
                return MchActionIds.Drill;
        }
        else
        {
            if (s.Drill.ReadyForUse)
                return MchActionIds.Drill;
            if (s.HotShotOrAirAnchor.ReadyForUse)
                return MchActionIds.HotShot;
        }

        // Chain Saw (Line AoE — gated by Smart Line AoE!)
        if (s.ChainSaw.ReadyForUse && s.SmartAoe.LineAllowed)
            return MchActionIds.ChainSaw;

        // Excavator (Circle AoE — gated by Smart Circle AoE!)
        if (s.Excavator.ReadyForUse && s.SmartAoe.CircleAllowed && s.ExcavatorReadyRemaining > 0f)
            return MchActionIds.Excavator;

        // Full Metal Field (Circle AoE, auto crit+DH — never consume Reassemble on it!)
        if (!hasReassembled && s.FullMetalField.ReadyForUse && s.SmartAoe.CircleAllowed &&
            s.FullMetalMachinistRemaining > 0f)
        {
            return MchActionIds.FullMetalField;
        }

        return 0;
    }

    private static bool CanEnterOverheatWithoutDrift(in MachinistRotationInput s, float gcdTotal)
    {
        float window = 7.5f + Math.Max(0f, s.GcdRemaining);

        if (s.HotShotOrAirAnchor.Unlocked && s.HotShotOrAirAnchor.CooldownRemaining < window)
            return false;

        if (s.Drill.Unlocked)
        {
            // At Lv94+ Drill has 2 charges; only avoid Overheat if Drill would overcap during the 7.5s window.
            if (s.Drill.MaxCharges >= 2f)
            {
                if (s.Drill.CooldownToFull < window)
                    return false;
            }
            else if (s.Drill.CooldownRemaining < window)
            {
                return false;
            }
        }

        if (s.ChainSaw.Unlocked && s.SmartAoe.LineAllowed && s.ChainSaw.CooldownRemaining < window)
            return false;

        if (s.Excavator.Unlocked && s.SmartAoe.CircleAllowed &&
            s.ExcavatorReadyRemaining > 0f && s.ExcavatorReadyRemaining < window)
        {
            return false;
        }

        if (s.FullMetalField.Unlocked && s.SmartAoe.CircleAllowed &&
            s.FullMetalMachinistRemaining > 0f && s.FullMetalMachinistRemaining < window)
        {
            return false;
        }

        return true;
    }

    private static bool ShouldReassembleNextGcd(in MachinistRotationInput s, uint nextStrongGcd)
    {
        if (s.PlayerLevel >= 58)
        {
            // Never waste Reassemble on FullMetalField (already auto crit+DH) or sub-Lv76 HotShot when Drill exists.
            return nextStrongGcd is MchActionIds.Drill or MchActionIds.AirAnchor or MchActionIds.ChainSaw or MchActionIds.Excavator;
        }

        if (s.PlayerLevel >= 26)
        {
            // Lv26-57: use Reassemble on Clean Shot (highest potency weaponskill before Drill), not on HotShot.
            return nextStrongGcd == 0 && s.ComboAction == MchActionIds.SlugShot && s.ComboRemaining > 0f;
        }

        // Lv10-25: use Reassemble on Hot Shot when ready, else Slug Shot.
        if (nextStrongGcd == MchActionIds.HotShot)
            return true;
        return !s.HotShotOrAirAnchor.Unlocked && s.ComboAction == MchActionIds.SplitShot && s.ComboRemaining > 0f;
    }

    private static bool IsDualOgcdCapped(in MachinistRotationInput s)
    {
        bool gaussIsAoe = s.PlayerLevel >= 92;
        bool gaussAtCap = s.GaussOrDoubleCheck.ReadyForUse &&
            (!gaussIsAoe || s.SmartAoe.CircleAllowed) &&
            s.GaussOrDoubleCheck.MaxCharges >= 2f &&
            s.GaussOrDoubleCheck.Charges >= s.GaussOrDoubleCheck.MaxCharges - 0.05f;
        bool ricochetAtCap = s.RicochetOrCheckmate.ReadyForUse &&
            s.SmartAoe.CircleAllowed &&
            s.RicochetOrCheckmate.MaxCharges >= 2f &&
            s.RicochetOrCheckmate.Charges >= s.RicochetOrCheckmate.MaxCharges - 0.05f;
        return gaussAtCap || ricochetAtCap;
    }
}
