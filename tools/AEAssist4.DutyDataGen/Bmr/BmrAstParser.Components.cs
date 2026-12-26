using System.Globalization;
using System.Numerics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>BmrAstParser 组件解析与基础组件映射分部类。</summary>
internal sealed partial class BmrAstParser
{
    private static BmrComponentSpec ParseComponent(
        ClassDeclarationSyntax cls,
        string file,
        NamespaceIndex index,
        BmrParsedModule mod)
    {
        var spec = new BmrComponentSpec
        {
            ClassName = cls.Identifier.ValueText,
            SourceFile = Path.GetFileName(file)
        };

        var baseType = cls.BaseList?.Types.FirstOrDefault();
        ArgumentListSyntax? baseArgs = null;
        if (baseType is PrimaryConstructorBaseTypeSyntax pbt)
        {
            spec.BaseTypeName = StripGenericArgs(LastSegment(pbt.Type.ToString()));
            baseArgs = pbt.ArgumentList;
        }
        else if (baseType is not null)
        {
            spec.BaseTypeName = StripGenericArgs(LastSegment(baseType.Type.ToString()));
            var ctor = cls.Members.OfType<ConstructorDeclarationSyntax>()
                .FirstOrDefault(c => c.Initializer?.IsKind(SyntaxKind.BaseConstructorInitializer) == true);
            baseArgs = ctor?.Initializer?.ArgumentList;
        }

        // Check custom overrides & dangerous/special hints.
        var bodyMethods = cls.Members.OfType<MethodDeclarationSyntax>().ToList();
        var bodyText = cls.ToString();
        var hasCustomOverride = false;
        foreach (var m in bodyMethods)
        {
            var mname = m.Identifier.ValueText;
            if (mname is "DrawArenaForeground" or "DrawArenaBackground" or "AddHints" or "AddGlobalHints" or "AddMovementHints" or "AddAIHints" && mname != "AddAIHints")
                continue;
            if (mname is "DrawArenaForeground" or "DrawArenaBackground" or "AddHints" or "AddGlobalHints" or "AddMovementHints")
                continue;

            if (mname == "AddAIHints")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom AddAIHints()");
            }
            else if (mname == "Update")
            {
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom Update()");
            }
            else if (mname is "OnMapEffect")
            {
                mod.Arena.IsDynamic = true;
                hasCustomOverride = true;
                spec.CustomReasons.Add($"{spec.ClassName}: custom OnMapEffect()");
            }
            else if (mname is "OnCastStarted" or "OnCastFinished" or "OnEventCast" or "OnActorCreated" or "OnActorDestroyed" or "OnStatusGain" or "OnStatusLose" or "OnEventIcon" or "OnTethered" or "OnUntethered" or "OnActorEState" or "OnActorModelStateChange" or "OnActorPlayActionTimelineEvent" or "OnActorNpcYell")
            {
                hasCustomOverride = true;
            }
        }

        if (bodyText.Contains("InteractWithTarget", StringComparison.Ordinal))
        {
            mod.HasInteractWithTarget = true;
            spec.CustomReasons.Add($"{spec.ClassName}: InteractWithTarget");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("Teleporters", StringComparison.Ordinal))
        {
            mod.HasTeleporters = true;
            spec.CustomReasons.Add($"{spec.ClassName}: Teleporters");
            hasCustomOverride = true;
        }
        if (bodyText.Contains("TemporaryObstacles", StringComparison.Ordinal))
        {
            mod.HasTemporaryObstacles = true;
            spec.CustomReasons.Add($"{spec.ClassName}: TemporaryObstacles");
            hasCustomOverride = true;
        }

        // Translate known BMR component base classes directly to Phase 2 components.
        var translated = TryTranslateBaseComponent(spec, baseArgs, cls, index, mod.ClassName);

