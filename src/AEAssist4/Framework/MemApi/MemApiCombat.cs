using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Jobs;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;

// 战斗状态 MemApi 适配器。
[Service(typeof(IMemApiCombat))]
public sealed class MemApiCombat : IMemApiCombat
{
    private readonly IObjectTable _objectTable;
    private readonly IDataManager _dataManager;

    public MemApiCombat(IObjectTable objectTable, IDataManager dataManager)
    {
        _objectTable = objectTable;
        _dataManager = dataManager;
    }

    // ── GCD ──────────────────────────────────────────────────────────

    // 读复唱组 0；不进 CalculateWindow 的 lane 判定，读不到返回 0f 保留既有语义。
    public unsafe float LastGcdRemainingMs()
    {
        // 这个 `am == null` 与下面的 `detail == null` 都**不可达**（见 MemApi/AGENTS.md 的"Instance() 的两种读不到"一节）。
        var am = ActionManager.Instance();
        if (am == null) return 0f;
        var detail = am->GetRecastGroupDetail(0);
        if (detail == null) return 0f;
        if (!detail->IsActive) return 0f;
        return MathF.Max(0f, (detail->Total - detail->Elapsed) * 1000f);
    }

    // ── 移动 ─────────────────────────────────────────────────────

    // 读不到时返回 null（未知）而非 false（false 在下游表示可放技能）；AgentMap.Instance() 抛异常路径的 null 守卫供真机窗口期兜底。
    public unsafe bool? IsMoving()
    {
        var map = AgentMap.Instance();
        return map != null ? map->IsPlayerMoving : null;
    }

    // 写操作前校验 Address != 0，防止在模拟世界零地址或真机切图期写入无效内存。
    public unsafe void SetRotation(float rotation)
    {
        if (!float.IsFinite(rotation)) return;
        var local = _objectTable.LocalPlayer;
        if (local == null || local.Address == 0) return;

        var r = rotation % (2 * MathF.PI);
        if (r < 0) r += 2 * MathF.PI;

        var player = (Character*)(void*)local.Address;
        player->SetRotation(r);
    }

    // ── 目标 / 职能 / 分类 ───────────────────────────────

    // Address == 0 守卫：切图窗口期及模拟世界实体均为零地址，不可解引用；读不到时返回 false。
    public unsafe bool IsTargetable(ICharacter? chara)
    {
        if (chara == null || chara.Address == 0) return false;
        var go = (GameObject*)(void*)chara.Address;
        return go->GetIsTargetable();
    }

    // 以职业身份为准：游戏的 ClassJob.Role 把远程物理与法系都记为 3，单看表值分不出两者。
    public byte Role(ICharacter? chara)
    {
        if (chara is null)
            return 0;
        var rowId = chara.ClassJob.RowId;
        var fromJob = JobRoleFacts.RoleOf(Enum.IsDefined((JobId)rowId) ? (JobId)rowId : null);
        return fromJob != JobRole.None ? (byte)fromJob : ReadClassJobRole(chara.ClassJob) ?? 0;
    }

    // 静态 ClassJob.RowId -> ClassJob.Role 缓存：避免每帧对每个实体反复查 Excel 表。
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "Lock-free Volatile.Read/Write cache for ClassJob.Role lookup; never cleared or resized.")]
    private static readonly short[] ClassJobRoleCache = CreateClassJobRoleCache();

    private static short[] CreateClassJobRoleCache()
    {
        var cache = new short[128];
        Array.Fill(cache, (short)-1);
        return cache;
    }

    internal static byte? ReadClassJobRole(Lumina.Excel.RowRef<ClassJob> classJob)
    {
        var rowId = classJob.RowId;
        if (rowId < (uint)ClassJobRoleCache.Length)
        {
            var cached = Volatile.Read(ref ClassJobRoleCache[rowId]);
            if (cached >= 0)
                return (byte)cached;
        }

        if (classJob.ValueNullable is not { } row)
            return null;

        var role = row.Role;
        if (rowId < (uint)ClassJobRoleCache.Length)
            Volatile.Write(ref ClassJobRoleCache[rowId], role);
        return role;
    }

    // Boss 与训练假人判定的唯一收口处；训练假人固定 NameId == 541。
    private const uint TrainingDummyNameId = 541;

    public bool IsBoss(IBattleChara? chara) =>
        IsBoss(chara, _objectTable.LocalPlayer?.MaxHp ?? 0);

    /// <summary>使用调用方已缓存的本地玩家最大生命值判断是否是 Boss，避免实体扫描中反复读取 LocalPlayer。</summary>
    public bool IsBoss(IBattleChara? chara, uint localPlayerMaxHp)
    {
        if (chara == null) return false;

        if (chara.NameId == TrainingDummyNameId) return true;

        if (IsBossRank(chara.BaseId)) return true;

        return localPlayerMaxHp > 0 && chara.MaxHp >= (ulong)localPlayerMaxHp * 20;
    }

    public bool IsDummy(IBattleChara? chara) => chara is not null && chara.NameId == TrainingDummyNameId;

    // 游戏表那一半判定只跟 BaseId 有关，按 BaseId 记一份：帧快照要对每个实体问一次，
    // 每个实体一次 sheet 查询、每帧几百次，不记就等于每帧几百次表查询。
    // 血量量级那一半跟玩家有关，不进缓存。
    private readonly Dictionary<uint, bool> _bossRankByBaseId = new();

    private bool IsBossRank(uint baseId)
    {
        if (_bossRankByBaseId.TryGetValue(baseId, out var cached)) return cached;
        var isBossRank = _dataManager.GetExcelSheet<BNpcBase>() is { } sheet
            && sheet.TryGetRow(baseId, out var row)
            && row.Rank is 2 or 6;
        _bossRankByBaseId[baseId] = isBossRank;
        return isBossRank;
    }
}
