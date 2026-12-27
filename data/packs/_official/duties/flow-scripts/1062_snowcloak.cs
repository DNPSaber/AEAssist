namespace AEAssist4.DutyFlow.Scripts;

/// <summary>
/// Snowcloak (1062) isolated flow script: handles the dual-pack dropped key and Door to Silence,
/// the Ice Bomb/Hybrid Gator gauntlet room, and the Finger of the Apostate and Door to Oblivion
/// (automatically skips doors that are already open on a wipe runback).
/// </summary>
public sealed class SnowcloakFlowScript : IDutyFlowScript
{
    private const uint TinyKeyDataId = 2004225u;
    private const uint DoorToSilenceDataId = 2004203u;
    private const uint IceBombDataId = 3364u;
    private const uint HybridGatorDataId = 3376u;
    private const uint FingerOfApostateDataId = 2004226u;
    private const uint DoorToOblivionDataId = 2004224u;

    private static readonly Vector3 Pack1Pos = new(106.867f, 7.521f, -23.726f);
    private static readonly Vector3 Pack2Pos = new(82.516f, 5.642f, -52.476f);
    private static readonly Vector3 Door1Pos = new(60.017f, 4.667f, -45.932f);
    private static readonly Vector3 GauntletCenterPos = new(-58.033f, 28.4f, -9.251f);
    private static readonly Vector3 Key2Pos = new(-71.079f, 40.741f, 65.207f);

    private bool _key1Picked;
    private bool _checkedPack1;
    private float _door1AbsentSinceSec = float.NegativeInfinity;

    private bool _sawGauntletCombat;
    private float _gauntletQuietSinceSec = float.NegativeInfinity;

    private bool _key2Picked;
    private float _door2AbsentSinceSec = float.NegativeInfinity;

    /// <inheritdoc />
    public string ScriptKey => "1062_snowcloak";

    /// <inheritdoc />
    public void Reset()
    {
        _key1Picked = false;
        _checkedPack1 = false;
        _door1AbsentSinceSec = float.NegativeInfinity;
        _sawGauntletCombat = false;
        _gauntletQuietSinceSec = float.NegativeInfinity;
        _key2Picked = false;
        _door2AbsentSinceSec = float.NegativeInfinity;
    }

    /// <inheritdoc />
    public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => ctx.StepKey switch
    {
        "key1_and_door" => TickKey1AndDoor(in ctx),
        "gauntlet_room" => TickGauntletRoom(in ctx),
        "key2_and_door" => TickKey2AndDoor(in ctx),
        _ => DutyFlowScriptResult.Fail($"Unknown Snowcloak step '{ctx.StepKey}'.")
    };

    private DutyFlowScriptResult TickKey1AndDoor(in DutyFlowScriptContext ctx)
    {
        if (ctx.LastCompletedInteractDataId == DoorToSilenceDataId)
            return DutyFlowScriptResult.Complete();

        if (ctx.LastCompletedInteractDataId == TinyKeyDataId)
            _key1Picked = true;

        var hasTinyKey = HasInteractable(in ctx, TinyKeyDataId);
        var hasDoor1 = HasInteractable(in ctx, DoorToSilenceDataId);

        if (!_key1Picked && hasTinyKey)
        {
            _door1AbsentSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.Interact(
                TinyKeyDataId,
                DutyInteractableKind.Generic,
                requiresYesNo: false,
                searchRadiusYalms: 35f,
                maxInteractDistanceYalms: 3.5f,
                fallbackPosition: Pack2Pos);
        }

        if (hasDoor1 && (_key1Picked || _checkedPack1 || ctx.ElapsedSec >= 4f))
        {
            _door1AbsentSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.Interact(
                DoorToSilenceDataId,
                DutyInteractableKind.Door,
                requiresYesNo: false,
                searchRadiusYalms: 35f,
                maxInteractDistanceYalms: 3.5f,
                fallbackPosition: Door1Pos);
        }

        if (!_key1Picked && !_checkedPack1 && ctx.ElapsedSec >= 2f)
        {
            if (HorizontalDistance(ctx.Flow.PlayerPosition, Pack1Pos) <= 4f)
            {
                _checkedPack1 = true;
            }
            else
            {
                return DutyFlowScriptResult.MoveTo(Pack1Pos, stopDistanceYalms: 3f, requestSprint: true);
            }
        }

        if (HorizontalDistance(ctx.Flow.PlayerPosition, Door1Pos) > 20f)
        {
            _door1AbsentSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.MoveTo(Door1Pos, stopDistanceYalms: 10f, requestSprint: true);
        }

        if (!hasTinyKey && !hasDoor1)
        {
            if (float.IsNegativeInfinity(_door1AbsentSinceSec))
                _door1AbsentSinceSec = ctx.ElapsedSec;
            if ((ctx.ElapsedSec - _door1AbsentSinceSec) >= 2.5f)
                return DutyFlowScriptResult.Complete();
        }
        else
        {
            _door1AbsentSinceSec = float.NegativeInfinity;
        }

        return DutyFlowScriptResult.Wait(allowCombat: false);
    }

