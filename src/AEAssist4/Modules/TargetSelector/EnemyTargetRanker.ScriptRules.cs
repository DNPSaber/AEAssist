using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.TargetSelector;

/// <summary>Bind immutable stage declarations once per script activation or reload.</summary>
internal sealed partial class EnemyTargetRanker
{
    private DutyEcsBlueprint? _scriptBlueprint;
    private uint _scriptTerritoryId;
    private IDutyTargetRule[]? _scriptRules;

    private HashSet<(ulong ObjectId, uint DataId, long? Priority, bool Mechanic)> _scriptTargets = new(16);
    private HashSet<(ulong ObjectId, uint DataId, long? Priority, bool Mechanic)> _nextScriptTargets = new(16);

    internal bool RefreshScriptTargets(in CombatFrame frame)
    {
        if (_scriptRules is null)
            return false;

        _nextScriptTargets.Clear();
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == 0 || entity.ObjectId == frame.Player.ObjectId
                || entity.IsDead != false || entity.IsTargetable != true || entity.CurrentHp is 0 or 1)
                continue;
            var mechanic = IsMechanicTarget(_scriptRules, in frame, in entity);
            if (!mechanic && entity.IsHostile != true)
                continue;
            var allowed = TryGetDutyPriority(_scriptRules, in frame, in entity, out var priority, out _, out _);
            if (!allowed || priority != 0 || mechanic)
                _nextScriptTargets.Add((entity.ObjectId, entity.DataId, allowed ? priority : null, mechanic));
        }
        if (_scriptTargets.SetEquals(_nextScriptTargets))
            return false;
        (_scriptTargets, _nextScriptTargets) = (_nextScriptTargets, _scriptTargets);
        return true;
    }

    internal bool BindScriptRules(uint territoryId, uint? contentId, DutyEcsBlueprint? blueprint)
    {
        if (blueprint is not null && (blueprint.TerritoryId != 0 && blueprint.TerritoryId != territoryId
            || blueprint.ContentId != 0 && blueprint.ContentId != contentId))
            blueprint = null;
        if (ReferenceEquals(_scriptBlueprint, blueprint) && _scriptTerritoryId == territoryId)
            return false;

        _scriptBlueprint = blueprint;
        _scriptTerritoryId = territoryId;
        _scriptRules = null;
        _scriptTargets.Clear();
        if (blueprint is not { TargetRuleSpecs.Count: > 0 })
            return true;

        _dutyRules.TryGetValue(territoryId, out var builtIn);
        var rules = new List<IDutyTargetRule>(blueprint.TargetRuleSpecs.Count + (builtIn?.Length ?? 0));
        foreach (var spec in blueprint.TargetRuleSpecs)
            rules.Add(new DeclarativeDutyTargetRule(spec, territoryId));
        if (builtIn is not null)
            rules.AddRange(builtIn);
        _scriptRules = rules.ToArray();
        return true;
    }

    private bool TryGetRules(uint territoryId, out IDutyTargetRule[] rules)
    {
        if (_scriptRules is not null && territoryId == _scriptTerritoryId)
        {
            rules = _scriptRules;
            return true;
        }
        return _dutyRules.TryGetValue(territoryId, out rules!);
    }
}
