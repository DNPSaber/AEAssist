namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>8 人高难队伍内的标准站位标记（未指定时为 <see cref="None"/>）。</summary>
public enum PartyPosition : byte
{
    /// <summary>未指定位置。</summary>
    None = 0,
    /// <summary>主坦克（Main Tank）。</summary>
    MT = 1,
    /// <summary>副坦克（Sub Tank）。</summary>
    ST = 2,
    /// <summary>治疗位 1（通常为纯奶）。</summary>
    H1 = 3,
    /// <summary>治疗位 2（通常为盾奶）。</summary>
    H2 = 4,
    /// <summary>近战输出位 1。</summary>
    D1 = 5,
    /// <summary>近战输出位 2。</summary>
    D2 = 6,
    /// <summary>远程物理输出位（通常为远敏）。</summary>
    D3 = 7,
    /// <summary>远程魔法输出位（通常为法系）。</summary>
    D4 = 8,
}

/// <summary>8 人队伍位置位掩码（1 字节覆盖 MT..D4 全部位置），用于声明式时间轴位置过滤与静态冲突校验。</summary>
[Flags]
public enum PartyPositionMask : byte
{
    /// <summary>空集合（不匹配任何具体位置）。</summary>
    None = 0,
    /// <summary>主坦克（MT）。</summary>
    MT = 1 << 0,
    /// <summary>副坦克（ST）。</summary>
    ST = 1 << 1,
    /// <summary>治疗位 1（H1）。</summary>
    H1 = 1 << 2,
    /// <summary>治疗位 2（H2）。</summary>
    H2 = 1 << 3,
    /// <summary>近战输出位 1（D1）。</summary>
    D1 = 1 << 4,
    /// <summary>近战输出位 2（D2）。</summary>
    D2 = 1 << 5,
    /// <summary>远程输出位 3（D3）。</summary>
    D3 = 1 << 6,
    /// <summary>远程输出位 4（D4）。</summary>
    D4 = 1 << 7,
    /// <summary>双坦克（MT | ST）。</summary>
    Tanks = MT | ST,
    /// <summary>双治疗（H1 | H2）。</summary>
    Healers = H1 | H2,
    /// <summary>双近战（D1 | D2）。</summary>
    Melees = D1 | D2,
    /// <summary>双远程（D3 | D4）。</summary>
    Ranged = D3 | D4,
    /// <summary>全部输出位（D1..D4）。</summary>
    Dps = D1 | D2 | D3 | D4,
    /// <summary>全部位置（不限制位置）。</summary>
    All = 0xFF,
}

/// <summary><see cref="PartyPosition"/> 与 <see cref="PartyPositionMask"/> 的辅助扩展（除 <see cref="ToShortCodes"/> 外均零分配）。</summary>
public static class PartyPositionExtensions
{
    /// <summary>将单个位置转换为对应位掩码；<see cref="PartyPosition.None"/> 或未定义枚举返回 <see cref="PartyPositionMask.None"/>。</summary>
    public static PartyPositionMask ToMask(this PartyPosition position) => position switch
    {
        PartyPosition.MT => PartyPositionMask.MT,
        PartyPosition.ST => PartyPositionMask.ST,
        PartyPosition.H1 => PartyPositionMask.H1,
        PartyPosition.H2 => PartyPositionMask.H2,
        PartyPosition.D1 => PartyPositionMask.D1,
        PartyPosition.D2 => PartyPositionMask.D2,
        PartyPosition.D3 => PartyPositionMask.D3,
        PartyPosition.D4 => PartyPositionMask.D4,
        _ => PartyPositionMask.None,
    };

    /// <summary>判断给定位置是否满足位掩码约束；<see cref="PartyPositionMask.All"/> 恒放行（即使位置为 <see cref="PartyPosition.None"/>）。</summary>
    public static bool Matches(this PartyPositionMask mask, PartyPosition position)
        => mask == PartyPositionMask.All || (mask & position.ToMask()) != PartyPositionMask.None;

    /// <summary>将多个位置合并为位掩码（忽略 <see cref="PartyPosition.None"/> 与无效值）。</summary>
    public static PartyPositionMask Combine(ReadOnlySpan<PartyPosition> positions)
    {
        var mask = PartyPositionMask.None;
        for (var i = 0; i < positions.Length; i++)
            mask |= positions[i].ToMask();
        return mask;
    }

    /// <summary>不区分大小写解析位置简写（MT/ST/H1/H2/D1/D2/D3/D4），自动去除首尾空白。</summary>
    public static bool TryParse(ReadOnlySpan<char> text, out PartyPosition position)
    {
        var trimmed = text.Trim();
        if (trimmed.Length != 2)
        {
            position = PartyPosition.None;
            return false;
        }

        if (trimmed.Equals("MT", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.MT;
            return true;
        }
        if (trimmed.Equals("ST", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.ST;
            return true;
        }
        if (trimmed.Equals("H1", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.H1;
            return true;
        }
        if (trimmed.Equals("H2", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.H2;
            return true;
        }
        if (trimmed.Equals("D1", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.D1;
            return true;
        }
        if (trimmed.Equals("D2", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.D2;
            return true;
        }
        if (trimmed.Equals("D3", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.D3;
            return true;
        }
        if (trimmed.Equals("D4", StringComparison.OrdinalIgnoreCase))
        {
            position = PartyPosition.D4;
            return true;
        }

        position = PartyPosition.None;
        return false;
    }

    /// <summary>返回位置的大写简写（"MT".."D4"）；<see cref="PartyPosition.None"/> 或非法值返回空串。</summary>
    public static string ToShortCode(this PartyPosition position) => position switch
    {
        PartyPosition.MT => "MT",
        PartyPosition.ST => "ST",
        PartyPosition.H1 => "H1",
        PartyPosition.H2 => "H2",
        PartyPosition.D1 => "D1",
        PartyPosition.D2 => "D2",
        PartyPosition.D3 => "D3",
        PartyPosition.D4 => "D4",
        _ => string.Empty,
    };

    /// <summary>将位掩码展开为有序简写列表（按 MT..D4 顺序）。</summary>
    public static string[] ToShortCodes(this PartyPositionMask mask)
    {
        if (mask == PartyPositionMask.None)
            return [];

        var count = System.Numerics.BitOperations.PopCount((byte)mask);
        var result = new string[count];
        var write = 0;
        for (var i = 0; i < 8; i++)
        {
            if (((byte)mask & (1 << i)) == 0)
                continue;
            result[write++] = ((PartyPosition)(i + 1)).ToShortCode();
        }
        return result;
    }
}
