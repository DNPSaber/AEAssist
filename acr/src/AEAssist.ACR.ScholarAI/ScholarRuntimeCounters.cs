namespace AEAssist.ACR.ScholarAI;

/// <summary>学者单场战斗的轻量决策计数：能量吸收/以太治疗技使用次数与「储备拦下倾泻」的连续片段数。</summary>
internal sealed class ScholarRuntimeCounters
{
    private bool _reserveBlockedLatched;

    public int EnergyDrainDecisions { get; private set; }
    public int AetherflowHealDecisions { get; private set; }
    public int ReserveBlockedEpisodes { get; private set; }

    public void Reset()
    {
        EnergyDrainDecisions = 0;
        AetherflowHealDecisions = 0;
        ReserveBlockedEpisodes = 0;
        _reserveBlockedLatched = false;
    }

    public void CountEnergyDrain() => EnergyDrainDecisions++;

    public void CountAetherflowHeal() => AetherflowHealDecisions++;

    /// <summary>按连续片段计数：从「不被拦」进入「被储备拦下」时 +1，回到不被拦后重新统计。</summary>
    public void ObserveReserveBlock(bool blocked)
    {
        if (blocked && !_reserveBlockedLatched)
            ReserveBlockedEpisodes++;
        _reserveBlockedLatched = blocked;
    }
}
