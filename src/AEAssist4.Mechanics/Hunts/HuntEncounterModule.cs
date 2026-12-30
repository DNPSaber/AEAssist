using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

// Open-world marks share territories. Keep one component set for the engaged actor.
public sealed partial class HuntEncounterModule : EncounterModule, IEncounterScript
{
    public uint DataId { get; }
    public ulong ObjectId { get; private init; }
    public string DutyKey { get; }
    public uint TerritoryId => 0;

    public HuntEncounterModule(uint dataId) : base(ArenaBoundsSpec.Unbounded())
    {
        DataId = dataId;
        DutyKey = $"hunt_{dataId}";
        OnInitializeComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public void AttachStrategyCatalog(DutyStrategyCatalog? catalog, DutyWaymarksDocument? waymarks = null) =>
        AttachExternalStrategyCatalog(catalog, waymarks);

    protected override void OnInitializeComponents()
    {
        if (!RegisterDawntrail(DataId) && !RegisterEndwalker(DataId)
            && !RegisterShadowbringers(DataId) && !RegisterStormblood(DataId))
            throw new ArgumentOutOfRangeException(nameof(DataId));
    }

    public static HuntEncounterModule? Resolve(in CombatFrame frame, HuntEncounterModule? active)
    {
        if (frame.Player.InCombat != true || frame.Player.IsDead == true
            || frame.Encounter.TerritoryId is null or 0 || frame.Encounter.ContentId is > 0
            || frame.Encounter.InMission == true || frame.Encounter.IsDungeon == true
            || frame.Encounter.InDeepDungeon == true || frame.Encounter.DutyState == DutyState.InProgress)
            return null;

        var selected = frame.CurrentTarget.ObjectId ?? frame.Player.CurrentTargetObjectId;
        var best = 0;
        uint mark = 0;
        ulong instance = 0;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy.ObjectId == 0 || enemy.InCombat != true || enemy.IsDead == true || enemy.CurrentHp == 0
                || enemy.IsHostile == false || enemy.Category != CombatEntityCategory.Hostile
                || enemy.FateId is > 0 || enemy.IsPlayerCharacter == true)
                continue;

            var name = MarkNameId(enemy.DataId);
            if (name == 0 || (enemy.BattleNpcNameId is > 0 ? enemy.BattleNpcNameId != name : enemy.IsHuntMark != true))
                continue;

            var rank = selected == enemy.ObjectId ? 3
                : active?.ObjectId == enemy.ObjectId ? 2
                : (frame.Player.ObjectId != 0 && enemy.CurrentTargetObjectId == frame.Player.ObjectId)
                    || frame.EnemyList.Contains(enemy.ObjectId) ? 1 : 0;
            if (rank <= best)
                continue;

            best = rank;
            mark = enemy.DataId;
            instance = enemy.ObjectId;
            if (best == 3)
                break;
        }