    private DutyFlowScriptResult TickGauntletRoom(in DutyFlowScriptContext ctx)
    {
        if (ctx.Flow.InCombat)
        {
            _sawGauntletCombat = true;
            _gauntletQuietSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.Wait(allowCombat: true);
        }

        var foundEnemy = TryFindPriorityGauntletEnemy(in ctx, out var enemyPos);
        if (foundEnemy)
        {
            _gauntletQuietSinceSec = float.NegativeInfinity;
            if (HorizontalDistance(ctx.Flow.PlayerPosition, enemyPos) > 14f)
            {
                return new DutyFlowScriptResult
                {
                    Command = DutyFlowScriptCommandKind.MoveTo,
                    AllowCombat = true,
                    TargetPosition = enemyPos,
                    StopDistanceYalms = 6f,
                    RequestSprint = false
                };
            }

            return DutyFlowScriptResult.Wait(allowCombat: true);
        }

        if (float.IsNegativeInfinity(_gauntletQuietSinceSec))
            _gauntletQuietSinceSec = ctx.ElapsedSec;

        var quietLimit = _sawGauntletCombat ? 4.5f : 6.0f;
        if ((ctx.ElapsedSec - _gauntletQuietSinceSec) >= quietLimit)
            return DutyFlowScriptResult.Complete();

        return DutyFlowScriptResult.Wait(allowCombat: true);
    }

    private DutyFlowScriptResult TickKey2AndDoor(in DutyFlowScriptContext ctx)
    {
        if (ctx.LastCompletedInteractDataId == DoorToOblivionDataId)
            return DutyFlowScriptResult.Complete();

        if (ctx.LastCompletedInteractDataId == FingerOfApostateDataId)
            _key2Picked = true;

        var hasKey2 = HasInteractable(in ctx, FingerOfApostateDataId);
        var hasDoor2 = HasInteractable(in ctx, DoorToOblivionDataId);

        if (!_key2Picked && hasKey2)
        {
            _door2AbsentSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.Interact(
                FingerOfApostateDataId,
                DutyInteractableKind.Generic,
                requiresYesNo: false,
                searchRadiusYalms: 30f,
                maxInteractDistanceYalms: 3.5f,
                fallbackPosition: Key2Pos);
        }

        if (hasDoor2)
        {
            _door2AbsentSinceSec = float.NegativeInfinity;
            return DutyFlowScriptResult.Interact(
                DoorToOblivionDataId,
                DutyInteractableKind.Door,
                requiresYesNo: false,
                searchRadiusYalms: 45f,
                maxInteractDistanceYalms: 3.5f,
                fallbackPosition: Key2Pos);
        }

        if (float.IsNegativeInfinity(_door2AbsentSinceSec))
            _door2AbsentSinceSec = ctx.ElapsedSec;

        if ((ctx.ElapsedSec - _door2AbsentSinceSec) >= 3.5f)
            return DutyFlowScriptResult.Complete();

        return DutyFlowScriptResult.Wait(allowCombat: false);
    }

    private static bool HasInteractable(in DutyFlowScriptContext ctx, uint dataId)
    {
        var actors = ctx.Flow.NearbyActors.Span;
        for (var i = 0; i < actors.Length; i++)
        {
            ref readonly var actor = ref actors[i];
            if (actor.DataId == dataId && actor.IsInteractable)
                return true;
        }

        return false;
    }

    private static bool TryFindPriorityGauntletEnemy(in DutyFlowScriptContext ctx, out Vector3 position)
    {
        var actors = ctx.Flow.NearbyActors.Span;
        var playerPos = ctx.Flow.PlayerPosition;
        var foundPriority = false;
        var bestDistSq = float.MaxValue;
        position = default;

        for (var i = 0; i < actors.Length; i++)
        {
            ref readonly var actor = ref actors[i];
            if (actor.Kind != DutyFlowActorKind.Enemy || !actor.IsHostile || actor.IsDead)
                continue;
            if (MathF.Abs(actor.Position.Y - GauntletCenterPos.Y) > 8f)
                continue;
            if (HorizontalDistance(actor.Position, GauntletCenterPos) > 35f)
                continue;

            var isPriority = actor.DataId is IceBombDataId or HybridGatorDataId;
            if (foundPriority && !isPriority)
                continue;

            var dx = actor.Position.X - playerPos.X;
            var dz = actor.Position.Z - playerPos.Z;
            var distSq = (dx * dx) + (dz * dz);
            if ((isPriority && !foundPriority) || distSq < bestDistSq)
            {
                foundPriority = isPriority;
                bestDistSq = distSq;
                position = actor.Position;
            }
        }

        return bestDistSq < float.MaxValue;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dz * dz));
    }
}
