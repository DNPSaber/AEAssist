using AEAssist4.Framework.Di;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

// `ITargetFacts` 的线上实现：封装对内存与数据表的原始事实读取（CanUseActionOn / IsOmnidirectional / ShieldPercent），供可替换的环境隔离使用。
[Service(typeof(ITargetFacts))]
internal sealed class MemApiTargetFacts : ITargetFacts
{
    private readonly IDataManager _dataManager;
    private readonly Dictionary<uint, bool> _omnidirectionalByBaseId = new();

    public MemApiTargetFacts(IDataManager dataManager)
    {
        _dataManager = dataManager;
    }

    public bool CanUseActionOn(IGameObject? target, uint actionId) =>
        target is not null && TryCanUseActionOn(target, actionId) == true;

    public unsafe bool? TryCanUseActionOn(IGameObject target, uint actionId)
    {
        var address = target.Address;
        return address == 0 ? null : ActionManager.CanUseActionOnTarget(actionId, (GameObject*)address);
    }

    public unsafe uint ShieldPercent(IGameObject? target)
    {
        if (target is not ICharacter ch) return 0;
        var ptr = (Character*)ch.Address;
        return ptr != null ? ptr->CharacterData.ShieldValue : 0u;
    }

    // `HasPositional` 原先写的是 `row is not { IsOmnidirectional: true }`，也就是"查不到行 → 有身位"。
    // 这里给的是那个**列的原始值**，取反留在适配器里：查不到行意味着 `IsOmnidirectional` 为 false，
    // 于是适配器算出来的结论与搬动之前逐字一致。
    public bool IsOmnidirectional(uint baseId)
    {
        if (baseId == 0)
            return false;
        if (_omnidirectionalByBaseId.TryGetValue(baseId, out var cached))
            return cached;
        if (_dataManager.GetExcelSheet<BNpcBase>() is not { } sheet)
            return false;
        var value = sheet.TryGetRow(baseId, out var row) && row.IsOmnidirectional;
        _omnidirectionalByBaseId[baseId] = value;
        return value;
    }
}
