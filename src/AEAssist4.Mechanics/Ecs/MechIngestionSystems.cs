using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>S1 帧摄入系统：维护实时实体、状态追踪、咏唱实例序号与认领 ID 并集。</summary>
public static class FrameIngestSystem
{
    /// <summary>执行单帧实体与事件摄入，并构建认领 ID 并集。</summary>
    public static void Run(
        MechWorld world,
        DutyEcsBlueprint blueprint,
        ReadOnlySpan<ActorSeed> actors,
        ReadOnlySpan<MechEvent> events,
        ReadOnlySpan<uint> legacyOwnedActionIds = default)
    {
        world.ClearOwnedIds();
        for (var i = 0; i < blueprint.Actions.Count; i++)
            world.RegisterOwnedActionId(blueprint.Actions[i].ActionId);
        for (var i = 0; i < blueprint.Icons.Count; i++)
            world.RegisterOwnedIconId(blueprint.Icons[i].IconId);
        for (var i = 0; i < legacyOwnedActionIds.Length; i++)
            world.RegisterOwnedActionId(legacyOwnedActionIds[i]);

        for (var i = 0; i < actors.Length; i++)
            world.Actors.Upsert(in actors[i], world);

        world.ExpireStatuses(world.NowSec);

        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            switch (ev.Kind)
            {
                case MechEventKind.CastStarted:
                    world.AllocateCastSeq(ev.SourceEntityId, ev.Id);
                    break;
                case MechEventKind.StatusGain:
                {
                    var endSec = ev.EndSec > ev.TimeSec && float.IsFinite(ev.EndSec) ? ev.EndSec : float.PositiveInfinity;
                    world.AddActiveStatus(ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId, ev.Id, ev.TimeSec, endSec);
                    break;
                }
                case MechEventKind.StatusLose:
                    world.RemoveActiveStatus(ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId, ev.Id);
                    break;
                case MechEventKind.ActorDeath:
                case MechEventKind.ActorDestroyed:
                    world.RemoveAllStatusesForEntity(ev.SourceEntityId);
                    if (ev.Kind == MechEventKind.ActorDestroyed)
                        world.Actors.Remove(ev.SourceEntityId);
                    else
                    {
                        var deadIdx = world.Actors.FindIndex(ev.SourceEntityId);
                        if (deadIdx >= 0)
                            world.Actors.Flags[deadIdx] |= 1;
                    }
                    break;
            }
        }
    }
}

/// <summary>S2 统一生命周期回收系统：按作用域与事件序号自动回收实体，根除僵尸危险区。</summary>
public static class LifetimeGcSystem
{
    /// <summary>执行事件绑定回收与时间/阶段/帧作用域回收。</summary>
    public static void Run(MechWorld world, ReadOnlySpan<MechEvent> events, bool checkBoundToCastTimeExpiry = true)
    {
        var lt = world.Lifetimes;
        var count = lt.Count;

        for (var e = 0; e < events.Length; e++)
        {
            ref readonly var ev = ref events[e];
            if (ev.Kind is MechEventKind.CastFinished or MechEventKind.CastInterrupted)
            {
                var seq = world.GetLatestCastSeq(ev.SourceEntityId, ev.Id);
                for (var i = 0; i < count; i++)
                {
                    if (lt.Scope[i] != LifecycleScope.BoundToCast)
                        continue;
                    if (lt.BoundEntityId[i] != ev.SourceEntityId || lt.BoundActionId[i] != ev.Id)
                        continue;
                    if (seq != 0u && lt.CastInstanceSeq[i] != 0u && lt.CastInstanceSeq[i] != seq)
                        continue;
                    world.MarkDestroyBySlot(lt.DenseToSlot[i]);
                }
            }
            else if (ev.Kind == MechEventKind.EventCast)
            {
                for (var i = 0; i < count; i++)
                {
                    if ((lt.Flags[i] & 2) != 0 && lt.BoundActionId[i] == ev.Id)
                        world.MarkDestroyBySlot(lt.DenseToSlot[i]);
                }
            }
            else if (ev.Kind == MechEventKind.StatusLose)
            {
                var target = ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId;
                for (var i = 0; i < count; i++)
                {
                    if (lt.Scope[i] == LifecycleScope.BoundToStatus
                        && lt.BoundEntityId[i] == target
                        && lt.BoundStatusId[i] == ev.Id)
                    {
                        world.MarkDestroyBySlot(lt.DenseToSlot[i]);
                    }
                }
            }
            else if (ev.Kind is MechEventKind.ActorDeath or MechEventKind.ActorDestroyed)
            {
                for (var i = 0; i < count; i++)
                {
                    if (lt.Scope[i] is LifecycleScope.BoundToActor or LifecycleScope.BoundToCast or LifecycleScope.BoundToStatus
                        && lt.BoundEntityId[i] == ev.SourceEntityId)
                    {
                        world.MarkDestroyBySlot(lt.DenseToSlot[i]);
                    }
                }
            }
        }

        var now = world.NowSec;
        var phaseGen = world.PhaseGeneration;
        for (var i = 0; i < count; i++)
        {
            var scope = lt.Scope[i];
            var shouldDestroy = false;
            switch (scope)
            {
                case LifecycleScope.Frame:
                    shouldDestroy = true;
                    break;
                case LifecycleScope.Timed:
                    shouldDestroy = now >= lt.ExpireAtSec[i];
                    break;
                case LifecycleScope.PhaseScoped:
                    shouldDestroy = lt.PhaseGen[i] != phaseGen;
                    break;
                case LifecycleScope.BoundToCast:
                {
                    if (!checkBoundToCastTimeExpiry)
                        break;
                    var actorIdx = world.Actors.FindIndex(lt.BoundEntityId[i]);
                    var stillCastingSame = actorIdx >= 0
                        && world.Actors.IsCasting(actorIdx)
                        && world.Actors.CastActionId[actorIdx] == lt.BoundActionId[i];
                    if (stillCastingSame)
                    {
                        var extendedByLiveRemaining = false;
                        if (world.Actors.CastRemainingSec[actorIdx] > 0.05f)
                        {
                            var liveEnd = now + world.Actors.CastRemainingSec[actorIdx];
                            if (liveEnd > lt.ExpireAtSec[i])
                            {
                                lt.ExpireAtSec[i] = liveEnd;
                                extendedByLiveRemaining = true;
                            }
                        }
                        else if (now >= lt.ExpireAtSec[i])
                        {
                            lt.ExpireAtSec[i] = now + 0.25f;
                        }

                        var slot = lt.DenseToSlot[i];
                        var hIdx = world.Hazards.SlotToDense[slot];
                        if (hIdx >= 0)
                        {
                            world.Hazards.EndSec[hIdx] = lt.ExpireAtSec[i];
                            if (extendedByLiveRemaining)
                                world.Hazards.StartSec[hIdx] = MathF.Max(now, lt.ExpireAtSec[i] - 0.35f);
                        }
                        shouldDestroy = false;
                    }
                    else
                    {
                        shouldDestroy = now > lt.ExpireAtSec[i] + 0.15f;
                    }
                    break;
                }
                case LifecycleScope.BoundToStatus:
                    shouldDestroy = now >= lt.ExpireAtSec[i];
                    break;
            }
            if (shouldDestroy)
                world.MarkDestroyBySlot(lt.DenseToSlot[i]);
        }

        world.FlushDestroyQueue();
    }
}
