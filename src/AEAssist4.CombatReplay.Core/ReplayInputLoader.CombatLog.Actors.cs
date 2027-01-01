using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatReplay;

/// <summary>Merges actor snapshots and spawn records into replay tracks.</summary>
public static partial class ReplayInputLoader
{
    private sealed partial class CombatLogReader
    {
        private void ReadTarget(JsonElement d, long atMs)
        {
            var actorId = GetActorId(d, "actorId", 0L);
            var rawObjectId = GetUInt64(d, "objectId", 0UL);
            var dataId = GetUInt32(d, "dataId", 0u);
            if (actorId == 0L)
            {
                if (rawObjectId != 0UL)
                {
                    actorId = unchecked((long)rawObjectId);
                }
                else if (dataId != 0u)
                {
                    actorId = dataId;
                }
                else
                {
                    while (_actorBuilders.ContainsKey(_nextSyntheticActorId) && _nextSyntheticActorId > long.MinValue)
                        _nextSyntheticActorId--;
                    actorId = _nextSyntheticActorId;
                    if (_nextSyntheticActorId > long.MinValue)
                        _nextSyntheticActorId--;
                }
            }

            var entityKindStr = GetString(d, "entityKind");
            var parsedKind = string.IsNullOrWhiteSpace(entityKindStr)
                ? (GetBool(d, "isBoss", false) ? ReplayEntityKind.Boss : ReplayEntityKind.Helper)
                : TryParseEntityKind(entityKindStr);
            if (parsedKind is not { } kind)
                return;

            var partyPos = ParsePartyPosition(GetString(d, "partyPos") ?? GetString(d, "partyPosition"));
            var jobId = ParseJobId(GetString(d, "jobId"));
            var role = kind == ReplayEntityKind.Player ? ResolveJobRole(jobId) : JobRole.None;
            var spawnAt = Math.Max(0L, GetInt64(d, "spawnAtMs", atMs));
            var despawnAt = GetNullableInt64(d, "despawnAtMs");
            var rawHitbox = GetNullableFloat(d, "hitboxRadius") ?? GetNullableFloat(d, "hitbox");
            var hitbox = rawHitbox is > 0f ? rawHitbox.Value : (kind == ReplayEntityKind.Boss ? 4.0f : (kind == ReplayEntityKind.EventObj ? 1.5f : 0.5f));
            var rawMaxHp = GetUInt32(d, "maxHp", 0u);
            var maxHp = rawMaxHp > 0u ? rawMaxHp : (kind == ReplayEntityKind.Player ? 100_000u : 10_000_000u);
            var isTargetable = GetBool(d, "isTargetable", kind is ReplayEntityKind.Player or ReplayEntityKind.Boss);
            var rawName = GetString(d, "name");
            var targetBnpcNameId = GetUInt32(d, "bnpcNameId", 0u);
            if (targetBnpcNameId == 0u)
                targetBnpcNameId = GetUInt32(d, "battleNpcNameId", 0u);
            var targetRenderFlags = d.TryGetProperty("rf", out _)
                ? GetUInt32(d, "rf", 0u)
                : GetUInt32(d, "renderFlags", 0u);

            if (!_actorBuilders.TryGetValue(actorId, out var builder))
            {
                builder = new ActorTrackBuilder
                {
                    ActorId = actorId,
                    ObjectId = rawObjectId != 0UL ? rawObjectId : _objectIds.Next(kind),
                    DataId = dataId,
                    RenderFlags = targetRenderFlags,
                    BattleNpcNameId = targetBnpcNameId,
                    Name = rawName ?? $"Entity_{actorId}",
                    Kind = kind,
                    JobId = jobId,
                    Role = role,
                    PartyPosition = partyPos,
                    HitboxRadiusYalms = hitbox,
                    MaxHp = maxHp,
                    RecordedMaxHp = rawMaxHp > 0 ? rawMaxHp : null,
                    InitialTargetable = isTargetable,
                    SpawnAtMs = spawnAt,
                    PresentAtStart = spawnAt <= 0,
                    DespawnAtMs = despawnAt,
                };
                _actorBuilders[actorId] = builder;

                if (_pendingWaypoints.Remove(actorId, out var buffered))
                {
                    for (var w = 0; w < buffered.Count; w++)
                    {
                        var bwp = buffered[w];
                        if (builder.RenderFlags == 0u && bwp.RenderFlags != 0u)
                            builder.RenderFlags = bwp.RenderFlags;
                        if (builder.BattleNpcNameId == 0u && bwp.BattleNpcNameId != 0u)
                            builder.BattleNpcNameId = bwp.BattleNpcNameId;
                        builder.AddWaypoint(bwp);
                    }
                }
            }
            else
            {
                if (builder.IsLazyStub)
                {
                    builder.Kind = kind;
                    if (!string.IsNullOrWhiteSpace(rawName))
                        builder.Name = rawName!;
                    builder.InitialTargetable = isTargetable;
                    builder.IsLazyStub = false;
                }
                if (builder.DataId == 0u && dataId != 0u)
                    builder.DataId = dataId;
                if (builder.RenderFlags == 0u && targetRenderFlags != 0u)
                    builder.RenderFlags = targetRenderFlags;
                if (builder.BattleNpcNameId == 0u && targetBnpcNameId != 0u)
                    builder.BattleNpcNameId = targetBnpcNameId;
                if (spawnAt < builder.SpawnAtMs)
                    builder.SpawnAtMs = spawnAt;
                if (spawnAt <= 0)
                    builder.PresentAtStart = true;
                if (!builder.DespawnAtMs.HasValue && despawnAt.HasValue)
                    builder.DespawnAtMs = despawnAt;
                if (rawMaxHp > (builder.RecordedMaxHp ?? 0u))
                    builder.RecordedMaxHp = rawMaxHp;
                if (rawMaxHp > builder.MaxHp)
                    builder.MaxHp = rawMaxHp;
                if (rawHitbox is > 0f)
                    builder.HitboxRadiusYalms = rawHitbox.Value;
                if (builder.PartyPosition == PartyPosition.None && partyPos != PartyPosition.None)
                    builder.PartyPosition = partyPos;
                if (builder.JobId == default && jobId != default)
                {
                    builder.JobId = jobId;
                    if (builder.Kind == ReplayEntityKind.Player)
                        builder.Role = ResolveJobRole(jobId);
                }
            }

            var x = GetNullableFloat(d, "x");
            var z = GetNullableFloat(d, "z");
            if (x.HasValue && z.HasValue)
            {
                var facing = GetNullableFloat(d, "facing") ?? GetNullableFloat(d, "rot") ?? 0f;
                builder.AddWaypoint(new ReplayActorWaypoint(
                    spawnAt,
                    x.Value,
                    z.Value,
                    facing,
                    isTargetable,
                    RenderFlags: targetRenderFlags,
                    BattleNpcNameId: targetBnpcNameId));
            }
        }

