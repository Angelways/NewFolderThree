using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using global::Dalamud.Plugin.Ipc;

namespace Gameplay.Dalamud.World
{
    public enum NavProviderKind
    {
        None = 0,
        Navex = 1,
        MappingTheRealm = 2,
        VNavmesh = 3,
    }

    public static class NavProviderPriorityPolicy
    {
        /// <summary>
        /// Strict navigation provider priority when multiple plugins coexist:
        /// 1. Navex  2. MappingTheRealm  3. vnavmesh
        /// </summary>
        public static NavProviderKind SelectReady(bool navexReady, bool mappingTheRealmReady, bool vnavmeshReady) =>
            navexReady ? NavProviderKind.Navex
            : mappingTheRealmReady ? NavProviderKind.MappingTheRealm
            : vnavmeshReady ? NavProviderKind.VNavmesh
            : NavProviderKind.None;

        public static NavProviderKind SelectRegistered(bool navexRegistered, bool mappingTheRealmRegistered, bool vnavmeshRegistered) =>
            navexRegistered ? NavProviderKind.Navex
            : mappingTheRealmRegistered ? NavProviderKind.MappingTheRealm
            : vnavmeshRegistered ? NavProviderKind.VNavmesh
            : NavProviderKind.None;
    }

    // Unified navigation IPC adapter supporting Navex > MappingTheRealm > vnavmesh in priority order.
    public static class VNav
    {
        // Navex.Core.Navigation.Enums.NavigationMode
        private const int NavexModeHybrid = 0;
        private const int NavexModeGround = 1;

        // Navex.Runtime.NavigationPlanState
        private const int NavexStatePlanning = 1;
        private const int NavexStateReady = 2;
        private const int NavexStateMoving = 3;
        private const int NavexStatePaused = 4;

        private static readonly object _stateLock = new();
        private static NavProviderKind _lastDispatchedProvider = NavProviderKind.None;
        private static ulong _lastNavexPlanId;
        private static float _desiredTolerance = 0.25f;

        public static NavProviderKind ActiveProvider
        {
            get
            {
                var ready = SelectReadyProvider();
                return ready != NavProviderKind.None ? ready : SelectRegisteredProvider();
            }
        }

        public static bool NavmeshReady()
        {
            try
            {
                return SelectReadyProvider() != NavProviderKind.None;
            }
            catch
            {
                return false;
            }
        }

        private static NavProviderKind SelectReadyProvider() =>
            NavProviderPriorityPolicy.SelectReady(
                IsNavexReady(),
                IsMappingTheRealmReady(),
                IsVNavmeshReady());

        private static NavProviderKind SelectRegisteredProvider() =>
            NavProviderPriorityPolicy.SelectRegistered(
                IsNavexRegistered(),
                IsMappingTheRealmRegistered(),
                IsVNavmeshRegistered());

        #region Navex IPC helpers

