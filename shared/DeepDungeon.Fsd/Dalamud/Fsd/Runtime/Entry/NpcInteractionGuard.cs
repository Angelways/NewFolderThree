using PreEcho;
using DeepDungeon.Fsd.Core;
using NativeActionManager = FFXIVClientStructs.FFXIV.Client.Game.ActionManager;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using global::Dalamud.Game.ClientState.Objects.Types;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace DeepDungeon.Fsd.Dalamud.Runtime.Entry
{
	internal static class NpcInteractionGuard
	{
		public static readonly NavigationRange InteractionRange = new(5.5f, NavigationDistanceMetric.Spatial);
        public static float MaxInteractDistance => InteractionRange.Radius;
		private const long FacingRetryResetMs = 3_000;
		private static ulong _facingTargetObjectId;
		private static int _facingTurnAttempts;
		private static long _lastFacingTurnAt;

		public static unsafe bool TryInteract(uint baseId, string statusPrefix, out string status, bool requireFacing = false)
		{
			status = $"{statusPrefix}: locating NPC";
			var npc = FindByBaseId(baseId);
			if (npc == null)
			{
				status = $"{statusPrefix}: NPC not found, waiting for load...";
				return false;
			}

			var player = Service.LocalPlayer;
			if (player == null)
			{
				status = $"{statusPrefix}: waiting for player";
				return false;
			}

			var distance = InteractionRange.Distance(player.Position, npc.Position);
			if (!InteractionRange.Contains(player.Position, npc.Position))
			{
				status = $"{statusPrefix}: NPC too far ({distance:F1}m); move near entry NPC";
				return false;
			}

			var ts = TargetSystem.Instance();
			if (ts == null)
			{
				status = $"{statusPrefix}: target system unavailable";
				return false;
			}

			if (requireFacing)
			{
				if (!npc.IsTargetable || player.IsDead || player.IsCasting)
				{
					status = "等待角色與入口 NPC 可互動。";
					return false;
				}

				var point = npc.Position;
				var action = EntranceFacingPolicy.Decide(player.Position, player.Rotation, point, out float desired);
				if (action == EntranceFacingAction.Wait)
				{
					status = "等待確認入口 NPC 的方向。";
					return false;
				}
				if (action == EntranceFacingAction.Turn)
				{
					long now = Environment.TickCount64;
					if (_facingTargetObjectId != npc.GameObjectId || now - _lastFacingTurnAt > FacingRetryResetMs)
					{
						_facingTargetObjectId = npc.GameObjectId;
						_facingTurnAttempts = 0;
					}

					var manager = NativeActionManager.Instance();
					if (manager != null)
					{
						manager->AutoFaceTargetPosition(&point);
						((NativeGameObject*)player.Address)->SetRotation(desired);
					}

					if (!EntranceFacingPolicy.ShouldProceedAfterTurnAttempts(_facingTurnAttempts))
					{
						_facingTurnAttempts++;
						_lastFacingTurnAt = now;
						// Re-read the live rotation and NPC on the next update before interacting.
						status = "正在面向入口 NPC，等待確認方向。";
						return false;
					}

					// Bounded fallback: if background/game settings prevent rotation from sticking
					// (e.g. AutoFaceTargetOnAction disabled or unfocused low-FPS overwrite), proceed
					// to target and interact rather than spinning indefinitely without selecting the NPC.
					_facingTurnAttempts = 0;
					_lastFacingTurnAt = 0;
				}
				else
				{
					_facingTurnAttempts = 0;
					_lastFacingTurnAt = 0;
				}
			}

			var target = (NativeGameObject*)npc.Address;
			if (ts->Target != target)
				ts->Target = target;

			ts->InteractWithObject(target);
			status = $"{statusPrefix}: interacted with NPC";
			return true;
		}

		internal static IGameObject? FindByBaseId(uint baseId)
		{
			foreach (var obj in Service.GameObjects)
			{
				if (obj != null && obj.BaseId == baseId)
					return obj;
			}

			return null;
		}
	}
}
