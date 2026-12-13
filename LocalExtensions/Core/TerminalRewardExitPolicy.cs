namespace DeepDungeon.Fsd.Core;

public static class TerminalRewardExitPolicy
{
    public static bool TryGetExitBaseId(uint dungeonId, int floor, out uint baseId)
    {
        baseId = TerminalRewardRoom.Find(dungeonId, floor) != null ||
            ResultAltarPolicy.TryGet(dungeonId, floor, out _)
            ? ResultAltarPolicy.ExitBaseId
            : 0;
        return baseId != 0;
    }
}
