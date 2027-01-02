using System.Numerics;
using Dalamud.Game.ClientState.Conditions;
using DeepDungeon.Fsd.Core;
using DeepDungeon.Fsd.Dalamud.GameState;
using DeepDungeon.Fsd.Dalamud.Runtime.Navigation;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Gameplay.Dalamud.Movement;
using Gameplay.Dalamud.World;
using PreEcho;
using OmenTools.Extensions;
using OmenTools.Interop.Game.ExecuteCommand.Implementations;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Entry;

internal sealed class DungeonEntranceTravel(DungeonData dungeon, RunContext context) : IDisposable
{
    private const uint MountRoulette = 9;
    private const long MovementReadyDelayMs = 500;
    private const long TravelTimeoutMs = 180_000;
    private const long TeleportTimeoutMs = 45_000;
    private const long ActionRetryMs = 1_500;
    private const long RelayDialogStepDelayMs = 400;
    private const long RelayDialogRetryMs = 2_000;
    private const float DirectWalkHandoffDistance = 5.0f;
    private static readonly NavigationRange EntranceApproachRange = new(2.0f);

    private readonly NavigationHelper _navigation = new(context.Navigator);
    private readonly DirectMovementController _directWalk = new("dungeon entrance travel")
    {
        Precision = 0.05f,
        ClampFinalStep = true
    };
    private readonly long _startedAt = Environment.TickCount64;
    private long? _teleportRequestedAt;
    private long? _movableSince;
    private long _nextActionAt;
    private bool _loggedRoute;
    private bool _loggedRelayRoute;
    private bool _relayDirectFallback;
    private bool _relayDialogActive;
    private long _relayInteractedAt;
    private long? _relayConfirmedAt;

