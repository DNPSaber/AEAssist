using AEAssist4.CombatRoutine.Contracts;

[assembly: CombatRoutinePackage("AEAssist.ACR.BaseClassAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.BaseClassAI;

/// <summary>独立的基础职业 ACR 包：在一个包内提供九个基础职业的 1–30 级循环，不依赖各特职包。</summary>
public sealed class BaseClassPackageEntry : IRoutinePackage
{
    private readonly record struct Definition(
        string RotationId,
        string Name,
        JobId BaseJob,
        Func<Rotation> CreateRotation);

    private static readonly Definition[] Definitions =
    [
        new(GladiatorRotation.RotationId, "Gladiator", JobId.Gladiator, GladiatorRotation.Create),
        new(PugilistRotation.RotationId, "Pugilist", JobId.Pugilist, PugilistRotation.Create),
        new(MarauderRotation.RotationId, "Marauder", JobId.Marauder, MarauderRotation.Create),
        new(LancerRotation.RotationId, "Lancer", JobId.Lancer, LancerRotation.Create),
        new(ArcherRotation.RotationId, "Archer", JobId.Archer, ArcherRotation.Create),
        new(ConjurerRotation.RotationId, "Conjurer", JobId.Conjurer, ConjurerRotation.Create),
        new(ThaumaturgeRotation.RotationId, "Thaumaturge", JobId.Thaumaturge, ThaumaturgeRotation.Create),
        new(ArcanistRotation.RotationId, "Arcanist", JobId.Arcanist, ArcanistRotation.Create),
        new(RogueRotation.RotationId, "Rogue", JobId.Rogue, RogueRotation.Create),
    ];

    public PackageId PackageId => new("AEAssist.ACR.BaseClassAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
        [.. Definitions.Select(static definition => new RotationInfo(
            new RotationId(definition.RotationId),
            definition.Name,
            "AEAssist4",
            [definition.BaseJob],
            MinLevel: 1,
            MaxLevel: BaseClassSupport.MaxLevelCap))];

    public Rotation CreateRotation(RotationId rotationId)
    {
        for (var i = 0; i < Definitions.Length; i++)
        {
            if (string.Equals(Definitions[i].RotationId, rotationId.Value, StringComparison.Ordinal))
                return Definitions[i].CreateRotation();
        }

        throw new ArgumentOutOfRangeException(nameof(rotationId));
    }
}
