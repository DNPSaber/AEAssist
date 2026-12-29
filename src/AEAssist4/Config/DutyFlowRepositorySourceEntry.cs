namespace AEAssist4.Config;

/// <summary>第三方亲信/副本流程配置仓库源条目：记录用户填写的 GitHub / Gitee / 直链清单地址与备注名。</summary>
[Serializable]
public sealed class DutyFlowRepositorySourceEntry
{
    /// <summary>归一化后的仓库或清单地址。</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>用户可选备注名。</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>是否启用该仓库源的探查。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>规整空值与前后空白。</summary>
    public void Normalize()
    {
        Url = Url?.Trim() ?? string.Empty;
        Label = Label?.Trim() ?? string.Empty;
    }
}