    public bool Update()
    {
        long now = Environment.TickCount64;
        if (now - _startedAt >= TravelTimeoutMs)
            return Fail("前往入口逾時。");

        var condition = Service.Condition;
        if (Service.LocalPlayer is not { } player || DutyState.IsClientTransitioning)
        {
            Suspend();
            return false;
        }

        if (condition.IsBoundByDuty)
            return Fail("其他副本或排隊中，無法前往地宮入口。");

        bool hasRelay = dungeon.RelayNpcDataId != 0;
        bool inEntranceZone = EurekaOrthosTravelPolicy.IsInEntranceZone(
            hasRelay, Vector3.Distance(player.Position, dungeon.EntrancePosition), dungeon.EntranceZoneRadius);
        float distanceToRelay = hasRelay ? Vector3.Distance(player.Position, dungeon.RelayPosition) : 0f;

        if (EurekaOrthosTravelPolicy.NeedsZoneTeleport(
            Service.ClientState.TerritoryType, dungeon.TerritoryIdOutside, hasRelay, inEntranceZone, distanceToRelay))
        {
            Suspend();
            ResetRelayState();
            return UpdateTeleport(now);
        }

        if (hasRelay && !inEntranceZone)
            return UpdateRelayTravel(player.Position, condition, now);

        if (_relayDialogActive || _relayConfirmedAt.HasValue)
        {
            Service.Log.Info($"[DungeonTravel] Arrived in entrance zone after relay teleport: dungeon={dungeon.DungeonId}, territory={Service.ClientState.TerritoryType}, position={player.Position}");
            ResetRelayState();
            Suspend();
            context.StatusLine = "已傳送至入口區域，等待角色可移動滿 0.5 秒。";
            return false;
        }

        if (hasRelay && !condition.IsOccupiedInEvent)
            CloseLingeringTalk();

        bool mounted = condition[ConditionFlag.Mounted];
        bool strictEntranceProximity = hasRelay || dungeon.DirectWalkInEntranceZone;
        var entranceNpc = NpcInteractionGuard.FindByBaseId(dungeon.NpcDataId);
        bool entranceNpcReady = entranceNpc is { IsTargetable: true } && (strictEntranceProximity
            ? EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(Vector3.Distance(player.Position, entranceNpc.Position))
            : NpcInteractionGuard.InteractionRange.HasArrived(player.Position, entranceNpc.Position));
        bool entranceDialogOpen = inEntranceZone && HasMatchingEntranceAddonOpen(dungeon.DutyDungeonId);
        bool atEntrance = entranceNpcReady || entranceDialogOpen;
        if (atEntrance && !mounted && !condition.IsCasting && !condition[ConditionFlag.Mounting])
        {
            _navigation.Cancel();
            ReleaseDirectWalk();
            Service.Log.Info($"[DungeonTravel] Arrived: dungeon={dungeon.DungeonId}, territory={Service.ClientState.TerritoryType}, position={player.Position}, dialogOpen={entranceDialogOpen}");
            return true;
        }

        if (!CanTravel() || (atEntrance || !mounted) && condition[ConditionFlag.Jumping])
        {
            Suspend();
            context.StatusLine = "等待角色可移動。";
            return false;
        }

        _movableSince ??= now;
        if (now - _movableSince.Value < MovementReadyDelayMs)
            return false;

        if (atEntrance)
        {
            _navigation.Cancel();
            ReleaseDirectWalk();
            context.StatusLine = "已到達入口，正在下坐騎。";
            if (now >= _nextActionAt)
            {
                _nextActionAt = now + ActionRetryMs;
                MountCommand.Dismount();
            }
            return false;
        }

        if (dungeon.DirectWalkInEntranceZone)
        {
            _navigation.Cancel();
            if (mounted)
            {
                ReleaseDirectWalk();
                context.StatusLine = "正在下坐騎以前往入口 NPC。";
                if (now >= _nextActionAt)
                {
                    _nextActionAt = now + ActionRetryMs;
                    MountCommand.Dismount();
                }
                return false;
            }
            if (!_loggedRoute)
            {
                _loggedRoute = true;
                Service.Log.Info($"[DungeonTravel] Direct entrance route: dungeon={dungeon.DungeonId}, territory={dungeon.TerritoryIdOutside}, destination={dungeon.EntrancePosition}");
            }
            var walkTarget = entranceNpc is { IsTargetable: true }
                ? entranceNpc.Position
                : dungeon.EntrancePosition;
            if (entranceNpc is not { IsTargetable: true } && EntranceApproachRange.HasArrived(player.Position, walkTarget))
            {
                ReleaseDirectWalk();
                context.StatusLine = "已到達入口座標，等待可互動的 NPC。";
                return false;
            }
            DriveDirectWalk(walkTarget, "前往地宮入口 NPC（小於 1m）");
            return false;
        }

        if (!VNav.NavmeshReady())
        {
            context.StatusLine = "等待地宮入口導航網格。";
            return false;
        }

        float entranceDistance = NavigationRange.Point.Distance(player.Position, dungeon.EntrancePosition);
        bool mountRequired = EurekaOrthosTravelPolicy.ShouldMount(
            CanMount(), false, isRelayLeg: false, _teleportRequestedAt.HasValue,
            entranceDistance, NpcInteractionGuard.MaxInteractDistance);
        if (!mounted && mountRequired)
        {
            _navigation.Cancel();
            ReleaseDirectWalk();
            context.StatusLine = "正在使用隨機坐騎。";
            if (now >= _nextActionAt)
            {
                _nextActionAt = now + ActionRetryMs;
                TryMount();
            }
            return false;
        }

        if (!_loggedRoute)
        {
            _loggedRoute = true;
            Service.Log.Info($"[DungeonTravel] Route: dungeon={dungeon.DungeonId}, territory={dungeon.TerritoryIdOutside}, destination={dungeon.EntrancePosition}, mounted={mounted}, teleported={_teleportRequestedAt.HasValue}");
        }
        var navTarget = entranceNpc is { IsTargetable: true } ? entranceNpc.Position : dungeon.EntrancePosition;
        var navRange = entranceNpc is { IsTargetable: true } ? NpcInteractionGuard.InteractionRange : EntranceApproachRange;
        var state = _navigation.Navigate(navTarget, player.Position, navRange);
        context.StatusLine = $"前往地宮入口：{state}";
        if (state == NavigationState.StuckGiveUp)
            return Fail($"無法抵達入口座標 {navTarget}。");
        if (state == NavigationState.Arrived)
            context.StatusLine = "已到達入口座標，等待可互動的 NPC。";
        return false;
    }