        private void ReadActors(JsonElement arr, long atMs)
        {
            foreach (var item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var aId = GetActorId(item, "id", 0L);
                if (aId == 0L)
                    continue;

                var ax = GetNullableFloat(item, "x");
                var az = GetNullableFloat(item, "z");
                if (!ax.HasValue || !az.HasValue)
                    continue;

                var itemKindStr = GetString(item, "kind");
                var isMechanicKind = !string.IsNullOrWhiteSpace(itemKindStr)
                    && EqualsIgnoreCase(itemKindStr.AsSpan().Trim(), "mechanic");
                var itemKind = string.IsNullOrWhiteSpace(itemKindStr) ? null : TryParseEntityKind(itemKindStr);
                var itemDataId = GetUInt32(item, "dataId", 0u);
                var itemBnpcNameId = GetUInt32(item, "bnpcNameId", 0u);
                if (itemBnpcNameId == 0u)
                    itemBnpcNameId = GetUInt32(item, "battleNpcNameId", 0u);
                var itemRenderFlags = item.TryGetProperty("rf", out _)
                    ? GetUInt32(item, "rf", 0u)
                    : GetUInt32(item, "renderFlags", 0u);
                var itemHitbox = GetNullableFloat(item, "hitbox") ?? GetNullableFloat(item, "hitboxRadius");
                var itemJobId = ParseJobId(GetString(item, "jobId"));
                var itemPartyPos = ParsePartyPosition(GetString(item, "pos") ?? GetString(item, "partyPos"));
                var itemName = GetString(item, "name");
                var itemMaxHp = GetUInt32(item, "maxHp", 0u);
                var itemHp = GetNullableInt64(item, "hp");

                if (_actorBuilders.TryGetValue(aId, out var ab))
                {
                    if (ab.IsLazyStub && itemKind is { } resolvedKind)
                    {
                        ab.Kind = resolvedKind;
                        if (!string.IsNullOrWhiteSpace(itemName))
                            ab.Name = itemName!;
                        ab.InitialTargetable = isMechanicKind
                            ? false
                            : GetBool(item, "tgt", resolvedKind is ReplayEntityKind.Player or ReplayEntityKind.Boss);
                        ab.IsLazyStub = false;
                    }
                    if (ab.DataId == 0u && itemDataId != 0u)
                        ab.DataId = itemDataId;
                    if (ab.RenderFlags == 0u && itemRenderFlags != 0u)
                        ab.RenderFlags = itemRenderFlags;
                    if (ab.BattleNpcNameId == 0u && itemBnpcNameId != 0u)
                        ab.BattleNpcNameId = itemBnpcNameId;
                    if (itemHitbox is > 0f)
                        ab.HitboxRadiusYalms = itemHitbox.Value;
                    if (ab.JobId == default && itemJobId != default)
                    {
                        ab.JobId = itemJobId;
                        if (ab.Kind == ReplayEntityKind.Player)
                            ab.Role = ResolveJobRole(itemJobId);
                    }
                    if (ab.PartyPosition == PartyPosition.None && itemPartyPos != PartyPosition.None)
                        ab.PartyPosition = itemPartyPos;
                    if (itemMaxHp > (ab.RecordedMaxHp ?? 0u))
                        ab.RecordedMaxHp = itemMaxHp;
                    if (itemMaxHp > ab.MaxHp)
                        ab.MaxHp = itemMaxHp;

                    ab.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        ax.Value,
                        az.Value,
                        GetFloat(item, "f", ab.LastFacing),
                        GetBool(item, "tgt", ab.LastTargetable),
                        itemHp,
                        itemRenderFlags,
                        itemBnpcNameId));
                }
                else if (itemKind is { } newKind)
                {
                    var defaultHitbox = newKind == ReplayEntityKind.Boss ? 4.0f : (newKind == ReplayEntityKind.EventObj ? 1.5f : 0.5f);
                    var defaultMaxHp = newKind == ReplayEntityKind.Player ? 100_000u : 10_000_000u;
                    var tgt = isMechanicKind
                        ? false
                        : GetBool(item, "tgt", newKind is ReplayEntityKind.Player or ReplayEntityKind.Boss);
                    var created = new ActorTrackBuilder
                    {
                        ActorId = aId,
                        ObjectId = unchecked((ulong)aId),
                        DataId = itemDataId,
                        RenderFlags = itemRenderFlags,
                        BattleNpcNameId = itemBnpcNameId,
                        Name = string.IsNullOrWhiteSpace(itemName) ? $"Entity_{aId}" : itemName!,
                        Kind = newKind,
                        JobId = itemJobId,
                        Role = newKind == ReplayEntityKind.Player ? ResolveJobRole(itemJobId) : JobRole.None,
                        PartyPosition = itemPartyPos,
                        HitboxRadiusYalms = itemHitbox is > 0f ? itemHitbox.Value : defaultHitbox,
                        MaxHp = itemMaxHp > 0u ? itemMaxHp : defaultMaxHp,
                        RecordedMaxHp = itemMaxHp > 0 ? itemMaxHp : null,
                        InitialTargetable = tgt,
                        SpawnAtMs = atMs,
                        PresentAtStart = atMs <= 0,
                    };
                    _actorBuilders[aId] = created;

                    if (_pendingWaypoints.Remove(aId, out var buffered))
                    {
                        for (var w = 0; w < buffered.Count; w++)
                        {
                            var bwp = buffered[w];
                            if (created.RenderFlags == 0u && bwp.RenderFlags != 0u)
                                created.RenderFlags = bwp.RenderFlags;
                            if (created.BattleNpcNameId == 0u && bwp.BattleNpcNameId != 0u)
                                created.BattleNpcNameId = bwp.BattleNpcNameId;
                            created.AddWaypoint(bwp);
                        }
                    }

                    created.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        ax.Value,
                        az.Value,
                        GetFloat(item, "f", 0f),
                        tgt,
                        itemHp,
                        itemRenderFlags,
                        itemBnpcNameId));
                }
                else
                {
                    if (!_pendingWaypoints.TryGetValue(aId, out var list))
                    {
                        list = [];
                        _pendingWaypoints[aId] = list;
                    }
                    list.Add(new ReplayActorWaypoint(
                        atMs,
                        ax.Value,
                        az.Value,
                        GetFloat(item, "f", 0f),
                        GetBool(item, "tgt", true),
                        itemHp,
                        itemRenderFlags,
                        itemBnpcNameId));
                }
            }
        }
    }
}