        if (best == 0)
            return null;
        return active is not null && active.ObjectId == instance && active.DataId == mark
            ? active
            : new HuntEncounterModule(mark) { ObjectId = instance };
    }

    /// <summary>判断给定 DataId 是否由内置狩猎模块覆盖。</summary>
    public static bool SupportsDataId(uint dataId) => MarkNameId(dataId) != 0;

    private static uint MarkNameId(uint dataId) => dataId switch
    {
        0x4396 => 13436, // CatsEye
        0x416E => 13157, // Heshuala
        0x43DC => 13401, // Keheniheyamewi
        0x452C => 13362, // Nechuciho
        0x4580 => 13443, // Pkuucha
        0x452B => 13361, // QueenHawk
        0x4232 => 12753, // RraxYitya
        0x4395 => 13435, // SallyTheSweeper
        0x41FC => 12692, // Starcrier
        0x457F => 13442, // TheRaintriller
        0x416F => 13158, // UrnaVariabilis
        0x43DB => 13400, // Yehehetoauapyo
        0x4544 => 13406, // ArchAethereater
        0x416D => 13156, // AtticusThePrimogenitor
        0x4571 => 13407, // CrystalIncarnation
        0x4582 => 13444, // Ihnuxokiy
        0x452A => 13360, // KirlirgerTheAbhorrent
        0x4233 => 12754, // Neyoozoteel
        0x43DD => 13399, // Sansheya
        0x4397 => 13437, // TheForecaster
        0x3671 => 10628, // Aegeiros
        0x35C0 => 10634, // ArchEta
        0x35C1 => 10633, // FanAil
        0x361B => 10631, // Gurangatch
        0x35DD => 10624, // Hulder
        0x35DF => 10629, // LunatenderQueen
        0x3609 => 10627, // Minerva
        0x360B => 10630, // MoussePrincess
        0x35FB => 10632, // Petalodus
        0x35DE => 10623, // Storsie
        0x35FC => 10626, // Sugriva
        0x35BF => 10625, // Yilan
        0x35BE => 10619, // Armstrong
        0x360A => 10617, // Burfurlur
        0x35CF => 10615, // Ker
        0x3672 => 10616, // KerShroud
        0x35DB => 10622, // NarrowRift
        0x35DC => 10621, // Ophioneus
        0x35BD => 10620, // Ruminator
        0x3670 => 10618, // Sphatika
        0x2854 => 8897, // Baal
        0x283A => 8892, // Grassman
        0x28B5 => 8912, // Huracan
        0x28B4 => 8911, // LilMurderer
        0x2874 => 8901, // Maliktender
        0x2890 => 8907, // Nariphon
        0x288F => 8906, // Nuckelavee
        0x2820 => 8655, // OPoorestPauldia
        0x2853 => 8896, // Rusalka
        0x2875 => 8902, // Sugaar
        0x2839 => 8891, // Supay
        0x281F => 8654, // TheMudman
        0x281E => 8653, // Aglaope
        0x2A03 => 8916, // ForgivenGossip
        0x298A => 8910, // ForgivenPedantry
        0x28B6 => 8915, // ForgivenRebellion
        0x2852 => 8895, // Gunitt
        0x2838 => 8890, // Ixtab
        0x2873 => 8900, // Tarchia
        0x288E => 8905, // Tyger
        0x1AC0 => 5999, // Angada
        0x1ABF => 5998, // Gajasura
        0x1AB5 => 5988, // BoneCrawler
        0x1AB2 => 5985, // Gamma
        0x1AB1 => 5984, // Okina
        0x1AB3 => 5986, // Orghana
        _ => 0
    };

    private void Circle(uint id, float radius, bool ground = false) =>
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Circle, radius,
            originSource: ground ? AoeOriginSource.CastLocation : AoeOriginSource.SourceActor));

    private void Donut(uint id, float inner, float outer) =>
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Donut, outer, inner));

    private void Cone(uint id, float range, float halfDegrees, float offsetDegrees = 0) =>
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Cone, range,
            float.DegreesToRadians(halfDegrees), facingOffsetRad: float.DegreesToRadians(offsetDegrees)));

    private void Rect(uint id, float length, float halfWidth, float back = 0) =>
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Rect, length, halfWidth, back));

    private void Charge(uint id, float halfWidth) =>
        ActivatePersistentComponent(new SimpleAoeComponent(this, id, HazardShape.Rect, 0, halfWidth, isChargeRect: true));

    private void Stack(uint id, float radius) => ActivatePersistentComponent(new StackWithCastComponent(this, id, radius));
    private void Spread(uint id, float radius) => ActivatePersistentComponent(new SpreadFromCastComponent(this, id, radius));
    private void Look(uint id, bool invert = false) => ActivatePersistentComponent(new Gaze(this, id, invert));
    private void Push(uint id, float distance) => ActivatePersistentComponent(new Knockback(this, id, distance));
    private void Raidwide(uint id) => Hint(id, CombatHintKind.Raidwide, "raidwide");
    private void Tankbuster(uint id) => Hint(id, CombatHintKind.TankBuster, "tankbuster");
    private void Interrupt(uint id) => Hint(id, CombatHintKind.Interrupt, "interrupt");

    private void Hint(uint id, CombatHintKind kind, string code) =>
        ActivatePersistentComponent(new CombatHintsComponent(this,
            [new CombatHintRule { ActionId = id, Kind = kind, HintCode = code, Severity = 3 }]));
}