    private bool UpdateRelayTravel(Vector3 playerPos, global::Dalamud.Plugin.Services.ICondition condition, long now)
    {
        if (_relayDialogActive)
            return UpdateRelayDialog(condition, now);

        bool mounted = condition[ConditionFlag.Mounted];
        var relayNpc = NpcInteractionGuard.FindByBaseId(dungeon.RelayNpcDataId);
        bool withinStrictRelayNpc = relayNpc is { IsTargetable: true } &&
            EurekaOrthosTravelPolicy.IsWithinStrictNpcDistance(Vector3.Distance(playerPos, relayNpc.Position));
        bool atRelay = withinStrictRelayNpc &&
            (NavigationRange.Point.HasArrived(playerPos, dungeon.RelayPosition) ||
             Vector3.Distance(playerPos, relayNpc!.Position) < EurekaOrthosTravelPolicy.StrictNpcInteractMaxDistance);

        if (!CanTravel() || (atRelay || !mounted) && condition[ConditionFlag.Jumping])
        {
            Suspend();
            context.StatusLine = "等待角色可移動。";
            return false;
        }

        _movableSince ??= now;
        if (now - _movableSince.Value < MovementReadyDelayMs)
        {
            context.StatusLine = "等待角色可移動滿 0.5 秒後前往傳送 NPC。";
            return false;
        }

        if (atRelay)
        {
            _navigation.Cancel();
            ReleaseDirectWalk();
            if (mounted || condition.IsCasting || condition[ConditionFlag.Mounting])
            {
                context.StatusLine = "已到達傳送 NPC 座標，正在下坐騎。";
                if (now >= _nextActionAt)
                {
                    _nextActionAt = now + ActionRetryMs;
                    MountCommand.Dismount();
                }
                return false;
            }
            if (now < _nextActionAt)
                return false;
            if (NpcInteractionGuard.TryInteract(dungeon.RelayNpcDataId, "前往八劍士前庭", out string interactStatus))
            {
                _relayDialogActive = true;
                _relayInteractedAt = now;
                _relayConfirmedAt = null;
                _nextActionAt = now + RelayDialogStepDelayMs;
                Service.Log.Info($"[DungeonTravel] Interacted with relay NPC {dungeon.RelayNpcDataId} at {playerPos} (dist={Vector3.Distance(playerPos, relayNpc!.Position):F2}m)");
            }
            else
            {
                _nextActionAt = now + ActionRetryMs;
            }
            context.StatusLine = interactStatus;
            return false;
        }

        float relayDistance = NavigationRange.Point.Distance(playerPos, dungeon.RelayPosition);
        if (relayDistance <= DirectWalkHandoffDistance || _relayDirectFallback)
        {
            _navigation.Cancel();
            if (mounted)
            {
                ReleaseDirectWalk();
                context.StatusLine = "接近傳送 NPC，正在下坐騎。";
                if (now >= _nextActionAt)
                {
                    _nextActionAt = now + ActionRetryMs;
                    MountCommand.Dismount();
                }
                return false;
            }
            var walkTarget = relayNpc is { IsTargetable: true }
                ? relayNpc.Position
                : dungeon.RelayPosition;
            if (relayNpc is not { IsTargetable: true } && EntranceApproachRange.HasArrived(playerPos, walkTarget))
            {
                ReleaseDirectWalk();
                context.StatusLine = "已到達傳送 NPC 座標，等待可互動的 NPC。";
                return false;
            }
            DriveDirectWalk(walkTarget, "精準前往傳送 NPC（小於 1m）");
            return false;
        }

        if (!VNav.NavmeshReady())
        {
            context.StatusLine = "等待摩杜納導航網格。";
            return false;
        }

        bool mountRequired = EurekaOrthosTravelPolicy.ShouldMount(
            CanMount(), false, isRelayLeg: true, _teleportRequestedAt.HasValue,
            relayDistance, NpcInteractionGuard.MaxInteractDistance);
        if (!mounted && mountRequired)
        {
            _navigation.Cancel();
            ReleaseDirectWalk();
            context.StatusLine = "正在使用隨機坐騎。";
            if (now >= _nextActionAt)
            {
                _nextActionAt = now + ActionRetryMs;
                TryMount();
            }
            return false;
        }

        if (!_loggedRelayRoute)
        {
            _loggedRelayRoute = true;
            Service.Log.Info($"[DungeonTravel] Relay route: dungeon={dungeon.DungeonId}, territory={dungeon.TerritoryIdOutside}, relay={dungeon.RelayPosition}, npc={dungeon.RelayNpcDataId}");
        }
        var state = _navigation.Navigate(dungeon.RelayPosition, playerPos, 1.5f);
        context.StatusLine = $"前往傳送 NPC：{state}";
        if (state is NavigationState.Arrived or NavigationState.Failed or NavigationState.StuckGiveUp)
        {
            _navigation.Cancel();
            _relayDirectFallback = true;
        }
        return false;
    }

