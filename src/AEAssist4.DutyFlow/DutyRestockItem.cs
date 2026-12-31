namespace AEAssist4.DutyFlow;

/// <summary>主背包目标总量，指定普通和优质数量之外的部分不限定品质。</summary>
public readonly record struct DutyRestockItem(uint ItemId, int Total, int Nq = 0, int Hq = 0)
{
    public bool Valid() => ItemId is > 19 and <= 999999 && Total is >= 1 and <= 999999 &&
        Nq >= 0 && Hq >= 0 && (long)Nq + Hq <= Total;
}
