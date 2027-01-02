using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师控制面与时间轴命名命令：兽笛切换与借用本能防御。</summary>
internal static class BeastmasterCommands
{
    public const string CommandBattlehorn1 = "util.battlehorn_1";
    public const string CommandBattlehorn2 = "util.battlehorn_2";
    public const string CommandBattlehorn3 = "util.battlehorn_3";
    public const string CommandMitSelfBorrow = "mit.self.borrow";

    /// <summary>命令规格：<c>util.battlehorn_1</c>。</summary>
    public static readonly CommandSpec SpecBattlehorn1 = AcrCommonCommands.UtilitySpec(
        "Summon the familiar assigned to Battlehorn I.", CommandBattlehorn1);

    /// <summary>命令规格：<c>util.battlehorn_2</c>。</summary>
    public static readonly CommandSpec SpecBattlehorn2 = AcrCommonCommands.UtilitySpec(
        "Summon the familiar assigned to Battlehorn II.", CommandBattlehorn2);

    /// <summary>命令规格：<c>util.battlehorn_3</c>。</summary>
    public static readonly CommandSpec SpecBattlehorn3 = AcrCommonCommands.UtilitySpec(
        "Summon the familiar assigned to Battlehorn III.", CommandBattlehorn3);

    /// <summary>命令规格：<c>mit.self.borrow</c>。</summary>
    public static readonly CommandSpec SpecMitSelfBorrow = AcrCommonCommands.MitigationSpec(
        "Borrow the active familiar's instinct while under Kinship.", CommandMitSelfBorrow);

    public static NamedCommandResult Battlehorn1(ICombatFrame frame, INamedCommandContext context) =>
        SelfOgcd(frame, BeastmasterActions.Battlehorn1, allowIdleOgcd: true);

    public static NamedCommandResult Battlehorn2(ICombatFrame frame, INamedCommandContext context) =>
        SelfOgcd(frame, BeastmasterActions.Battlehorn2, allowIdleOgcd: true);

    public static NamedCommandResult Battlehorn3(ICombatFrame frame, INamedCommandContext context) =>
        SelfOgcd(frame, BeastmasterActions.Battlehorn3, allowIdleOgcd: true);

    public static NamedCommandResult MitSelfBorrow(ICombatFrame frame, INamedCommandContext context) =>
        AcrCommonCommands.ExecuteSelfOgcd(
            frame, BeastmasterActions.Borrow, JobId.Beastmaster, BeastmasterJobFacts.MinLevel, BeastmasterJobFacts.MaxLevel);

    private static NamedCommandResult SelfOgcd(ICombatFrame frame, in ActionCatalogEntry action, bool allowIdleOgcd)
    {
        if (!BeastmasterPolicy.TryLevel(frame, out _) || !ActionReadyQuery.IsOffCooldownForCommand(frame, action))
            return NamedCommandResult.Rejected;

        var intent = IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent;
        return NamedCommandResult.Execute(allowIdleOgcd ? intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle } : intent);
    }
}
