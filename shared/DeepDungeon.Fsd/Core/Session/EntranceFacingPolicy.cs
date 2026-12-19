using System.Numerics;

namespace DeepDungeon.Fsd.Core;

public enum EntranceFacingAction { Wait, Turn, Interact }

public static class EntranceFacingPolicy
{
    // A small tolerance avoids repeated turns due to rotation quantization.
    private const float Tolerance = 5 * MathF.PI / 180;
    public const int MaxUnconvergedTurnAttempts = 5;

    public static bool ShouldProceedAfterTurnAttempts(int consecutiveAttempts) =>
        consecutiveAttempts >= MaxUnconvergedTurnAttempts;

    public static EntranceFacingAction Decide(Vector3 player, float rotation, Vector3 npc, out float desired)
    {
        desired = 0;
        var delta = npc - player;
        if (!float.IsFinite(rotation) || !float.IsFinite(delta.X) || !float.IsFinite(delta.Z) ||
            delta.X == 0 && delta.Z == 0)
            return EntranceFacingAction.Wait;

        desired = MathF.Atan2(delta.X, delta.Z);
        float error = MathF.IEEERemainder(desired - rotation, MathF.Tau);
        return MathF.Abs(error) <= Tolerance ? EntranceFacingAction.Interact : EntranceFacingAction.Turn;
    }
}
