using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.DutyDataGen;

/// <summary>
/// 分组机制与攻略配置静态防退化护栏检查器：
/// 1. 检查 <c>OnEventIcon</c> 覆写是否忽略 <c>targetEntityId</c> 而误读 <c>actor.PartySlot</c>/<c>actor.EntityId</c>；
/// 2. 检查 <c>TowerComponent</c>/<c>Towers</c> 构造与 <c>SlotCandidateSpec</c>/<c>TowerSpec</c> 初始化中的常量 <c>MinSoakers &gt; MaxSoakers</c>；
/// 3. 检查 <c>for</c>/<c>foreach</c> 循环体内无条件覆写 <c>SubmitGoal(...)</c>；
/// 4. 检查 <c>strategies.json</c> 方案、职能优先级、选项、疾跑窗、编排提示及 <c>waymarks.json</c> 标点锚点完整性。
/// </summary>
internal static class GroupingGuardrailChecker
{
    /// <summary>对一组脚本源码执行全部 Roslyn AST 防退化静态检查。</summary>
    public static void CheckSyntaxTrees(string groupKey, ScriptSource[] sources, Action<string> addError)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(addError);

        for (var i = 0; i < sources.Length; i++)
        {
            var src = sources[i];
            if (string.IsNullOrEmpty(src.SourceText))
                continue;

            var tree = CSharpSyntaxTree.ParseText(src.SourceText, path: src.RelativePath);
            var root = tree.GetRoot();
            CheckOnEventIconTargetEntityId(groupKey, src.RelativePath, root, addError);
            CheckSoakerBounds(groupKey, src.RelativePath, root, addError);
            CheckLoopUnconditionalSubmitGoal(groupKey, src.RelativePath, root, addError);
        }
    }

    /// <summary>校验单份攻略文档的方案、选项、疾跑窗、编排与标点引用完整性。</summary>
    public static void ValidateStrategiesIntegrity(
        string dutyKey,
        DutyStrategiesDocument doc,
        DutyWaymarksDocument? waymarks,
        Action<string> addError)
    {
        ArgumentNullException.ThrowIfNull(doc);
        ArgumentNullException.ThrowIfNull(addError);

        if (doc.Strategies is null || doc.Strategies.Count == 0)
        {
            addError($"[{dutyKey}] Strategies document must define at least one strategy profile.");
            return;
        }

        for (var p = 0; p < doc.Strategies.Count; p++)
        {
            var profile = doc.Strategies[p];
            if (profile is null)
            {
                addError($"[{dutyKey}] Strategy profile #{p} is null.");
                continue;
            }

            var profileLabel = string.IsNullOrWhiteSpace(profile.StrategyId) ? $"#{p}" : profile.StrategyId.Trim();
            var profileScope = $"[{dutyKey}:{profileLabel}]";

            if (!string.IsNullOrWhiteSpace(profile.DutyKey)
                && !string.Equals(profile.DutyKey.Trim(), dutyKey, StringComparison.OrdinalIgnoreCase))
            {
                addError($"{profileScope} Profile dutyKey '{profile.DutyKey}' != '{dutyKey}'.");
            }

            if (string.IsNullOrWhiteSpace(profile.DisplayName))
                addError($"{profileScope} Profile displayName must not be empty.");

            ValidateRolePriorityOrder(profileScope, profile.RolePriorityOrder, addError);
            ValidateProfileOptions(profileScope, profile.Options, addError);
            ValidateSprintWindows(profileScope, profile.SprintWindows, addError);
            ValidateChoreography(profileScope, profile, waymarks, addError);
        }
    }

    private static void ValidateRolePriorityOrder(
        string profileScope,
        List<PartyPosition>? rolePriorityOrder,
        Action<string> addError)
    {
        if (rolePriorityOrder is null || rolePriorityOrder.Count != 8)
        {
            addError($"{profileScope} rolePriorityOrder must contain 8 distinct party positions (got {rolePriorityOrder?.Count ?? 0}).");
            return;
        }

        var seen = new HashSet<PartyPosition>();
        for (var i = 0; i < rolePriorityOrder.Count; i++)
        {
            var pos = rolePriorityOrder[i];
            if ((byte)pos is < (byte)PartyPosition.MT or > (byte)PartyPosition.D4)
            {
                addError($"{profileScope} rolePriorityOrder[{i}] has invalid PartyPosition value '{pos}'.");
                continue;
            }

            if (!seen.Add(pos))
                addError($"{profileScope} rolePriorityOrder contains duplicate PartyPosition '{pos}'.");
        }
    }

    private static void ValidateProfileOptions(
        string profileScope,
        Dictionary<string, string>? options,
        Action<string> addError)
    {
        if (options is null)
            return;

        foreach (var kv in options)
        {
            if (string.IsNullOrWhiteSpace(kv.Key))
                addError($"{profileScope} Options contains an empty option key.");
            else if (string.IsNullOrWhiteSpace(kv.Value))
                addError($"{profileScope} Option '{kv.Key}' must have a non-empty value.");
        }
    }

    private static void ValidateSprintWindows(
        string profileScope,
        List<StrategySprintWindowEntry>? sprintWindows,
        Action<string> addError)
    {
        if (sprintWindows is null)
            return;

        for (var i = 0; i < sprintWindows.Count; i++)
        {
            var sw = sprintWindows[i];
            if (sw is null)
            {
                addError($"{profileScope} sprintWindows[{i}] is null.");
                continue;
            }

            if (sw.OffsetMs < 0)
                addError($"{profileScope} sprintWindows[{i}] has negative offsetMs ({sw.OffsetMs}).");

            if (string.IsNullOrWhiteSpace(sw.Tag))
                addError($"{profileScope} sprintWindows[{i}] has empty tag.");
        }
    }

    private static void ValidateChoreography(
        string profileScope,
        DutyStrategyProfile profile,
        DutyWaymarksDocument? waymarks,
        Action<string> addError)
    {
        if (profile.Choreography is null || profile.Choreography.Count == 0)
            return;

        var preset = waymarks is not null
            ? ChoreographyParsing.ResolveWaymarkPreset(waymarks, profile.StrategyId)
            : null;
        var hasWaymarks = waymarks is not null;
        var seenCueIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < profile.Choreography.Count; i++)
        {
            var cue = profile.Choreography[i];
            if (cue is null || string.IsNullOrWhiteSpace(cue.Id))
            {
                addError($"{profileScope} Choreography cue #{i} has empty id.");
                continue;
            }

            var trimmedId = cue.Id.Trim();
            if (!seenCueIds.Add(trimmedId))
                addError($"{profileScope} Duplicate choreography cue id '{trimmedId}'.");

            var cueScope = $"{profileScope} cue '{trimmedId}'";
            if (cue.ResolveOffsetMs < 0)
                addError($"{cueScope} has negative resolveOffsetMs ({cue.ResolveOffsetMs}).");
            if (cue.PreMoveLeadMs < 0)
                addError($"{cueScope} has negative preMoveLeadMs ({cue.PreMoveLeadMs}).");
            if (cue.HardCommitLeadMs < 0 || cue.HardCommitLeadMs > cue.PreMoveLeadMs)
                addError($"{cueScope} has invalid hardCommitLeadMs ({cue.HardCommitLeadMs}) vs preMoveLeadMs ({cue.PreMoveLeadMs}).");
            if (cue.HoldAfterResolveMs < 0)
                addError($"{cueScope} has negative holdAfterResolveMs ({cue.HoldAfterResolveMs}).");
            if (!float.IsFinite(cue.SoftStartWeight) || cue.SoftStartWeight < 0f)
                addError($"{cueScope} has invalid softStartWeight ({cue.SoftStartWeight}).");
            if (!float.IsFinite(cue.SoftPeakWeight) || cue.SoftPeakWeight < 0f)
                addError($"{cueScope} has invalid softPeakWeight ({cue.SoftPeakWeight}).");

            var hasValidKind = ChoreographyParsing.TryParseCueKind(cue.Kind, out var kind);
            if (!hasValidKind)
                addError($"{cueScope} has invalid kind '{cue.Kind}'.");

            if (cue.Assignments is null || cue.Assignments.Count == 0)
            {
                addError($"{cueScope} has no assignments.");
                continue;
            }

            for (var a = 0; a < cue.Assignments.Count; a++)
            {
                var assign = cue.Assignments[a];
                if (assign is null || assign.Roles is null || assign.Roles.Count == 0)
                {
                    addError($"{cueScope} assignment #{a} has no roles.");
                    continue;
                }

                for (var r = 0; r < assign.Roles.Count; r++)
                {
                    if (!ChoreographyParsing.TryParseRoleToken(assign.Roles[r], out _))
                        addError($"{cueScope} assignment #{a} has invalid role '{assign.Roles[r]}'.");
                }

                if (!hasValidKind)
                    continue;

                if (kind == ChoreographyCueKind.BranchMinimax)
                {
                    var count = assign.Branches?.Count ?? 0;
                    if (count < 2 || count > 8)
                        addError($"{cueScope} assignment #{a} BranchMinimax requires 2..8 branches (got {count}).");

                    if (assign.Branches is not null)
                    {
                        for (var b = 0; b < assign.Branches.Count; b++)
                            ValidateChoreographyAnchor(cueScope, $"branch #{b}", assign.Branches[b], hasWaymarks, preset, addError);
                    }
                }
                else
                {
                    if (assign.Anchor is null)
                        addError($"{cueScope} assignment #{a} is missing anchor.");
                    else
                        ValidateChoreographyAnchor(cueScope, "anchor", assign.Anchor, hasWaymarks, preset, addError);
                }
            }
        }
    }

    private static void ValidateChoreographyAnchor(
        string cueScope,
        string label,
        ChoreographyAnchorDto? anchor,
        bool hasWaymarks,
        DutyWaymarkPreset? preset,
        Action<string> addError)
    {
        if (anchor is null)
        {
            addError($"{cueScope} {label} is null.");
            return;
        }

        if (!ChoreographyParsing.TryParseFrame(anchor.Frame, out var frame))
            addError($"{cueScope} {label} has invalid frame '{anchor.Frame}'.");
        if (!float.IsFinite(anchor.X) || !float.IsFinite(anchor.Z))
            addError($"{cueScope} {label} has non-finite x/z coordinates.");
        if (!float.IsFinite(anchor.RadiusYalms))
            addError($"{cueScope} {label} has non-finite radiusYalms.");
        if (anchor.HitboxOffsetYalms.HasValue && !float.IsFinite(anchor.HitboxOffsetYalms.Value))
            addError($"{cueScope} {label} has non-finite hitboxOffsetYalms.");
        if (!float.IsFinite(anchor.ClockwiseDeg))
            addError($"{cueScope} {label} has non-finite clockwiseDeg.");
        if (!float.IsFinite(anchor.ToleranceYalms) || anchor.ToleranceYalms <= 0f)
            addError($"{cueScope} {label} has invalid toleranceYalms ({anchor.ToleranceYalms}).");

        if (frame == ChoreographyReferenceFrame.Waymark)
        {
            if (string.IsNullOrWhiteSpace(anchor.Waymark))
            {
                addError($"{cueScope} {label} uses Waymark frame without waymark key.");
            }
            else if (hasWaymarks)
            {
                var wmKey = anchor.Waymark.Trim();
                if (preset?.Marks is null || !preset.Marks.ContainsKey(wmKey))
                    addError($"{cueScope} {label} references missing waymark '{wmKey}' in waymarks.json.");
            }
        }
    }

    private static void CheckOnEventIconTargetEntityId(
        string groupKey,
        string relPath,
        SyntaxNode root,
        Action<string> addError)
    {
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            if (method.Identifier.ValueText != "OnEventIcon")
                continue;
            if (!HasOverrideModifier(method.Modifiers))
                continue;
            if (method.ParameterList.Parameters.Count != 4)
                continue;

            SyntaxNode? body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
            if (body is null)
                continue;

            var actorParam = method.ParameterList.Parameters[0].Identifier.ValueText;
            var targetParam = method.ParameterList.Parameters[2].Identifier.ValueText;

            var referencesActorPartySlot = false;
            var referencesActorEntityId = false;
            var referencesActorDataId = false;
            var referencesTarget = false;

            foreach (var node in body.DescendantNodes())
            {
                switch (node)
                {
                    case MemberAccessExpressionSyntax ma
                        when ma.Expression is IdentifierNameSyntax receiver
                        && receiver.Identifier.ValueText == actorParam:
                    {
                        var member = ma.Name.Identifier.ValueText;
                        if (member == "PartySlot")
                            referencesActorPartySlot = true;
                        else if (member == "EntityId")
                            referencesActorEntityId = true;
                        else if (member == "DataId")
                            referencesActorDataId = true;
                        break;
                    }

                    case IdentifierNameSyntax id
                        when id.Identifier.ValueText == targetParam
                        && id.Parent is not NameColonSyntax
                        && !(id.Parent is MemberAccessExpressionSyntax parentMa && parentMa.Name == id):
                    {
                        referencesTarget = true;
                        break;
                    }

                    case InvocationExpressionSyntax inv:
                    {
                        var invokedName = GetInvokedMethodName(inv);
                        if (invokedName is "ResolveIconTargetEntityId" or "TryResolveIconTargetSlot")
                            referencesTarget = true;
                        break;
                    }
                }
            }

            // Reading actor.PartySlot is only valid when guarded by target == actor.EntityId (directly or via ResolveIconTargetEntityId);
            // merely touching targetEntityId (e.g. `if (targetEntityId == 0UL) return;`) without verifying actor.EntityId does not make actor.PartySlot safe.
            if (referencesActorPartySlot && !(referencesTarget && referencesActorEntityId))
            {
                var line = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                addError(
                    $"[script:{groupKey}] {relPath}:{line} OnEventIcon references '{actorParam}.PartySlot' without verifying recipient identity via '{targetParam}' == '{actorParam}.EntityId' / ResolveIconTargetEntityId.");
                continue;
            }

            if (referencesTarget)
                continue;

            // Allow enemy/add-specific handlers explicitly filtered by actor.DataId (when actor.PartySlot is not used).
            if (referencesActorEntityId && !referencesActorDataId)
            {
                var line = method.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                addError(
                    $"[script:{groupKey}] {relPath}:{line} OnEventIcon references '{actorParam}.PartySlot'/'{actorParam}.EntityId' without using '{targetParam}', ResolveIconTargetEntityId, or TryResolveIconTargetSlot.");
            }
        }
    }

    private static void CheckSoakerBounds(
        string groupKey,
        string relPath,
        SyntaxNode root,
        Action<string> addError)
    {
        foreach (var creation in root.DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
        {
            var explicitTypeName = creation is ObjectCreationExpressionSyntax oc
                ? GetSimpleTypeName(oc.Type)
                : InferImplicitCreationTypeName(creation);

            if (creation.ArgumentList is { Arguments: var args } && args.Count > 0)
            {
                var isTowerCtor = explicitTypeName is "TowerComponent" or "Towers"
                    || (creation is ImplicitObjectCreationExpressionSyntax
                        && FindNamedArgument(args, "defaultMinSoakers") is not null
                        && FindNamedArgument(args, "defaultMaxSoakers") is not null);

                if (isTowerCtor)
                {
                    var minArg = FindArgument(args, positionalIndex: 3, "defaultMinSoakers");
                    var maxArg = FindArgument(args, positionalIndex: 4, "defaultMaxSoakers");
                    if (minArg is not null
                        && maxArg is not null
                        && TryEvaluateConstantInt(minArg.Expression, out var minVal)
                        && TryEvaluateConstantInt(maxArg.Expression, out var maxVal)
                        && maxVal > 0
                        && minVal > maxVal)
                    {
                        var line = creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        var label = string.IsNullOrEmpty(explicitTypeName) ? "TowerComponent" : explicitTypeName;
                        addError(
                            $"[script:{groupKey}] {relPath}:{line} {label} has defaultMinSoakers ({minVal}) > defaultMaxSoakers ({maxVal}).");
                    }
                }
            }

            if (creation.Initializer is not null)
            {
                var isSpecInitializer = explicitTypeName is "SlotCandidateSpec" or "TowerSpec"
                    || creation is ImplicitObjectCreationExpressionSyntax;

                if (isSpecInitializer)
                {
                    var hasMin = false;
                    var hasMax = false;
                    long minVal = 0;
                    long maxVal = 0;

                    foreach (var assign in creation.Initializer.Expressions.OfType<AssignmentExpressionSyntax>())
                    {
                        var propName = GetSimpleTypeName(assign.Left);
                        if (propName == "MinSoakers" && TryEvaluateConstantInt(assign.Right, out var mn))
                        {
                            hasMin = true;
                            minVal = mn;
                        }
                        else if (propName == "MaxSoakers" && TryEvaluateConstantInt(assign.Right, out var mx))
                        {
                            hasMax = true;
                            maxVal = mx;
                        }
                    }

                    if (hasMin && hasMax && maxVal > 0 && minVal > maxVal)
                    {
                        var line = creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                        var label = string.IsNullOrEmpty(explicitTypeName) ? "SlotCandidateSpec" : explicitTypeName;
                        addError(
                            $"[script:{groupKey}] {relPath}:{line} {label} has MinSoakers ({minVal}) > MaxSoakers ({maxVal}).");
                    }
                }
            }
        }
    }

    private static void CheckLoopUnconditionalSubmitGoal(
        string groupKey,
        string relPath,
        SyntaxNode root,
        Action<string> addError)
    {
        foreach (var node in root.DescendantNodes())
        {
            StatementSyntax? body;
            string loopKind;
            HashSet<string> loopScopedVars;

            switch (node)
            {
                case ForStatementSyntax forStmt:
                    body = forStmt.Statement;
                    loopKind = "for";
                    loopScopedVars = CollectForLoopVars(forStmt);
                    break;

                case ForEachStatementSyntax forEachStmt:
                    body = forEachStmt.Statement;
                    loopKind = "foreach";
                    loopScopedVars = new HashSet<string>(StringComparer.Ordinal)
                    {
                        forEachStmt.Identifier.ValueText
                    };
                    break;

                default:
                    continue;
            }

            if (body is ExpressionStatementSyntax singleExpr)
            {
                if (TryFindSubmitGoalInvocation(singleExpr.Expression, out var submitInv)
                    && !HasPerIterationPartyMask(submitInv, loopScopedVars))
                {
                    var line = submitInv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    addError(
                        $"[script:{groupKey}] {relPath}:{line} Unconditional SubmitGoal(...) inside {loopKind} loop overwrites previous iterations; guard with a condition, break/return, or use SubmitSlotAssignment.");
                }
                continue;
            }

            if (body is not BlockSyntax block)
                continue;

            var statements = block.Statements;
            var hasGuardBefore = false;

            for (var i = 0; i < statements.Count; i++)
            {
                var stmt = statements[i];

                if (stmt is LocalDeclarationStatementSyntax localDecl)
                {
                    foreach (var v in localDecl.Declaration.Variables)
                        loopScopedVars.Add(v.Identifier.ValueText);
                    continue;
                }

                if (stmt is IfStatementSyntax ifStmt && ContainsLoopGuardJump(ifStmt, breakGuardsLoop: true))
                {
                    hasGuardBefore = true;
                    continue;
                }

                if (stmt is SwitchStatementSyntax switchStmt && ContainsLoopGuardJump(switchStmt, breakGuardsLoop: false))
                {
                    hasGuardBefore = true;
                    continue;
                }

                if (stmt is not ExpressionStatementSyntax exprStmt)
                    continue;

                if (!TryFindSubmitGoalInvocation(exprStmt.Expression, out var submitInv))
                    continue;

                if (hasGuardBefore)
                    continue;

                if (HasFollowingLoopExit(statements, i + 1))
                    continue;

                if (HasPerIterationPartyMask(submitInv, loopScopedVars))
                    continue;

                var line = submitInv.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                addError(
                    $"[script:{groupKey}] {relPath}:{line} Unconditional SubmitGoal(...) inside {loopKind} loop overwrites previous iterations; guard with a condition, break/return, or use SubmitSlotAssignment.");
            }
        }
    }

    private static HashSet<string> CollectForLoopVars(ForStatementSyntax forStmt)
    {
        var vars = new HashSet<string>(StringComparer.Ordinal);
        if (forStmt.Declaration is not null)
        {
            foreach (var v in forStmt.Declaration.Variables)
                vars.Add(v.Identifier.ValueText);
        }
        return vars;
    }

    private static bool ContainsLoopGuardJump(SyntaxNode root, bool breakGuardsLoop)
    {
        foreach (var child in root.DescendantNodes(n =>
            n == root
            || n is not (ForStatementSyntax
                or ForEachStatementSyntax
                or WhileStatementSyntax
                or DoStatementSyntax
                or LambdaExpressionSyntax
                or AnonymousMethodExpressionSyntax
                or LocalFunctionStatementSyntax)))
        {
            if (child is ContinueStatementSyntax or ReturnStatementSyntax)
                return true;

            if (breakGuardsLoop && child is BreakStatementSyntax && !IsInsideNestedSwitch(child, root))
                return true;
        }
        return false;
    }

    private static bool IsInsideNestedSwitch(SyntaxNode node, SyntaxNode boundary)
    {
        var cur = node.Parent;
        while (cur is not null && cur != boundary)
        {
            if (cur is SwitchStatementSyntax)
                return true;
            cur = cur.Parent;
        }
        return false;
    }

    private static bool HasFollowingLoopExit(SyntaxList<StatementSyntax> statements, int startIndex)
    {
        for (var j = startIndex; j < statements.Count; j++)
        {
            if (statements[j] is BreakStatementSyntax or ReturnStatementSyntax)
                return true;
        }
        return false;
    }

    private static bool HasPerIterationPartyMask(InvocationExpressionSyntax submitInv, HashSet<string> loopScopedVars)
    {
        if (loopScopedVars.Count == 0 || submitInv.ArgumentList.Arguments.Count == 0)
            return false;

        var argExpr = submitInv.ArgumentList.Arguments[0].Expression;
        if (argExpr is not BaseObjectCreationExpressionSyntax { Initializer: { } init })
            return false;

        foreach (var assign in init.Expressions.OfType<AssignmentExpressionSyntax>())
        {
            if (GetSimpleTypeName(assign.Left) != "TargetPartyMask")
                continue;

            foreach (var id in assign.Right.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            {
                if (id.Parent is MemberAccessExpressionSyntax pma && pma.Name == id)
                    continue;
                if (loopScopedVars.Contains(id.Identifier.ValueText))
                    return true;
            }
        }
        return false;
    }

    private static bool TryFindSubmitGoalInvocation(ExpressionSyntax expr, out InvocationExpressionSyntax invocation)
    {
        if (expr is InvocationExpressionSyntax inv && GetInvokedMethodName(inv) == "SubmitGoal")
        {
            invocation = inv;
            return true;
        }
        invocation = null!;
        return false;
    }

    private static bool HasOverrideModifier(SyntaxTokenList modifiers)
    {
        for (var i = 0; i < modifiers.Count; i++)
        {
            if (modifiers[i].IsKind(SyntaxKind.OverrideKeyword))
                return true;
        }
        return false;
    }

    private static string? GetInvokedMethodName(InvocationExpressionSyntax inv) =>
        inv.Expression switch
        {
            IdentifierNameSyntax id => id.Identifier.ValueText,
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
            _ => null
        };

    private static string InferImplicitCreationTypeName(BaseObjectCreationExpressionSyntax creation)
    {
        if (creation.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax { Parent: VariableDeclarationSyntax decl } })
            return GetSimpleTypeName(decl.Type);

        return string.Empty;
    }

    private static ArgumentSyntax? FindNamedArgument(SeparatedSyntaxList<ArgumentSyntax> args, string paramName)
    {
        for (var i = 0; i < args.Count; i++)
        {
            var a = args[i];
            if (a.NameColon is not null && string.Equals(a.NameColon.Name.Identifier.ValueText, paramName, StringComparison.Ordinal))
                return a;
        }
        return null;
    }

    private static ArgumentSyntax? FindArgument(SeparatedSyntaxList<ArgumentSyntax> args, int positionalIndex, string paramName)
    {
        var named = FindNamedArgument(args, paramName);
        if (named is not null)
            return named;

        if (positionalIndex < args.Count && args[positionalIndex].NameColon is null)
            return args[positionalIndex];

        return null;
    }

    private static bool TryEvaluateConstantInt(ExpressionSyntax expr, out long value)
    {
        value = 0;
        switch (expr)
        {
            case ParenthesizedExpressionSyntax paren:
                return TryEvaluateConstantInt(paren.Expression, out value);

            case CastExpressionSyntax cast:
                return TryEvaluateConstantInt(cast.Expression, out value);

            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryMinusExpression):
                if (TryEvaluateConstantInt(unary.Operand, out var neg))
                {
                    value = -neg;
                    return true;
                }
                return false;

            case PrefixUnaryExpressionSyntax unary when unary.IsKind(SyntaxKind.UnaryPlusExpression):
                return TryEvaluateConstantInt(unary.Operand, out value);

            case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.NumericLiteralExpression):
                switch (lit.Token.Value)
                {
                    case byte b: value = b; return true;
                    case sbyte sb: value = sb; return true;
                    case short s: value = s; return true;
                    case ushort us: value = us; return true;
                    case int i: value = i; return true;
                    case uint ui: value = ui; return true;
                    case long l: value = l; return true;
                    case ulong ul when ul <= long.MaxValue: value = (long)ul; return true;
                    default: return false;
                }

            default:
                return false;
        }
    }

    private static string GetSimpleTypeName(SyntaxNode node) =>
        node switch
        {
            IdentifierNameSyntax id => id.Identifier.ValueText,
            QualifiedNameSyntax qn => qn.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aqn => aqn.Name.Identifier.ValueText,
            MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
            PredefinedTypeSyntax pt => pt.Keyword.ValueText,
            GenericNameSyntax gn => gn.Identifier.ValueText,
            _ => string.Empty
        };
}