        private static bool IsNavexRegistered()
        {
            try
            {
                var isReady = Service.PluginInterface.GetIpcSubscriber<bool>("Navex.Nav.IsReady");
                var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, int, float, ulong>("Navex.Move.To");
                return isReady.HasFunction && moveTo.HasFunction;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsNavexReady()
        {
            try
            {
                var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, int, float, ulong>("Navex.Move.To");
                if (!moveTo.HasFunction) return false;
                var isReady = Service.PluginInterface.GetIpcSubscriber<bool>("Navex.Nav.IsReady");
                if (isReady.HasFunction && isReady.InvokeFunc()) return true;
                var isGroundReady = Service.PluginInterface.GetIpcSubscriber<bool>("Navex.Nav.IsGroundReady");
                return isGroundReady.HasFunction && isGroundReady.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static ulong GetNavexCurrentPlanId()
        {
            try
            {
                var cur = Service.PluginInterface.GetIpcSubscriber<ulong>("Navex.Move.CurrentPlanID");
                return cur.HasFunction ? cur.InvokeFunc() : 0UL;
            }
            catch
            {
                return 0UL;
            }
        }

        private static bool TryGetNavexPlanInfo(
            ulong planId,
            out (int State, int PathStatus, int CurrentStep, int TotalSteps, int CurrentAction, Vector3? Destination, List<Vector3> Waypoints) info)
        {
            info = default;
            if (planId == 0UL) return false;
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<ulong, (int, int, int, int, int, Vector3?, List<Vector3>)>("Navex.Plan.GetInfo");
                if (!sub.HasFunction) return false;
                info = sub.InvokeFunc(planId);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsNavexPathfindInProgress()
        {
            ulong planId = GetNavexCurrentPlanId();
            if (planId == 0UL)
            {
                lock (_stateLock) planId = _lastNavexPlanId;
            }
            return TryGetNavexPlanInfo(planId, out var info) && info.State == NavexStatePlanning;
        }

        private static bool IsNavexRunning()
        {
            ulong planId = GetNavexCurrentPlanId();
            if (planId == 0UL) return false;
            if (TryGetNavexPlanInfo(planId, out var info))
                return info.State is NavexStateMoving or NavexStateReady or NavexStatePaused;
            return true;
        }

        private static int GetNavexNumWaypoints()
        {
            ulong planId = GetNavexCurrentPlanId();
            if (planId == 0UL) return 0;
            if (!TryGetNavexPlanInfo(planId, out var info)) return 1;
            if (info.State is not (NavexStatePlanning or NavexStateReady or NavexStateMoving or NavexStatePaused))
                return 0;
            int byList = info.Waypoints?.Count ?? 0;
            int bySteps = Math.Max(0, info.TotalSteps - info.CurrentStep);
            return Math.Max(byList, bySteps);
        }

        private static void StopProviderQuietly(NavProviderKind provider)
        {
            try
            {
                switch (provider)
                {
                    case NavProviderKind.Navex:
                        if (IsNavexRegistered()) StopNavex();
                        break;
                    case NavProviderKind.MappingTheRealm:
                        if (IsMappingTheRealmRegistered()) StopMappingTheRealm();
                        break;
                    case NavProviderKind.VNavmesh:
                        if (IsVNavmeshRegistered()) StopVNavmesh();
                        break;
                }
            }
            catch { }
        }

        private static void StopPreviousProviderIfSwitching(NavProviderKind nextProvider)
        {
            NavProviderKind prev;
            lock (_stateLock) prev = _lastDispatchedProvider;
            if (prev != NavProviderKind.None && prev != nextProvider)
                StopProviderQuietly(prev);
        }

        private static void ReleaseNavexPlanQuietly(ulong planId)
        {
            if (planId == 0UL) return;
            try
            {
                var release = Service.PluginInterface.GetIpcSubscriber<ulong, object>("Navex.Plan.Release");
                if (release.HasAction) release.InvokeAction(planId);
            }
            catch { }
        }

        private static bool DispatchNavexMoveTo(Vector3 dest, bool fly)
        {
            var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, int, float, ulong>("Navex.Move.To");
            if (!moveTo.HasFunction) return false;
            StopPreviousProviderIfSwitching(NavProviderKind.Navex);
            int mode = fly ? NavexModeHybrid : NavexModeGround;
            float tol;
            lock (_stateLock) tol = MathF.Max(0f, _desiredTolerance);
            ulong planId = moveTo.InvokeFunc(dest, mode, tol);
            if (planId == 0UL) return false;
            ulong previousPlanId;
            lock (_stateLock)
            {
                previousPlanId = _lastNavexPlanId;
                _lastDispatchedProvider = NavProviderKind.Navex;
                _lastNavexPlanId = planId;
            }
            if (previousPlanId != 0UL && previousPlanId != planId)
                ReleaseNavexPlanQuietly(previousPlanId);
            return true;
        }

        private static bool StopNavex()
        {
            bool handled = false;
            try
            {
                var stop = Service.PluginInterface.GetIpcSubscriber<object>("Navex.Move.Stop");
                if (stop.HasAction)
                {
                    stop.InvokeAction();
                    handled = true;
                }
            }
            catch (Exception ex)
            {
                Service.Log.Debug($"[nav] Navex.Move.Stop failed: {ex.Message}");
            }

            ulong pendingPlan;
            lock (_stateLock)
            {
                pendingPlan = _lastNavexPlanId;
                _lastNavexPlanId = 0UL;
            }
            if (pendingPlan != 0UL)
            {
                try
                {
                    var cancel = Service.PluginInterface.GetIpcSubscriber<ulong, bool>("Navex.Plan.Cancel");
                    if (cancel.HasFunction)
                    {
                        cancel.InvokeFunc(pendingPlan);
                        handled = true;
                    }
                }
                catch { }
                ReleaseNavexPlanQuietly(pendingPlan);
            }
            return handled;
        }

        private static bool TryNavexNearestPoint(Vector3 pos, float halfExtentXZ, float halfExtentY, out Vector3? result)
        {
            result = null;
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<Vector3, Vector3, Vector3?>("Navex.Query.Ground.NearestPoint");
                if (!sub.HasFunction) return false;
                result = sub.InvokeFunc(pos, new Vector3(halfExtentXZ, halfExtentY, halfExtentXZ));
                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region MappingTheRealm IPC helpers

        private static bool IsMappingTheRealmRegistered()
        {
            try
            {
                var isReady = Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsReady");
                var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, bool, Task>("MappingTheRealm.MoveTo");
                return isReady.HasFunction && moveTo.HasFunction;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsMappingTheRealmReady()
        {
            try
            {
                var isReady = Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsReady");
                if (!isReady.HasFunction) return false;
                var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, bool, Task>("MappingTheRealm.MoveTo");
                return moveTo.HasFunction && isReady.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static bool IsMappingTheRealmPathfinding()
        {
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathfinding");
                return sub.HasFunction && sub.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static bool IsMappingTheRealmRunning()
        {
            try
            {
                var moving = Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsMoving");
                if (moving.HasFunction && moving.InvokeFunc()) return true;
                var pathing = Service.PluginInterface.GetIpcSubscriber<bool>("MappingTheRealm.IsPathing");
                return pathing.HasFunction && pathing.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static bool DispatchMappingTheRealmMoveTo(Vector3 dest, bool fly)
        {
            var moveTo = Service.PluginInterface.GetIpcSubscriber<Vector3, bool, Task>("MappingTheRealm.MoveTo");
            if (!moveTo.HasFunction) return false;

            StopPreviousProviderIfSwitching(NavProviderKind.MappingTheRealm);

            // MappingTheRealm rejects a new MoveTo while an existing route is still active.
            if (IsMappingTheRealmRunning() || IsMappingTheRealmPathfinding())
                StopMappingTheRealm();

            Task task = moveTo.InvokeFunc(dest, fly);
            if (task == null) return false;
            _ = task.ContinueWith(
                static t => _ = t.Exception,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            if (task.IsFaulted || task.IsCanceled) return false;

            lock (_stateLock) _lastDispatchedProvider = NavProviderKind.MappingTheRealm;
            return true;
        }

        private static bool StopMappingTheRealm()
        {
            try
            {
                var stop = Service.PluginInterface.GetIpcSubscriber<object>("MappingTheRealm.Stop");
                if (stop.HasAction)
                {
                    stop.InvokeAction();
                    return true;
                }
            }
            catch (Exception ex)
            {
                Service.Log.Debug($"[nav] MappingTheRealm.Stop failed: {ex.Message}");
            }
            return false;
        }

        private static bool TryMappingTheRealmNearestPoint(Vector3 pos, float halfExtentXZ, float halfExtentY, out Vector3? result)
        {
            result = null;
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("MappingTheRealm.GetNearestPointOnMesh");
                if (!sub.HasFunction) return false;
                result = sub.InvokeFunc(pos, halfExtentXZ, halfExtentY);
                return true;
            }
            catch
            {
                return false;
            }
        }

        #endregion

        #region vnavmesh IPC helpers

        private static ICallGateSubscriber<T1, T2, object>? TryGetActionAny<T1, T2>(params string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var s = Service.PluginInterface.GetIpcSubscriber<T1, T2, object>(n);
                    if (s.HasAction) return s;
                }
                catch { }
            }
            return null;
        }

        private static ICallGateSubscriber<object>? TryGetActionAny(params string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var s = Service.PluginInterface.GetIpcSubscriber<object>(n);
                    if (s.HasAction) return s;
                }
                catch { }
            }
            return null;
        }

        private static ICallGateSubscriber<T1, T2, TRet>? TryGetFuncAny<T1, T2, TRet>(params string[] names)
        {
            foreach (var n in names)
            {
                try
                {
                    var s = Service.PluginInterface.GetIpcSubscriber<T1, T2, TRet>(n);
                    if (s.HasFunction) return s;
                }
                catch { }
            }
            return null;
        }

        private static ICallGateSubscriber<bool>? TryGetVNavIsReady()
        {
            try
            {
                var s = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Nav.IsReady");
                if (s.HasFunction) return s;
            }
            catch { }
            try
            {
                var s2 = Service.PluginInterface.GetIpcSubscriber<bool>("vnav.Nav.IsReady");
                if (s2.HasFunction) return s2;
            }
            catch { }
            return null;
        }

        private static bool IsVNavmeshRegistered() => TryGetVNavIsReady() != null;

        private static bool IsVNavmeshReady()
        {
            try
            {
                var isReady = TryGetVNavIsReady();
                return isReady?.HasFunction == true && isReady.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static bool IsVNavmeshPathfindInProgress()
        {
            try
            {
                var ipc = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.SimpleMove.PathfindInProgress");
                if (ipc?.HasFunction == true) return ipc.InvokeFunc();
                var ipc2 = Service.PluginInterface.GetIpcSubscriber<bool>("vnav.SimpleMove.PathfindInProgress");
                return ipc2?.HasFunction == true && ipc2.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static bool IsVNavmeshRunning()
        {
            try
            {
                var ipc = Service.PluginInterface.GetIpcSubscriber<bool>("vnavmesh.Path.IsRunning");
                if (ipc?.HasFunction == true) return ipc.InvokeFunc();
                var ipc2 = Service.PluginInterface.GetIpcSubscriber<bool>("vnav.Path.IsRunning");
                return ipc2?.HasFunction == true && ipc2.InvokeFunc();
            }
            catch
            {
                return false;
            }
        }

        private static int GetVNavmeshNumWaypoints()
        {
            try
            {
                var ipc = Service.PluginInterface.GetIpcSubscriber<int>("vnavmesh.Path.NumWaypoints");
                if (ipc?.HasFunction == true) return ipc.InvokeFunc();
                var ipc2 = Service.PluginInterface.GetIpcSubscriber<int>("vnav.Path.NumWaypoints");
                return ipc2?.HasFunction == true ? ipc2.InvokeFunc() : 0;
            }
            catch
            {
                return 0;
            }
        }

        private static void ApplyVNavmeshTolerance(float tolerance)
        {
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<float, object>("vnavmesh.Path.SetTolerance");
                if (sub.HasAction) sub.InvokeAction(tolerance);
            }
            catch { }
        }

        private static bool DispatchVNavmeshMoveTo(Vector3 dest, bool fly)
        {
            var ipcFunc = TryGetFuncAny<Vector3, bool, bool>(
                "vnavmesh.SimpleMove.PathfindAndMoveTo",
                "vnav.SimpleMove.PathfindAndMoveTo",
                "vnavmesh.Nav.PathfindAndMoveTo",
                "vnav.Nav.PathfindAndMoveTo");

            var ipcAction = ipcFunc == null
                ? TryGetActionAny<Vector3, bool>(
                    "vnavmesh.SimpleMove.PathfindAndMoveTo",
                    "vnav.SimpleMove.PathfindAndMoveTo",
                    "vnavmesh.Nav.PathfindAndMoveTo",
                    "vnav.Nav.PathfindAndMoveTo")
                : null;

            if (ipcFunc == null && ipcAction == null)
                return false;

            StopPreviousProviderIfSwitching(NavProviderKind.VNavmesh);

            float tol;
            lock (_stateLock) tol = MathF.Max(0f, _desiredTolerance);
            ApplyVNavmeshTolerance(tol);

            bool started;
            if (ipcFunc != null)
            {
                started = ipcFunc.InvokeFunc(dest, fly);
            }
            else
            {
                ipcAction!.InvokeAction(dest, fly);
                started = true;
            }

            if (started)
                lock (_stateLock) _lastDispatchedProvider = NavProviderKind.VNavmesh;
            return started;
        }

        private static bool CancelAllVNavmesh()
        {
            var ipc = TryGetActionAny("vnavmesh.Nav.PathfindCancelAll", "vnav.Nav.PathfindCancelAll");
            if (ipc != null)
            {
                ipc.InvokeAction();
                return true;
            }
            return StopVNavmesh();
        }

        private static bool StopVNavmesh()
        {
            var stop = TryGetActionAny("vnavmesh.Path.Stop", "vnav.Path.Stop");
            if (stop != null)
            {
                stop.InvokeAction();
                return true;
            }
            return false;
        }

        private static bool TryVNavmeshNearestPoint(Vector3 pos, float halfExtentXZ, float halfExtentY, out Vector3? result)
        {
            result = null;
            try
            {
                var sub = Service.PluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnavmesh.Query.Mesh.NearestPoint");
                if (sub.HasFunction)
                {
                    result = sub.InvokeFunc(pos, halfExtentXZ, halfExtentY);
                    return true;
                }
                var legacy = Service.PluginInterface.GetIpcSubscriber<Vector3, float, float, Vector3?>("vnav.Query.Mesh.NearestPoint");
                if (legacy.HasFunction)
                {
                    result = legacy.InvokeFunc(pos, halfExtentXZ, halfExtentY);
                    return true;
                }
            }
            catch { }
            return false;
        }

        #endregion

        public static class Query
        {
            /// <summary>
            /// Finds the nearest point on the navigation mesh using strict provider priority:
            /// Navex -> MappingTheRealm -> vnavmesh.
            /// </summary>
            public static Vector3? NearestPoint(Vector3 position, float halfExtentXZ, float halfExtentY)
            {
                if (IsNavexReady() && TryNavexNearestPoint(position, halfExtentXZ, halfExtentY, out var navexPt))
                    return navexPt;
                if (IsMappingTheRealmReady() && TryMappingTheRealmNearestPoint(position, halfExtentXZ, halfExtentY, out var mtrPt))
                    return mtrPt;
                if (IsVNavmeshReady() && TryVNavmeshNearestPoint(position, halfExtentXZ, halfExtentY, out var vnavPt))
                    return vnavPt;

                // Fallback to any registered provider even if IsReady is transiently false
                if (TryNavexNearestPoint(position, halfExtentXZ, halfExtentY, out navexPt))
                    return navexPt;
                if (TryMappingTheRealmNearestPoint(position, halfExtentXZ, halfExtentY, out mtrPt))
                    return mtrPt;
                if (TryVNavmeshNearestPoint(position, halfExtentXZ, halfExtentY, out vnavPt))
                    return vnavPt;

                return null;
            }
        }

        public static class SimpleMove
        {
            /// <summary>
            /// True while an async pathfind is in progress on the active navigation provider.
            /// </summary>
            public static bool PathfindInProgress()
            {
                try
                {
                    NavProviderKind provider;
                    lock (_stateLock) provider = _lastDispatchedProvider;
                    if (provider == NavProviderKind.None)
                        provider = SelectRegisteredProvider();

                    return provider switch
                    {
                        NavProviderKind.Navex => IsNavexPathfindInProgress(),
                        NavProviderKind.MappingTheRealm => IsMappingTheRealmPathfinding(),
                        NavProviderKind.VNavmesh => IsVNavmeshPathfindInProgress(),
                        _ => false
                    };
                }
                catch
                {
                    return false;
                }
            }

            public static bool PathfindAndMoveTo(Vector3 dest, bool fly = false)
            {
                if (VNavSession.NavigationOwnsMovement) return false;
                var started = DispatchMove(dest, fly);
                VNavSession.RecordDispatch(started);
                return started;
            }

            private static bool DispatchMove(Vector3 dest, bool fly)
            {
                // Strict priority when coexisting: Navex > MappingTheRealm > vnavmesh
                try
                {
                    if (IsNavexReady() && DispatchNavexMoveTo(dest, fly))
                        return true;
                }
                catch (Exception ex)
                {
                    Service.Log.Debug($"[nav] Navex MoveTo failed, falling back: {ex.Message}");
                }

                try
                {
                    if (IsMappingTheRealmReady() && DispatchMappingTheRealmMoveTo(dest, fly))
                        return true;
                }
                catch (Exception ex)
                {
                    Service.Log.Debug($"[nav] MappingTheRealm MoveTo failed, falling back: {ex.Message}");
                }

                try
                {
                    if (IsVNavmeshReady() && DispatchVNavmeshMoveTo(dest, fly))
                        return true;
                }
                catch (Exception ex)
                {
                    Service.Log.Debug($"[nav] vnavmesh MoveTo failed: {ex.Message}");
                }

                Service.Log.Debug("[nav] No ready navigation provider (Navex / MappingTheRealm / vnavmesh) accepted PathfindAndMoveTo.");
                return false;
            }
        }

        public static class Nav
        {
            public static void PathfindCancelAll()
            {
                try
                {
                    bool anyHandled = false;
                    if (IsNavexRegistered()) anyHandled |= StopNavex();
                    if (IsMappingTheRealmRegistered()) anyHandled |= StopMappingTheRealm();
                    if (IsVNavmeshRegistered()) anyHandled |= CancelAllVNavmesh();

                    if (!anyHandled)
                        throw new InvalidOperationException("No navigation provider cancel IPC is available (Navex / MappingTheRealm / vnavmesh).");
                }
                catch (Exception ex)
                {
                    Service.Log.Error(ex, "[nav] Nav.PathfindCancelAll failed");
                    throw;
                }
            }
        }

        public static class Path
        {
            public static void SetTolerance(float tolerance)
            {
                float safe = float.IsFinite(tolerance) ? MathF.Max(0f, tolerance) : 0.25f;
                lock (_stateLock) _desiredTolerance = safe;
                if (SelectReadyProvider() == NavProviderKind.VNavmesh ||
                    (!IsNavexRegistered() && !IsMappingTheRealmRegistered() && IsVNavmeshRegistered()))
                {
                    ApplyVNavmeshTolerance(safe);
                }
            }

            /// <summary>
            /// Stops current path following on the active provider (and any other running provider).
            /// </summary>
            public static void Stop()
            {
                try
                {
                    NavProviderKind last;
                    lock (_stateLock) last = _lastDispatchedProvider;

                    bool anyHandled = false;
                    if (IsNavexRegistered() && (last == NavProviderKind.Navex || IsNavexRunning() || IsNavexPathfindInProgress() || last == NavProviderKind.None))
                        anyHandled |= StopNavex();
                    if (IsMappingTheRealmRegistered() && (last == NavProviderKind.MappingTheRealm || IsMappingTheRealmRunning() || IsMappingTheRealmPathfinding() || last == NavProviderKind.None))
                        anyHandled |= StopMappingTheRealm();
                    if (IsVNavmeshRegistered() && (last == NavProviderKind.VNavmesh || IsVNavmeshRunning() || IsVNavmeshPathfindInProgress() || last == NavProviderKind.None))
                        anyHandled |= StopVNavmesh();

                    // If last dispatched provider wasn't stopped yet, stop any registered provider in priority order
                    if (!anyHandled)
                    {
                        if (IsNavexRegistered()) anyHandled |= StopNavex();
                        else if (IsMappingTheRealmRegistered()) anyHandled |= StopMappingTheRealm();
                        else if (IsVNavmeshRegistered()) anyHandled |= StopVNavmesh();
                    }

                    if (!anyHandled)
                        throw new InvalidOperationException("No navigation provider stop IPC is available (Navex / MappingTheRealm / vnavmesh).");
                }
                catch (Exception ex)
                {
                    Service.Log.Error(ex, "[nav] Path.Stop failed");
                    throw;
                }
            }

            /// <summary>
            /// Checks if the active navigation provider (or any higher-priority provider) is currently following a path.
            /// </summary>
            public static bool IsRunning()
            {
                try
                {
                    if (IsNavexRegistered() && IsNavexRunning()) return true;
                    if (IsMappingTheRealmRegistered() && IsMappingTheRealmRunning()) return true;
                    if (IsVNavmeshRegistered() && IsVNavmeshRunning()) return true;
                    return false;
                }
                catch
                {
                    return false;
                }
            }

            /// <summary>
            /// Gets the number of remaining waypoints in the active path.
            /// </summary>
            public static int NumWaypoints()
            {
                try
                {
                    if (IsNavexRegistered())
                    {
                        int n = GetNavexNumWaypoints();
                        if (n > 0) return n;
                    }
                    if (IsMappingTheRealmRegistered() && IsMappingTheRealmRunning())
                        return 1;
                    if (IsVNavmeshRegistered())
                    {
                        int n = GetVNavmeshNumWaypoints();
                        if (n > 0) return n;
                    }
                    return 0;
                }
                catch
                {
                    return 0;
                }
            }
        }
    }
}
