namespace AEAssist4.DutyFlow;

/// <summary>背包与所属军团军票的同帧快照。</summary>
public readonly record struct DutyLoopSnapshot(int FreeSlots, int Seals, int MaxSeals);

/// <summary>每次提交后必须由宿主确认的维护动作。</summary>
public enum DutyLoopAction
{
    TurnIn,
    Exchange,
    ExtractMateria,
    // CrossSort V2 的 3 已保留给旧操作，不再发送。
    Desynthesize = 4,
    Restock = 5,
    StoreToFreeSlots = 6
}

/// <summary>循环战备端口。Start 仅调用一次，返回等待后只通过 Poll 验证结果。</summary>
public interface IDutyLoopPort
{
    /// <summary>依赖心跳或会自行推进的外部任务不能冻结，暂停时必须停止并人工复核。</summary>
    bool CancelOnPause => false;
    bool TryRead(out DutyLoopSnapshot snapshot);
    bool TryCount(uint itemId, out int count) { count = 0; return false; }
    bool TryReadRested(out bool hasRestedXp) { hasRestedXp = false; return false; }
    bool TryBlueSpell(int number, out bool learned) { learned = false; return false; }
    /// <summary>限定职业组或单件时只接受对应副本的完整明细，不使用全本进度代替。</summary>
    bool TryCollectionItems(uint conditionId, out DutyCollectionItem[] items) { items = []; return false; }
    /// <summary>无法读取进度时返回 false，不能将未知状态当成未收齐而继续排本。</summary>
    bool TryCollectionComplete(uint conditionId, DutyCollectionProvider preference, out bool complete)
    {
        complete = false;
        return false;
    }
    bool TryLifestreamBusy(out bool busy) { busy = false; return false; }
    bool TrySndBusy(out bool busy) { busy = false; return false; }
    /// <summary>仅调用已注册的插件命令，禁止将未匹配的输入转发至游戏聊天。</summary>
    bool TryRunCommand(string command) => false;
    DutyFlowPortResult Start(DutyLoopAction action, DutyLoopOptions options);
    DutyFlowPortResult Poll();
    void Cancel();
}
