namespace AEAssist4.Mechanics;

public sealed partial class HuntEncounterModule
{
    private bool RegisterDawntrail(uint dataId)
    {
        switch (dataId)
        {
            case 0x4396: // Cat's Eye
                Look(38510);
                Look(38511, invert: true);
                Stack(38515, 8);
                Stack(39668, 8);
                Raidwide(39887);
                ActivatePersistentComponent(new MarkedPlayer(this, 548, 38515, 39668));
                break;
            case 0x416E: // Heshuala
                Circle(39104, 5, ground: true);
                Raidwide(39105);
                ActivatePersistentComponent(new Spinshock(this));
                break;
            case 0x43DC: // Keheniheyamewi
                Circle(40063, 15);
                Circle(38651, 15);
                Donut(39807, 10, 40);
                Raidwide(38652);
                Interrupt(38653);
                Circle(38654, 6, ground: true);
                ActivatePersistentComponent(new SlipperyScatterscourge(this));
                break;
            case 0x452C: // Nechuciho
                Interrupt(39492);
                Raidwide(39491);
                Cone(39872, 30, 90);
                ActivatePersistentComponent(new WordOfTheWood(this));
                break;
            case 0x4580: // Pkuucha
                Rect(39757, 18, 8);
                Raidwide(39760);
                ActivatePersistentComponent(new MarchingSamba(this));
                break;
            case 0x452B: // Queen Hawk
                Rect(39490, 50, 2.5f);
                Tankbuster(39489);
                Raidwide(39486);
                ActivatePersistentComponent(new ResonantBuzz(this));
                break;
            case 0x4232: // Rrax Yitya
                Rect(37372, 15, 2.5f);
                ActivatePersistentComponent(new Wingblade(this));
                break;
            case 0x4395: // Sally the Sweeper
                Circle(38466, 18, ground: true);
                ActivatePersistentComponent(new CodeExecution(this));
                break;
            case 0x41FC: // Starcrier
                Circle(37038, 8);
                Donut(37039, 8, 25);
                Rect(37305, 40, 4);
                Raidwide(37163);
                Raidwide(37040);
                ActivatePersistentComponent(new MisdirectionComponent(this, 3909));
                break;
            case 0x457F: // The Raintriller
                Stack(39754, 6);
                ActivatePersistentComponent(new DoReMisery(this));
                break;
            case 0x416F: // Urna Variabilis
                Circle(39106, 20);
                Donut(39107, 8, 60);
                Stack(39115, 6);
                Raidwide(39116);
                ActivatePersistentComponent(new Magnetism(this));
                break;
            case 0x43DB: // Yehehetoauapyo
                Raidwide(39878);
                ActivatePersistentComponent(new WhirlingOmen(this));
                break;
            case 0x4544: // Arch Aethereater
                Raidwide(39840);
                Raidwide(39512);
                Raidwide(39511);
                Raidwide(39839);
                Stack(39515, 6);
                Rect(39516, 40, 5);
                Donut(39838, 6, 40);
                Donut(39830, 6, 40);
                Circle(39829, 15);
                Circle(39837, 15);
                ActivatePersistentComponent(new TemperatureChange(this, 4141, 4142));
                ActivatePersistentComponent(new SoullessStream(this));
                break;
            case 0x416D: // Atticus the Primogenitor
                Stack(39013, 6);
                Raidwide(39014);
                ActivatePersistentComponent(new BreathSequence(this));
                break;
            case 0x4571: // Crystal Incarnation
                Circle(39623, 5, ground: true);
                Cone(39624, 40, 22.5f);
                break;
            case 0x4582: // Ihnuxokiy
                Rect(39774, 50, 6);
                Tankbuster(39776);
                Raidwide(39777);
                ActivatePersistentComponent(new AbyssalSmog(this));
                break;
            case 0x452A: // Kirlirger the Abhorrent
                Cone(39466, 40, 135);
                Cone(39477, 40, 135);
                Cone(39473, 40, 135);
                Cone(39467, 40, 135);
                Cone(39538, 40, 135);
                Cone(39877, 40, 135);
                Circle(39464, 20);
                Circle(39459, 20);
                Circle(39484, 20);
                Donut(39463, 10, 40);
                Donut(39465, 10, 40);
                Donut(39875, 10, 40);
                Rect(39524, 40, 4);
                Raidwide(39481);
                Stack(39480, 6);
                break;
            case 0x4233: // Neyoozoteel
                Raidwide(38331);
                Cone(37308, 40, 60);
                Stack(37307, 5);
                ActivatePersistentComponent(new RotatingAoeComponent(this, 37373, 37375, HazardShape.Cross, 30, 3, -MathF.PI / 4, 2.4f));
                ActivatePersistentComponent(new RotatingAoeComponent(this, 37374, 37375, HazardShape.Cross, 30, 3, MathF.PI / 4, 2.4f));
                ActivatePersistentComponent(new SapSpiller(this));
                break;
            case 0x43DD: // Sansheya
                Raidwide(39288);
                Raidwide(39295);
                Stack(39296, 6);
                Donut(39284, 10, 40);
                Circle(39283, 15);
                ActivatePersistentComponent(new TemperatureChange(this, 4140));
                ActivatePersistentComponent(new MarkedPlayer(this, 23, 39285));
                ActivatePersistentComponent(new Twinscorch(this));
                break;
            case 0x4397: // The Forecaster
                Circle(38536, 6, ground: true);
                Circle(38533, 10);
                Rect(38534, 40, 20);
                Donut(38532, 5, 40);
                ActivatePersistentComponent(new SimpleAoeComponent(this, 38535, HazardShape.Cross, 40, 2.5f));
                ActivatePersistentComponent(new WeatherChannel(this));
                break;
            default:
                return false;
        }
        return true;
    }
}
