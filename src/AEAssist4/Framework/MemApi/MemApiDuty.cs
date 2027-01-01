using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.DutyState;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

// 副本信息 MemApi 适配器。
[Service(typeof(IMemApiDuty))]
public sealed class MemApiDuty : IMemApiDuty, IDisposable
{
    private readonly ICondition _condition;
    private readonly IClientState _clientState;
    private readonly IDataManager _dataManager;
    private readonly IPartyList _partyList;
    private readonly IDutyState _dutyState;
    private uint? _cachedDutyTerritoryId;
    private ContentFinderCondition? _cachedDutyInfo;
    private uint? _cachedHighEndTerritoryId;
    private bool _cachedHighEndDuty;
    private bool _dutyCompleted;
    private uint _completedTerritoryId;
    private bool _disposed;

    public MemApiDuty(
        ICondition condition,
        IClientState clientState,
        IDataManager dataManager,
        IPartyList partyList,
        IDutyState dutyState)
    {
        _condition = condition;
        _clientState = clientState;
        _dataManager = dataManager;
        _partyList = partyList;
        _dutyState = dutyState;
        _dutyState.DutyCompleted += OnDutyCompleted;
        _dutyState.DutyStarted += OnDutyReset;
        _dutyState.DutyWiped += OnDutyReset;
        _dutyState.DutyRecommenced += OnDutyReset;
        _clientState.TerritoryChanged += OnTerritoryChanged;
    }

    public bool IsBoundByDuty() =>
        _condition[ConditionFlag.BoundByDuty];

    public bool IsInDutyCondition() =>
        IsBoundByDuty() || _condition[ConditionFlag.BoundByDuty56] || _condition[ConditionFlag.BoundByDuty95];

    // 与 Dalamud 副本服务识别的绑定条件一致，包含副本使用的其他绑定标志。
    public bool? IsDutyStarted() =>
        IsInDutyCondition()
            ? _dutyState.IsDutyStarted
            : null;

    public bool IsOver()
    {
        if (!_dutyCompleted)
            return false;

        var territoryId = _clientState.TerritoryType;
        if (!IsInDutyCondition() || territoryId == 0 || _clientState.IsPvP
            || (_completedTerritoryId != 0 && _completedTerritoryId != territoryId))
        {
            ClearCompleted();
            return false;
        }

        return true;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _dutyState.DutyCompleted -= OnDutyCompleted;
        _dutyState.DutyStarted -= OnDutyReset;
        _dutyState.DutyWiped -= OnDutyReset;
        _dutyState.DutyRecommenced -= OnDutyReset;
        _clientState.TerritoryChanged -= OnTerritoryChanged;
    }

    private void OnDutyCompleted(IDutyStateEventArgs args)
    {
        var territoryId = args?.TerritoryType.RowId ?? 0;
        _completedTerritoryId = territoryId != 0 ? territoryId : _clientState.TerritoryType;
        _dutyCompleted = true;
    }

    private void OnDutyReset(IDutyStateEventArgs args) => ClearCompleted();

    private void OnTerritoryChanged(uint territoryId) => ClearCompleted();

    private void ClearCompleted()
    {
        _dutyCompleted = false;
        _completedTerritoryId = 0;
    }

    public bool InBossBattle() =>
        _condition[ConditionFlag.InCombat] &&
        _condition[ConditionFlag.BoundByDuty];

    public bool InMission() =>
        _condition[ConditionFlag.BoundByDuty] ||
        _condition[ConditionFlag.OccupiedInQuestEvent];

    public ContentFinderCondition? DutyInfo()
    {
        var territoryId = _clientState.TerritoryType;
        if (_cachedDutyTerritoryId == territoryId)
            return _cachedDutyInfo;

        ContentFinderCondition? info = null;
        if (_dataManager.GetExcelSheet<TerritoryType>() is { } sheet
            && sheet.TryGetRow(territoryId, out var territory)
            && territory.ContentFinderCondition.IsValid)
        {
            info = territory.ContentFinderCondition.Value;
        }

        _cachedDutyTerritoryId = territoryId;
        _cachedDutyInfo = info;
        return info;
    }

    public string DutyName()
    {
        var info = DutyInfo();
        return info?.Name.ToString() ?? string.Empty;
    }

