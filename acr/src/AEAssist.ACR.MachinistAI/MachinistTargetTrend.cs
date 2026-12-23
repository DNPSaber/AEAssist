using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>按同一对象的连续掉血估算首领收尾余量或换场后的小型敌群寿命。</summary>
internal struct MachinistTargetTrend
{
    private uint _bossHp;
    private ulong _target;
    private uint _maximum;
    private uint _initial;
    private uint _last;
    private long _startMs;
    private long _checkpointMs;
    private uint _checkpointHp;
    private long _lastHitMs;
    private long _previousHitMs;
    private long _sampleMs;
    private bool _pack;

    public void Observe(ICombatFrame frame, in EntitySnapshot target)
    {
        var now = frame.Header.SampledAtMs;
        if (now < _sampleMs)
            this = default;
        if (target.ObjectId == 0 || target.IsDummy == true || target.IsHostile != true
            || target.MaxHp is not > 0 || target.CurrentHp is not > 0 || target.CurrentHp > target.MaxHp)
        {
            _target = 0;
            return;
        }

        var hp = target.CurrentHp.Value;
        var max = target.MaxHp.Value;
        if (_target != target.ObjectId || max != _maximum || hp > _last
            || now - _sampleMs > MachinistJobFacts.BaseGcdMs)
        {
            _target = target.ObjectId;
            _maximum = max;
            ResetWindow(now, hp);
            _pack = false;
        }
        _sampleMs = now;
        if (target.IsBoss == true && now - _startMs >= MachinistJobFacts.BaseGcdMs)
            _bossHp = Math.Max(_bossHp, max);

        // 量级差只用于识别换场候选，不能单独据此扣留爆发。
        var small = max <= _bossHp / 10;
        if (!small && target.IsBoss != true)
            return;
        // 停伤后第一击不能让旧斜率复活。小怪仍使用自己的短窗，首领识别所需的最大血量保留。
        if (!small && now - _lastHitMs >= MachinistJobFacts.BaseGcdMs)
        {
            ResetWindow(now, hp);
            return;
        }
        if (small && !_pack)
        {
            foreach (ref readonly var other in frame.Entities.Span)
            {
                if (other.ObjectId == _target || other.IsHostile != true || other.IsTargetable != true
                    || other.IsDead == true || other.IsDummy == true || other.MaxHp is not > 0
                    || other.MaxHp > _bossHp / 10)
                    continue;
                _pack = true;
                break;
            }
        }
        // 首领保留至少一个完整野火窗，短命敌群每半窗轮换基点。
        var interval = small ? MachinistJobFacts.WildfireDurationMs / 2 : MachinistJobFacts.WildfireDurationMs;
        if (now - _checkpointMs >= interval)
        {
            _startMs = _checkpointMs;
            _initial = _checkpointHp;
            _checkpointMs = now;
            _checkpointHp = hp;
        }
        if (hp < _last)
        {
            _previousHitMs = _lastHitMs;
            _lastHitMs = now;
            _last = hp;
        }
    }

    private void ResetWindow(long now, uint hp)
    {
        _initial = _last = _checkpointHp = hp;
        _startMs = _checkpointMs = _lastHitMs = _previousHitMs = now;
    }

    // 只用于留热，不据此宣告终战或提前倾泻其他资源。
    public readonly long? BossRemainingMs(ICombatFrame frame, ulong objectId)
    {
        var now = frame.Header.SampledAtMs;
        var elapsed = now - _startMs;
        if (_maximum <= _bossHp / 10 || objectId != _target || _sampleMs != now || _previousHitMs <= _startMs
            || elapsed < MachinistJobFacts.WildfireDurationMs || now - _lastHitMs >= MachinistJobFacts.BaseGcdMs
            || _last >= _initial)
            return null;

        // 范围攻击命中数不能证明是单首领。第二首领暂时不可选中或处于射程外时也不能推定终战。
        foreach (ref readonly var other in frame.Entities.Span)
        {
            if (other.ObjectId != _target && other.IsHostile == true && other.IsDead != true
                && other.IsDummy != true && (other.IsBoss == true || other.IsTargetable == true))
                return null;
        }
        return _last * elapsed / (_initial - _last);
    }

    // 同对象连续两次掉血后才采用趋势。每次插入复查，超过一拍未掉血就放行。
    public readonly bool MayExpireBefore(ulong objectId, long now, long requiredMs, long extraHp)
    {
        var elapsed = now - _startMs;
        return _pack && _previousHitMs > _startMs && objectId == _target && now == _sampleMs
            && elapsed >= MachinistJobFacts.BaseGcdMs / 2
            && now - _lastHitMs < MachinistJobFacts.BaseGcdMs
            && (_last + extraHp) * elapsed < (_initial - _last) * requiredMs;
    }
}
