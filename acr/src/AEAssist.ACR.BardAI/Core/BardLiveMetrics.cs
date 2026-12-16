using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>诗人调试面板与事实发布共用的轻量化实时标量快照（纯值类型，零堆分配）。</summary>
public readonly record struct BardLiveMetrics(
    BardSong ActiveSong,
    long SongRemainingMs,
    byte SoulVoice,
    byte Repertoire,
    int CodaCount,
    long RagingRemainingMs,
    long BattleVoiceRemainingMs,
    long RadiantFinaleRemainingMs,
    long RagingCooldownMs,
    bool HasPrimaryTarget,
    long PrimaryCausticRemainingMs,
    long PrimaryStormRemainingMs,
    bool HasSecondaryDotTarget,
    long SecondaryCausticRemainingMs,
    long SecondaryStormRemainingMs)
{
    /// <summary>当前是否处于任一爆发增伤窗口内。</summary>
    public bool InBurst => RagingRemainingMs > 0 || BattleVoiceRemainingMs > 0 || RadiantFinaleRemainingMs > 0;

    /// <summary>玩家阵亡时清空自身战歌、量谱与爆发读数（保留目标观测状态）。</summary>
    public BardLiveMetrics WithoutPlayerState() => this with
    {
        ActiveSong = BardSong.None,
        SongRemainingMs = 0,
        SoulVoice = 0,
        Repertoire = 0,
        CodaCount = 0,
        RagingRemainingMs = 0,
        BattleVoiceRemainingMs = 0,
        RadiantFinaleRemainingMs = 0,
        RagingCooldownMs = 0,
    };
}