    private unsafe bool UpdateRelayDialog(global::Dalamud.Plugin.Services.ICondition condition, long now)
    {
        _navigation.Cancel();
        ReleaseDirectWalk();

        bool yesnoReady = DeepDungeonUi.TryGetVisibleAddon("SelectYesno", out var yesno)
            && yesno->IsAddonAndNodesReady()
            && ((AddonSelectYesno*)yesno)->YesButton != null
            && ((AddonSelectYesno*)yesno)->YesButton->IsEnabled;
        bool talkReady = DeepDungeonUi.TryGetTalk(out var talk);
        var action = EurekaOrthosTravelPolicy.SelectRelayDialogAction(yesnoReady, talkReady);

        if (now >= _nextActionAt && action != RelayDialogAction.None)
        {
            if (action == RelayDialogAction.ConfirmYes)
            {
                if (DispatchSelectYesnoEvent(yesno))
                {
                    _relayConfirmedAt = now;
                    _nextActionAt = now + 500;
                    context.StatusLine = "已透過事件確認前往八劍士前庭，等待傳送。";
                    Service.Log.Info("[DungeonTravel] Confirmed relay SelectYesno via native ButtonClick event.");
                }
                return false;
            }

            if (action == RelayDialogAction.AdvanceTalk)
            {
                if (DispatchTalkClickEvent(talk))
                {
                    _nextActionAt = now + RelayDialogStepDelayMs;
                    context.StatusLine = "正在透過事件推進傳送 NPC 對話。";
                }
                return false;
            }
        }

        if (_relayConfirmedAt is { } confirmedAt)
        {
            if (now - confirmedAt >= TeleportTimeoutMs)
                return Fail("傳送至八劍士前庭逾時。");
            context.StatusLine = "等待傳送至八劍士前庭。";
            return false;
        }

        if (!condition.IsOccupiedInEvent && now - _relayInteractedAt >= RelayDialogRetryMs)
        {
            _relayDialogActive = false;
            _nextActionAt = now;
        }
        return false;
    }

    private static unsafe bool DispatchTalkClickEvent(AtkUnitBase* talk)
    {
        if (talk == null || !talk->IsAddonAndNodesReady())
            return false;
        var stage = AtkStage.Instance();
        if (stage == null)
            return false;

        var evt = stackalloc AtkEvent[1]
        {
            new()
            {
                Listener = (AtkEventListener*)talk,
                State = new() { StateFlags = (AtkEventStateFlags)132 },
                Target = &stage->AtkEventTarget
            }
        };
        var data = stackalloc AtkEventData[1];
        talk->ReceiveEvent(AtkEventType.MouseClick, 0, evt, data);
        return true;
    }

    private static unsafe bool DispatchSelectYesnoEvent(AtkUnitBase* yesno)
    {
        if (yesno == null || !yesno->IsAddonAndNodesReady())
            return false;
        var yesButton = ((AddonSelectYesno*)yesno)->YesButton;
        if (yesButton == null || !yesButton->IsEnabled || yesButton->AtkComponentBase.OwnerNode == null)
            return false;

        var evt = yesButton->AtkComponentBase.OwnerNode->AtkResNode.AtkEventManager.Event;
        for (int i = 0; evt != null && i < 64; i++, evt = evt->NextEvent)
        {
            if (evt->State.EventType == AtkEventType.ButtonClick)
            {
                yesno->ReceiveEvent(evt->State.EventType, (int)evt->Param, evt);
                return true;
            }
        }
        return false;
    }