    public int DutyMembersNumber()
    {
        var info = DutyInfo();
        if (info is not { ContentMemberType.IsValid: true })
            return PartyCountFallback();

        return info.Value.ContentMemberType.Value.MembersPerParty switch
        {
            1  => 1,
            2  => 4,
            3  => 8,
            4  => 24,
            11 => 4,
            12 => 8,
            31 => 4,
            _  => PartyCountFallback(),
        };
    }

    // 兜底只数 `IPartyList.Length`（**不含自己**：它表示"你还有几个队员"）。
    private int PartyCountFallback()
    {
        var count = _partyList.Length;
        return count >= 4 ? 8 : 4;
    }

    public unsafe byte? LevelSyncLevel()
    {
        // 真机登录/切图窗口期 GameMain.Instance() 可能为空。
        var gameMain = FFXIVClientStructs.FFXIV.Client.Game.GameMain.Instance();
        if (gameMain == null) return null;
        var currentContentID = gameMain->CurrentContentFinderConditionId;
        if (currentContentID == 0) return null;

        return _dataManager.GetExcelSheet<ContentFinderCondition>() is { } sheet
            && sheet.TryGetRow(currentContentID, out var contentData)
            ? contentData.ClassJobLevelSync
            : null;
    }

    public unsafe uint GetCurrentTerritoryId()
    {
        // `gameMain != null` 这一半不可达，同 `LevelSyncLevel` 的说明。
        var gameMain = FFXIVClientStructs.FFXIV.Client.Game.GameMain.Instance();
        if (gameMain != null && gameMain->CurrentTerritoryTypeId != 0)
            return gameMain->CurrentTerritoryTypeId;
        // 这里本来就有一条兜底（读 `IClientState`），所以读不到 instance 的落点与"instance 说 0"完全一致。
        return _clientState.TerritoryType;
    }

    // 天气读不到时返回 0（非空签名），避免单次读取失败带走整帧。
    public unsafe byte GetWeatherId()
    {
        try
        {
            var env = FFXIVClientStructs.FFXIV.Client.Graphics.Environment.EnvManager.Instance();
            return env != null ? env->ActiveWeather : (byte)0;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return 0;
        }
    }

    // 7.0 Stone, Sky, Sea 训练假人区域位于遗产之地（TerritoryId 1191），TerritoryIntendedUse=1（野外）且无 ContentFinderCondition 关联，需显式识别为高难场景。
    private const uint DawntrailStoneSkySeaTerritoryId = 1191;

    public bool IsHighEndDuty()
    {
        var tid = GetCurrentTerritoryId();
        if (tid == 0) return false;
        if (_cachedHighEndTerritoryId == tid)
            return _cachedHighEndDuty;

        var isHighEnd = IsHighEndDutyTerritory(tid, _dataManager);
        _cachedHighEndTerritoryId = tid;
        _cachedHighEndDuty = isHighEnd;
        return isHighEnd;
    }

    internal static bool IsHighEndDutyTerritory(uint tid, IDataManager dataManager) =>
        tid != 0
        && (tid == DawntrailStoneSkySeaTerritoryId
            || (dataManager.GetExcelSheet<TerritoryType>() is { } sheet
                && sheet.TryGetRow(tid, out var row)
                && row.ContentFinderCondition.IsValid
                && row.ContentFinderCondition.Value.HighEndDuty));

    public bool IsPvP()
    {
        try
        {
            return FFXIVClientStructs.FFXIV.Client.Game.GameMain.IsInPvPArea();
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    public bool InDeepDungeon() =>
        _condition[ConditionFlag.InDeepDungeon]
        || GetCurrentTerritoryId() is (>= 561 and <= 565)
            or (>= 593 and <= 607) // 含死宫 F191–200 (T607)
            or (>= 770 and <= 775)
            or (>= 782 and <= 785) // 含天之御柱 F91–100 (T785)
            or (>= 1099 and <= 1108)
            or (>= 1281 and <= 1290)
        || DutyInfo()?.RowId is 218 or 549; // C218 (PotD F191–200) / C549 (HoH F91–100)

    public bool InVariantCriterionDungeon() =>
        DutyInfo() is { ContentType.IsValid: true } info
        && info.ContentType.RowId == VariantCriterionContentType;

    // 国服 ContentType 表的特殊迷宫探索（V&C Dungeon Finder）行。
    private const uint VariantCriterionContentType = 30;
}
