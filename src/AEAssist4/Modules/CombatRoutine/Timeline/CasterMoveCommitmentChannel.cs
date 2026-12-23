using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 读条职业 ACR 向宿主发布移动承诺的零分配单线程叶节点通道（无构造依赖，避免宿主 DI 循环依赖）。
/// </summary>
[Service(typeof(ICasterMoveCommitmentChannel))]
public sealed class CasterMoveCommitmentChannel : ICasterMoveCommitmentChannel
{
    /// <summary>承诺过期时长（毫秒）；超过该窗口视为陈旧样本并自动清空。</summary>
    public const long DefaultStalenessTimeoutMs = 500L;

    private CasterMoveCommitment _latest;
    private long _sampledAtMs = long.MinValue;
    private bool _hasCommitment;

    /// <inheritdoc />
    public void Publish(in CasterMoveCommitment commitment, long sampledAtMs)
    {
        if (!commitment.IsValid)
        {
            Clear();
            return;
        }

        _latest = commitment;
        _sampledAtMs = sampledAtMs;
        _hasCommitment = true;
    }

    /// <inheritdoc />
    public bool TryGetLatest(long nowMs, out CasterMoveCommitment commitment)
    {
        if (!_hasCommitment || !_latest.IsValid)
        {
            commitment = default;
            return false;
        }

        var ageMs = nowMs - _sampledAtMs;
        if (ageMs < 0L)
        {
            commitment = default;
            return false;
        }

        if (ageMs > DefaultStalenessTimeoutMs)
        {
            Clear();
            commitment = default;
            return false;
        }

        commitment = _latest;
        return true;
    }

    /// <inheritdoc />
    public void Clear()
    {
        _latest = default;
        _sampledAtMs = long.MinValue;
        _hasCommitment = false;
    }
}