        // If not translated directly or custom logic remains, record TODO(BMR-CUSTOM).
        if (!translated && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti" and not "BossComponent")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: untranslated component '{spec.BaseTypeName}'");
        }
        else if (spec.BaseTypeName is "BossComponent" or "GenericAOEs" or "GenericKnockback" or "GenericTowers" or "GenericBaitAway" or "GenericLineOfSightAOE" or "UniformStackSpread" or "GenericStackSpread" or "GenericGaze" or "GenericRotatingAOE" or "GenericChasingAOEs" or "GenericTwister" or "GenericWildCharge" or "InverseWildCharge" or "GenericInvincible" or "GenericProtean" or "GenericForcedMarch" or "GenericSharedTankbuster" or "GenericBaitStack" or "GenericBaitProximity")
        {
            if (spec.Emissions.Count == 0)
            {
                spec.HasCustomLogic = true;
                if (spec.CustomReasons.Count == 0)
                    spec.CustomReasons.Add($"{spec.ClassName}: custom '{spec.BaseTypeName}' subclass");
            }
        }
        else if (hasCustomOverride && spec.BaseTypeName is not "CastCounter" and not "CastCounterMulti")
        {
            spec.HasCustomLogic = true;
            if (spec.CustomReasons.Count == 0)
                spec.CustomReasons.Add($"{spec.ClassName}: custom overrides on '{spec.BaseTypeName}'");
        }

        if (spec.HasCustomLogic && spec.CustomReasons.Count > 0)
        {
            foreach (var r in spec.CustomReasons)
                mod.ModuleCustomReasons.Add(r);
        }

        return spec;
    }

    private static bool TryTranslateBaseComponent(
        BmrComponentSpec spec,
        ArgumentListSyntax? args,
        ClassDeclarationSyntax cls,
        NamespaceIndex index,
        string moduleClass)
    {
        var a = args?.Arguments;
        var owner = spec.ClassName;

        // Helper for positional/named arg lookup (index 0 is always `module`).
        ExpressionSyntax? Arg(int idx, params string[] names)
        {
            if (a is null) return null;
            foreach (var item in a.Value)
            {
                if (item.NameColon is not null)
                {
                    var n = item.NameColon.Name.Identifier.ValueText;
                    foreach (var target in names)
                    {
                        if (string.Equals(n, target, StringComparison.OrdinalIgnoreCase))
                            return item.Expression;
                    }
                }
            }
            if (idx < a.Value.Count && a.Value[idx].NameColon is null)
                return a.Value[idx].Expression;
            return null;
        }

        uint[] Aids(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is null) return [];
            return EvalUIntArray(e, index, owner, moduleClass);
        }

        float Flt(int idx, float fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalFloat(e, index, owner, out var v) && float.IsFinite(v) ? v : fallback;
        }

        int Int(int idx, int fallback, params string[] names)
        {
            var e = Arg(idx, names);
            return e is not null && TryEvalInt(e, index, owner, out var v) ? v : fallback;
        }

        BmrAoeShape Shape(int idx, params string[] names)
        {
            var e = Arg(idx, names);
            if (e is not null && TryEvalShape(e, index, owner, out var sh))
                return sh;
            return new BmrAoeShape("Circle", 5f, 0f, 0f, IsFallback: true);
        }

        switch (spec.BaseTypeName)
        {
            case "SimpleAOEs":
            case "SimpleAOEGroups":
            case "SimpleAOEGroupsByTimewindow":
            case "ProximityAOEs":
            {
                var aids = Aids(1, "aid", "aids", "actionID");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "aoe");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2,
                    Param3 = sh.Param3,
                    Flag1 = sh.IsCharge,
                    Flag2 = spec.BaseTypeName == "ProximityAOEs"
                });
                return true;
            }
            case "ChargeAOEs":
            case "SimpleChargeAOEGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var halfW = Flt(2, 2.5f, "halfWidth", "width");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SimpleAoe",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = "Rect",
                    Param1 = 20f,
                    Param2 = halfW,
                    Flag1 = true
                });
                return true;
            }
            case "CastLineOfSightAOE":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var maxR = Flt(2, 30f, "maxRange");
                var rect = Arg(4, "rect")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                var blockers = ExtractBlockerOids(cls, index);
                if (blockers.Length == 0)
                {
                    spec.HasCustomLogic = true;
                    spec.CustomReasons.Add($"{spec.ClassName}: CastLineOfSightAOE blocker OIDs could not be resolved statically");
                }
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineOfSight",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = blockers,
                    Param1 = maxR,
                    Flag1 = rect
                });
                return true;
            }
            case "SpreadFromCastTargets":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var radius = Flt(2, 5f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = radius
                });
                return true;
            }
            case "SpreadFromIcon":
            {
                var icons = Aids(1, "spreadIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 5f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SpreadFromIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "StackWithCastTargets":
            case "DonutStack":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var outer = Flt(2, 6f, "radius", "outerRadius");
                var isDonut = spec.BaseTypeName == "DonutStack";
                var inner = isDonut ? Flt(3, 4f, "innerRadius") : 0f;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithCast",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = outer,
                    Param2 = inner,
                    Flag1 = isDonut
                });
                return true;
            }
            case "StackWithIcon":
            {
                var icons = Aids(1, "stackIcon", "iconID", "icon");
                var aids = Aids(2, "aid");
                var radius = Flt(3, 6f, "radius");
                var delay = Flt(4, 5f, "activationDelay");
                if (icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StackWithIcon",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = radius,
                    DurationSec = delay > 0.5f ? delay : 5f
                });
                return true;
            }
            case "LineStack":
            {
                var icons = Aids(1, "iconID", "icon");
                var markerAid = Arg(1, "aidMarker") is { } m ? EvalUIntArray(m, index, owner, moduleClass) : [];
                var aids = Aids(2, "aid", "aidResolve");
                var delay = Flt(3, 6.2f, "activationDelay");
                var range = Flt(4, 50f, "range");
                var halfW = Flt(5, 2.5f, "halfWidth");
                if (aids.Length == 0 && icons.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "LineStack",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    SecondaryActionIds = markerAid,
                    Param1 = range,
                    Param2 = halfW,
                    DurationSec = delay > 0.5f ? delay : 6.2f
                });
                return true;
            }
            case "BaitAwayCast":
            case "BaitAwayChargeCast":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var sh = Shape(2, "shape", "radius", "halfWidth");
                var isTb = Arg(3, "tankbuster")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = spec.BaseTypeName == "BaitAwayChargeCast" ? "Rect" : sh.Kind,
                    Param1 = spec.BaseTypeName == "BaitAwayChargeCast" ? 20f : sh.Param1,
                    Param2 = spec.BaseTypeName == "BaitAwayChargeCast" ? Flt(2, 2.5f, "halfWidth") : sh.Param2,
                    Flag1 = isTb
                });
                return true;
            }
            case "BaitAwayIcon":
            case "BaitAwayIconMulti":
            {
                var sh = Shape(1, "shape", "radius");
                var icons = Aids(2, "iconID", "icon");
                var aids = Aids(3, "aid");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    IconIds = icons,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "BaitAwayTethers":
            case "BaitAwayChargeTether":
            {
                var sh = Shape(1, "shape", "radius");
                var tethers = Aids(2, "tetherID", "tether");
                var aids = Aids(3, "aid");
                if (tethers.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "BaitAway",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    TetherIds = tethers,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "CastSharedTankbuster":
            {
                var aids = Aids(1, "aid");
                var r = Flt(2, 5f, "radius");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "IconSharedTankbuster":
            {
                var icons = Aids(1, "iconID", "icon");
                var aids = Aids(2, "aid");
                var r = Flt(3, 5f, "radius");
                if (icons.Length == 0 && aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "SharedTankbuster",
                    SourceComponent = spec.ClassName,
                    IconIds = icons,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Cleave":
            {
                var aids = Aids(1, "aid");
                var sh = Shape(2, "shape", "radius");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Cleave",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Shape = sh.Kind,
                    Param1 = sh.Param1,
                    Param2 = sh.Param2
                });
                return true;
            }
            case "SimpleKnockbacks":
            case "SimpleKnockbackGroups":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var dist = Flt(2, 12f, "distance");
                var kindTxt = Arg(6, "kind")?.ToString() ?? string.Empty;
                var isDrawIn = kindTxt.Contains("TowardsOrigin", StringComparison.Ordinal) || kindTxt.Contains("DirBackward", StringComparison.Ordinal);
                var isDir = kindTxt.Contains("Dir", StringComparison.Ordinal);
                var ignoreImm = Arg(3, "ignoreImmunes")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Knockback",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = MathF.Max(0.5f, dist),
                    Flag1 = !isDir,
                    Flag2 = ignoreImm,
                    Flag3 = isDrawIn
                });
                return true;
            }
            case "CastGaze":
            case "CastGazes":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var inverted = Arg(2, "inverted")?.ToString().Contains("true", StringComparison.OrdinalIgnoreCase) == true;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Gaze",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Flag1 = inverted
                });
                return true;
            }
            case "CastTowers":
            case "CastTowersOpenWorld":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 3f, "radius");
                var minS = Int(3, 1, "minSoakers");
                var maxS = Int(4, 1, "maxSoakers");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tower",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r,
                    IntParam1 = Math.Max(1, minS),
                    IntParam2 = Math.Max(1, maxS)
                });
                return true;
            }
            case "CastTwister":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                var r = Flt(2, 2f, "radius");
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Twister",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    Param1 = r
                });
                return true;
            }
            case "Voidzone":
            case "VoidzoneAtCastTarget":
            case "VoidzoneAtCastTargetGroup":
            case "PersistentInvertibleVoidzone":
            case "PersistentInvertibleVoidzoneByCast":
            {
                var r = Flt(1, 3f, "radius");
                var aids = spec.BaseTypeName.Contains("Cast", StringComparison.Ordinal) ? Aids(2, "aid", "aids") : [];
                var oids = ExtractOidReferences(cls, index);
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Voidzone",
                    SourceComponent = spec.ClassName,
                    ActionIds = aids,
                    DataIds = oids,
                    Param1 = MathF.Max(0.5f, r)
                });
                return true;
            }
            case "Adds":
            case "AddsMulti":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0)
                    oids = ExtractOidReferences(cls, index);
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = 10
                });
                return true;
            }
            case "AddsPointless":
            {
                var oids = Aids(1, "oid", "oids");
                if (oids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Adds",
                    SourceComponent = spec.ClassName,
                    DataIds = oids,
                    IntParam1 = -1
                });
                return true;
            }
            case "StretchTetherDuo":
            case "StretchTetherSingle":
            case "InterceptTether":
            case "InterceptTetherAOE":
            case "InterceptTetherStatus":
            case "TankbusterTether":
            case "Chains":
            {
                var tethers = Aids(1, "tetherID", "tether", "aid");
                var kind = spec.BaseTypeName == "Chains" ? "Chains"
                    : spec.BaseTypeName.StartsWith("Stretch", StringComparison.Ordinal) ? "StretchTether"
                    : "InterceptTether";
                var dist = Flt(2, 20f, "length", "distance", "minimumDistance");
                if (tethers.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Tether",
                    SourceComponent = spec.ClassName,
                    TetherIds = tethers,
                    StringParam = kind,
                    Param1 = MathF.Max(2f, dist)
                });
                return true;
            }
            case "RaidwideCast":
            case "RaidwideCasts":
            case "RaidwideCastDelay":
            case "RaidwideCastsDelay":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Raidwide", id, 0u, 3, "raidwide")).ToList()
                });
                return true;
            }
            case "SingleTargetCast":
            case "SingleTargetCasts":
            case "SingleTargetDelayableCast":
            case "SingleTargetDelayableCasts":
            case "SingleTargetCastDelay":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankBuster", id, 0u, 4, "tankbuster")).ToList()
                });
                return true;
            }
            case "CastInterruptHint":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("Interrupt", id, 0u, 4, "interrupt")).ToList()
                });
                return true;
            }
            case "Dispel":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Dispel", 0u, id, 3, "dispel")).ToList()
                });
                return true;
            }
            case "CleansableDebuff":
            {
                var sids = Aids(1, "sid", "statusID");
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = sids.Select(id => new BmrHintEntry("Cleanse", 0u, id, 4, "cleanse")).ToList()
                });
                return true;
            }
            case "TankSwap":
            {
                var aids = Aids(1, "aid");
                if (aids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry("TankSwap", id, 0u, 5, "tank_swap")).ToList()
                });
                return true;
            }
            case "StayMove":
            {
                // Extract SID references in class body if any.
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "StayMove",
                    SourceComponent = spec.ClassName,
                    StatusIds = sids
                });
                return true;
            }
            case "StatusDrivenForcedMarch":
            {
                var f = Flt(1, 12f, "duration");
                var fwd = Aids(2, "statusForward");
                var bwd = Aids(3, "statusBackward");
                var lft = Aids(4, "statusLeft");
                var rgt = Aids(5, "statusRight");
                if (fwd.Length == 0 && bwd.Length == 0 && lft.Length == 0 && rgt.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ForcedMarch",
                    SourceComponent = spec.ClassName,
                    StatusIds =
                    [
                        fwd.Length > 0 ? fwd[0] : 0u,
                        bwd.Length > 0 ? bwd[0] : 0u,
                        lft.Length > 0 ? lft[0] : 0u,
                        rgt.Length > 0 ? rgt[0] : 0u
                    ],
                    Param1 = MathF.Max(4f, f)
                });
                return true;
            }
            case "ThinIce":
            {
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "ThinIce",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sids[0]],
                    Param1 = Flt(1, 10f, "distance")
                });
                return true;
            }
            case "TemporaryMisdirection":
            {
                // BMR ctor takes an ActionID in arg 1, NOT a StatusID. Resolve real misdirection SID from class body or default 1422u.
                var sids = ExtractSidReferences(cls, index);
                var sid = sids.FirstOrDefault(s => s is 1422u or 2652u or 2936u or 3694u or 3909u);
                if (sid == 0u) sid = 1422u;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Misdirection",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sid]
                });
                return true;
            }
            case "CastHint":
            case "SingleTargetInstant":
            case "RaidwideInstant":
            {
                var aids = Aids(1, "aid", "aids");
                if (aids.Length == 0) return false;
                var hintText = Arg(2, "hint")?.ToString() ?? string.Empty;
                var kind = spec.BaseTypeName switch
                {
                    "SingleTargetInstant" => "TankBuster",
                    "RaidwideInstant" => "Raidwide",
                    _ when hintText.Contains("Raidwide", StringComparison.OrdinalIgnoreCase) => "Raidwide",
                    _ when hintText.Contains("Tankbuster", StringComparison.OrdinalIgnoreCase) => "TankBuster",
                    _ when hintText.Contains("Interrupt", StringComparison.OrdinalIgnoreCase) => "Interrupt",
                    _ => "Mitigation"
                };
                var code = kind.ToLowerInvariant();
                var sev = kind is "TankBuster" or "Interrupt" ? (byte)4 : (byte)3;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "Hints",
                    SourceComponent = spec.ClassName,
                    Hints = aids.Select(id => new BmrHintEntry(kind, id, 0u, sev, code)).ToList()
                });
                return true;
            }
            case "DirectionalParry":
            {
                var sids = ExtractSidReferences(cls, index);
                if (sids.Length == 0) return false;
                spec.Emissions.Add(new BmrEmission
                {
                    Kind = "DirectionalParry",
                    SourceComponent = spec.ClassName,
                    StatusIds = [sids[0]]
                });
                return true;
            }
            default:
                return false;
        }
    }
}