    private static unsafe void CloseLingeringTalk()
    {
        if (DeepDungeonUi.TryGetTalk(out var talk) && talk != null)
        {
            talk->Close(true);
            Service.Log.Info("[DungeonTravel] Closed lingering Talk dialog after relay teleport.");
        }
    }

    private void DriveDirectWalk(Vector3 destination, string status)
    {
        if (DirectMovementController.ActiveOwner is null || DirectMovementController.ActiveOwner == _directWalk.Name)
        {
            _directWalk.DesiredPosition = destination;
            _directWalk.Enabled = true;
        }
        context.StatusLine = status;
    }

    private void ReleaseDirectWalk()
    {
        if (_directWalk.Enabled)
            _directWalk.Release();
    }

    private void ResetRelayState()
    {
        _relayDialogActive = false;
        _relayConfirmedAt = null;
        _relayDirectFallback = false;
        _loggedRelayRoute = false;
    }

    private unsafe bool UpdateTeleport(long now)
    {
        context.StatusLine = "等待傳送至地宮入口地圖。";
        if (_teleportRequestedAt is { } requestedAt)
            return now - requestedAt >= TeleportTimeoutMs
                ? Fail($"傳送後未到達地圖 {dungeon.TerritoryIdOutside}。")
                : false;

        if (now < _nextActionAt || !CanTravel())
            return false;
        _nextActionAt = now + ActionRetryMs;
        var telepo = Telepo.Instance();
        if (telepo == null)
            return false;

        telepo->UpdateAetheryteList();
        foreach (var destination in telepo->TeleportList.AsSpan())
        {
            if (destination.AetheryteId != dungeon.AetheryteId || destination.SubIndex != 0)
                continue;
            if (telepo->Teleport(destination.AetheryteId, destination.SubIndex))
            {
                _teleportRequestedAt = now;
                Service.Log.Info($"[DungeonTravel] Teleport requested: dungeon={dungeon.DungeonId}, aetheryte={dungeon.AetheryteId}, territory={dungeon.TerritoryIdOutside}");
            }
            return false;
        }
        return Fail($"尚未解鎖入口以太之光 {dungeon.AetheryteId}。");
    }

    private static unsafe bool HasMatchingEntranceAddonOpen(uint dutyDungeonId)
    {
        if (DeepDungeonUi.TryGetVisibleAddon("DeepDungeonSaveData", out var save) &&
            save != null && save->IsAddonAndNodesReady() &&
            EntryUiReader.IntAt(save, 11) == dutyDungeonId)
            return true;
        if (DeepDungeonUi.TryGetVisibleAddon("DeepDungeonMenu", out var menu) &&
            menu != null && menu->IsAddonAndNodesReady() &&
            EntryUiReader.IntAt(menu, 3) == dutyDungeonId)
            return true;
        return false;
    }

    private static bool CanTravel()
    {
        var condition = Service.Condition;
        return !condition.IsOccupiedInEvent && !condition.IsCasting && !condition[ConditionFlag.InCombat]
            && !condition[ConditionFlag.Mounting71];
    }

    private static unsafe bool CanMount()
    {
        var actions = ActionManager.Instance();
        return actions != null && actions->GetActionStatus(ActionType.GeneralAction, MountRoulette) == 0;
    }

    private static unsafe void TryMount()
    {
        var actions = ActionManager.Instance();
        if (actions != null && actions->GetActionStatus(ActionType.GeneralAction, MountRoulette) == 0)
            actions->UseAction(ActionType.GeneralAction, MountRoulette);
    }

    private bool Fail(string status)
    {
        _navigation.Cancel();
        ReleaseDirectWalk();
        context.StatusLine = status;
        context.StatusIsError = true;
        Service.Log.Warning($"[DungeonTravel] {status}");
        return false;
    }

    public void Suspend()
    {
        _movableSince = null;
        _navigation.Cancel();
        ReleaseDirectWalk();
    }

    public void Dispose()
    {
        Suspend();
        _directWalk.Dispose();
    }
}
