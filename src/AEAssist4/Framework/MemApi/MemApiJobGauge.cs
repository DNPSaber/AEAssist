using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Game.ClientState.JobGauge.Enums;
using Dalamud.Game.ClientState.JobGauge.Types;
using Dalamud.Plugin.Services;
using ClientStructsGame = FFXIVClientStructs.FFXIV.Client.Game;
using ClientStructsGauge = FFXIVClientStructs.FFXIV.Client.Game.Gauge;

namespace AEAssist4.Framework.MemApi;

// 职业量表 MemApi 适配器：负责 Dalamud 枚举镜像与数组字段映射，
// 计时一律钳制为非负，未识别枚举值统一降级为 None，避免单职业差异导致整帧无法发布。
[Service(typeof(IMemApiJobGauge))]
internal sealed class MemApiJobGauge : IMemApiJobGauge
{
    private readonly IJobGauges _jobGauges;
    private readonly IBuddyList _buddyList;

    public MemApiJobGauge(IJobGauges jobGauges, IBuddyList buddyList)
    {
        _jobGauges = jobGauges;
        _buddyList = buddyList;
    }

    public PaladinGauge Paladin => new(_jobGauges.Get<PLDGauge>().OathGauge);

    public WarriorGauge Warrior => new(_jobGauges.Get<WARGauge>().BeastGauge);

    public DarkKnightGauge DarkKnight
    {
        get
        {
            var g = _jobGauges.Get<DRKGauge>();
            return new DarkKnightGauge(g.Blood, g.HasDarkArts, Ms(g.DarksideTimeRemaining), Ms(g.ShadowTimeRemaining),
                MapDeliriumStep(g.DeliriumComboStep));
        }
    }

    public GunbreakerGauge Gunbreaker
    {
        get
        {
            var g = _jobGauges.Get<GNBGauge>();
            return new GunbreakerGauge(g.Ammo, g.AmmoComboStep);
        }
    }

    public MonkGauge Monk
    {
        get
        {
            var g = _jobGauges.Get<MNKGauge>();
            // 三格阴阳光源读三个具名槽位（`BeastChakra1..3`），不用 `MNKGauge.BeastChakra` 那个数组——
            // 契约侧本来就是三个具名参数，摊平这一步就不存在了。
            return new MonkGauge(g.Chakra, MapBeastChakra(g.BeastChakra1), MapBeastChakra(g.BeastChakra2), MapBeastChakra(g.BeastChakra3),
                MapNadi(g.Nadi), g.OpoOpoFury, g.RaptorFury, g.CoeurlFury, Ms(g.BlitzTimeRemaining));
        }
    }

    public DragoonGauge Dragoon
    {
        get
        {
            var g = _jobGauges.Get<DRGGauge>();
            return new DragoonGauge(g.EyeCount, g.FirstmindsFocusCount, g.IsLOTDActive, Ms(g.LOTDTimer));
        }
    }

    public NinjaGauge Ninja
    {
        get
        {
            var g = _jobGauges.Get<NINGauge>();
            return new NinjaGauge(g.Ninki, g.Kazematoi);
        }
    }

    public SamuraiGauge Samurai
    {
        get
        {
            var g = _jobGauges.Get<SAMGauge>();
            return new SamuraiGauge(g.Kenki, g.MeditationStacks, MapSen(g.Sen), MapKaeshi(g.Kaeshi));
        }
    }

    public ReaperGauge Reaper
    {
        get
        {
            var g = _jobGauges.Get<RPRGauge>();
            return new ReaperGauge(g.Soul, g.Shroud, g.VoidShroud, g.LemureShroud, Ms(g.EnshroudedTimeRemaining));
        }
    }

    public ViperGauge Viper
    {
        get
        {
            var g = _jobGauges.Get<VPRGauge>();
            return new ViperGauge(g.RattlingCoilStacks, g.SerpentOffering, g.AnguineTribute, MapDreadCombo(g.DreadCombo), MapSerpentCombo(g.SerpentCombo));
        }
    }

    public BardGauge Bard
    {
        get
        {
            var g = _jobGauges.Get<BRDGauge>();
            var coda = g.Coda;
            return new BardGauge(MapSong(g.Song), Ms(g.SongTimer), g.Repertoire, g.SoulVoice,
                CodaAt(coda, 0), CodaAt(coda, 1), CodaAt(coda, 2))
            {
                LastSong = MapSong(g.LastSong)
            };
        }
    }

    public MachinistGauge Machinist
    {
        get
        {
            var g = _jobGauges.Get<MCHGauge>();
            return new MachinistGauge(g.Heat, g.Battery, g.IsOverheated, g.IsRobotActive,
                Ms(g.OverheatTimeRemaining), Ms(g.SummonTimeRemaining), g.LastSummonBatteryPower);
        }
    }

    public DancerGauge Dancer
    {
        get
        {
            var g = _jobGauges.Get<DNCGauge>();
            return new DancerGauge(g.Esprit, g.Feathers, g.CompletedSteps, g.IsDancing, g.NextStep);
        }
    }

    public BlackMageGauge BlackMage
    {
        get
        {
            var g = _jobGauges.Get<BLMGauge>();
            return new BlackMageGauge(g.PolyglotStacks, g.UmbralIceStacks, g.AstralFireStacks, g.UmbralHearts,
                g.AstralSoulStacks, Ms(g.EnochianTimer), g.IsParadoxActive, g.InUmbralIce, g.InAstralFire, g.IsEnochianActive);
        }
    }

    public SummonerGauge Summoner
    {
        get
        {
            var g = _jobGauges.Get<SMNGauge>();
            // `Attunement` 已弃用，等价读数是 `AttunementCount`（`AttunementType` 本来就是这个字段的搭档）。
            return new SummonerGauge(g.AttunementCount, Ms(g.AttunementTimerRemaining), Ms(g.SummonTimerRemaining),
                g.AetherflowStacks, g.HasAetherflowStacks, MapPet(g.ReturnSummon), MapPetGlam(g.ReturnSummonGlam), MapAttunement(g.AttunementType),
                g.IsBahamutReady, g.IsPhoenixReady, g.IsIfritReady, g.IsTitanReady, g.IsGarudaReady,
                g.IsIfritAttuned, g.IsTitanAttuned, g.IsGarudaAttuned)
            {
                // `ReturnSummon` 在宝石兽离场后仍可能保留旧值，宠物在场只能问宠物列表。
                HasPet = HasPet
            };
        }
    }

    public RedMageGauge RedMage
    {
        get
        {
            var g = _jobGauges.Get<RDMGauge>();
            return new RedMageGauge(g.WhiteMana, g.BlackMana, g.ManaStacks);
        }
    }

    public WhiteMageGauge WhiteMage
    {
        get
        {
            var g = _jobGauges.Get<WHMGauge>();
            return new WhiteMageGauge(g.Lily, g.BloodLily, Ms(g.LilyTimer));
        }
    }

    public ScholarGauge Scholar
    {
        get
        {
            var g = _jobGauges.Get<SCHGauge>();
            return new ScholarGauge(g.Aetherflow, g.FairyGauge, Ms(g.SeraphTimer), MapDismissedFairy(g.DismissedFairy))
            {
                // DismissedFairy 只是"上一次被遣散的妖精"，妖精在不在场只能问宠物列表。
                HasPet = HasPet
            };
        }
    }

    public AstrologianGauge Astrologian
    {
        get
        {
            var g = _jobGauges.Get<ASTGauge>();
            // 三张抽牌（`ASTGauge.DrawnCards` 数组）已弃用，改用三个具名槽位。
            return new AstrologianGauge(MapCard(g.Card1), MapCard(g.Card2), MapCard(g.Card3),
                MapCard(g.DrawnCrownCard), MapDraw(g.ActiveDraw));
        }
    }

    public SageGauge Sage
    {
        get
        {
            var g = _jobGauges.Get<SGEGauge>();
            return new SageGauge(g.Addersgall, g.Addersting, g.Eukrasia, Ms(g.AddersgallTimer));
        }
    }

    public PictomancerGauge Pictomancer
    {
        get
        {
            var g = _jobGauges.Get<PCTGauge>();
            return new PictomancerGauge(g.PalleteGauge, g.Paint, MapCanvasFlags(g.CanvasFlags), MapCreatureFlags(g.CreatureFlags));
        }
    }

    public unsafe BeastmasterGauge Beastmaster
    {
        get
        {
            ClientStructsGame.JobGaugeManager* mgr;
            try
            {
                mgr = ClientStructsGame.JobGaugeManager.Instance();
            }
            catch (InvalidOperationException boundaryError)
            {
                BoundaryDiagnostics.Record(boundaryError);
                return default;
            }
            if (mgr == null || mgr->ClassJobId != (byte)JobId.Beastmaster)
                return default;
            var g = mgr->Beastmaster;
            return new BeastmasterGauge(
                g.TPGauge,
                g.PetTPGauge,
                g.PetTPAtLastUse,
                g.ActiveBattlehorn,
                g.InstinctualComboState,
                MapBeastmasterAffinity(g.CurrentAffinity),
                g.ChainCount,
                g.KinshipState,
                g.InstinctState);
        }
    }

    public bool HasPet => _buddyList.PetBuddy != null;

    // 计时钳到非负：来源的 short 字段在"没有计时"时可能给负值，负的剩余时间对作者没有意义，只会写出错的分支。
    private static long Ms(long value) => Math.Max(0L, value);

    // ── 定长槽摊平：来源是数组，契约是固定几个具名槽位（先例是 BardGauge 把 Coda 摊成 Coda1/2/3）──
    //
    // 只剩 `CodaAt` 一个：阴阳三格与抽牌三张的来源数组都不再使用，直接读具名成员
    // （`BeastChakra1..3` / `Card1..3`），不需要摊平。

    // 来源给多了只取前几个，给少了补 None；带长度检查，所以来源数组真实长度是多少都不会越界。
    private static BardCoda CodaAt(Song[] slots, int index)
        => index < slots.Length ? MapCoda(slots[index]) : BardCoda.None;

    // ── 枚举镜像：值对齐来源，不认识的值退化成"无"（无 None 哨兵的 DeliriumStep / Draw 退回首项 0）──

    private static DarkKnightDeliriumStep MapDeliriumStep(DeliriumStep value) => value switch
    {
        DeliriumStep.Comeuppance => DarkKnightDeliriumStep.Comeuppance,
        DeliriumStep.Torcleaver => DarkKnightDeliriumStep.Torcleaver,
        _ => DarkKnightDeliriumStep.ScarletDelirium
    };

    private static MonkBeastChakra MapBeastChakra(BeastChakra value) => value switch
    {
        BeastChakra.OpoOpo => MonkBeastChakra.OpoOpo,
        BeastChakra.Raptor => MonkBeastChakra.Raptor,
        BeastChakra.Coeurl => MonkBeastChakra.Coeurl,
        _ => MonkBeastChakra.None
    };

    private static MonkNadi MapNadi(Nadi value)
    {
        var hasLunar = (value & Nadi.Lunar) != 0;
        var hasSolar = (value & Nadi.Solar) != 0;
        return (hasLunar, hasSolar) switch
        {
            (true, true) => MonkNadi.Both,
            (true, false) => MonkNadi.Lunar,
            (false, true) => MonkNadi.Solar,
            _ => MonkNadi.None
        };
    }

    // 印是标志位：逐位搬，来源多出来的位直接丢掉，不会漏成这样或那样的组合。
    private static SamuraiSen MapSen(Sen value)
    {
        var result = SamuraiSen.None;
        if ((value & Sen.Setsu) != 0) result |= SamuraiSen.Setsu;
        if ((value & Sen.Getsu) != 0) result |= SamuraiSen.Getsu;
        if ((value & Sen.Ka) != 0) result |= SamuraiSen.Ka;
        return result;
    }

    private static SamuraiKaeshi MapKaeshi(Kaeshi value) => value switch
    {
        Kaeshi.Higanbana => SamuraiKaeshi.Higanbana,
        Kaeshi.Goken => SamuraiKaeshi.Goken,
        Kaeshi.Setsugekka => SamuraiKaeshi.Setsugekka,
        Kaeshi.Namikiri => SamuraiKaeshi.Namikiri,
        _ => SamuraiKaeshi.None
    };

    private static ViperDreadCombo MapDreadCombo(DreadCombo value) => value switch
    {
        DreadCombo.Dreadwinder => ViperDreadCombo.Dreadwinder,
        DreadCombo.HuntersCoil => ViperDreadCombo.HuntersCoil,
        DreadCombo.SwiftskinsCoil => ViperDreadCombo.SwiftskinsCoil,
        DreadCombo.PitOfDread => ViperDreadCombo.PitOfDread,
        DreadCombo.HuntersDen => ViperDreadCombo.HuntersDen,
        DreadCombo.SwiftskinsDen => ViperDreadCombo.SwiftskinsDen,
        _ => ViperDreadCombo.None
    };

    private static ViperSerpentCombo MapSerpentCombo(SerpentCombo value) => value switch
    {
        SerpentCombo.DeathRattle => ViperSerpentCombo.DeathRattle,
        SerpentCombo.LastLash => ViperSerpentCombo.LastLash,
        SerpentCombo.FirstLegacy => ViperSerpentCombo.FirstLegacy,
        SerpentCombo.SecondLegacy => ViperSerpentCombo.SecondLegacy,
        SerpentCombo.ThirdLegacy => ViperSerpentCombo.ThirdLegacy,
        SerpentCombo.FourthLegacy => ViperSerpentCombo.FourthLegacy,
        _ => ViperSerpentCombo.None
    };

    // 来源把同一首歌用四个拼法表示（当前、上次唱过、以及两种尾声），这里都认；
    // 认不出来的（含尾声位）一律是"无战歌"，不会误报成某一首。
    private static BardSong MapSong(Song value) => value switch
    {
        Song.MagesBallad or Song.MagesBalladLastPlayed => BardSong.MagesBallad,
        Song.ArmysPaeon or Song.ArmysPaeonLastPlayed => BardSong.ArmysPaeon,
        Song.WanderersMinuet or Song.WanderersMinuetLastPlayed => BardSong.WanderersMinuet,
        _ => BardSong.None
    };

    // 尾声槽里的取值来源与战歌共用同一个枚举，两套拼法（1/2/3 与 16/32/64）都认。
    private static BardCoda MapCoda(Song value) => value switch
    {
        Song.MagesBallad or Song.MagesBalladCoda => BardCoda.Mage,
        Song.ArmysPaeon or Song.ArmysPaeonCoda => BardCoda.Army,
        Song.WanderersMinuet or Song.WanderersMinuetCoda => BardCoda.Wanderer,
        _ => BardCoda.None
    };

    private static SummonerPet MapPet(SummonPet value) => value switch
    {
        SummonPet.Carbuncle => SummonerPet.Carbuncle,
        _ => SummonerPet.None
    };

    private static SummonerPetGlam MapPetGlam(PetGlam value) => value switch
    {
        PetGlam.Emerald => SummonerPetGlam.Emerald,
        PetGlam.Topaz => SummonerPetGlam.Topaz,
        PetGlam.Ruby => SummonerPetGlam.Ruby,
        PetGlam.Carbuncle => SummonerPetGlam.Carbuncle,
        PetGlam.Ifrit => SummonerPetGlam.Ifrit,
        PetGlam.Titan => SummonerPetGlam.Titan,
        PetGlam.Garuda => SummonerPetGlam.Garuda,
        _ => SummonerPetGlam.None
    };

    private static SummonerAttunement MapAttunement(SummonAttunement value) => value switch
    {
        SummonAttunement.Ifrit => SummonerAttunement.Ifrit,
        SummonAttunement.Titan => SummonerAttunement.Titan,
        SummonAttunement.Garuda => SummonerAttunement.Garuda,
        _ => SummonerAttunement.None
    };

    private static ScholarDismissedFairy MapDismissedFairy(DismissedFairy value) => value switch
    {
        DismissedFairy.Eos => ScholarDismissedFairy.Eos,
        DismissedFairy.Selene => ScholarDismissedFairy.Selene,
        _ => ScholarDismissedFairy.None
    };

    private static AstrologianCard MapCard(CardType value) => value switch
    {
        CardType.Balance => AstrologianCard.Balance,
        CardType.Bole => AstrologianCard.Bole,
        CardType.Arrow => AstrologianCard.Arrow,
        CardType.Spear => AstrologianCard.Spear,
        CardType.Ewer => AstrologianCard.Ewer,
        CardType.Spire => AstrologianCard.Spire,
        CardType.Lord => AstrologianCard.Lord,
        CardType.Lady => AstrologianCard.Lady,
        _ => AstrologianCard.None
    };

    private static AstrologianDraw MapDraw(DrawType value) => value switch
    {
        DrawType.Umbral => AstrologianDraw.Umbral,
        _ => AstrologianDraw.Astral
    };

    // 画布与生物画都是标志位：逐位搬，来源多出来的位丢掉。
    private static PictomancerCanvasFlags MapCanvasFlags(CanvasFlags value)
    {
        var result = PictomancerCanvasFlags.None;
        if ((value & CanvasFlags.Pom) != 0) result |= PictomancerCanvasFlags.Pom;
        if ((value & CanvasFlags.Wing) != 0) result |= PictomancerCanvasFlags.Wing;
        if ((value & CanvasFlags.Claw) != 0) result |= PictomancerCanvasFlags.Claw;
        if ((value & CanvasFlags.Maw) != 0) result |= PictomancerCanvasFlags.Maw;
        if ((value & CanvasFlags.Weapon) != 0) result |= PictomancerCanvasFlags.Weapon;
        if ((value & CanvasFlags.Landscape) != 0) result |= PictomancerCanvasFlags.Landscape;
        return result;
    }

    private static PictomancerCreatureFlags MapCreatureFlags(CreatureFlags value)
    {
        var result = PictomancerCreatureFlags.None;
        if ((value & CreatureFlags.Pom) != 0) result |= PictomancerCreatureFlags.Pom;
        if ((value & CreatureFlags.Wings) != 0) result |= PictomancerCreatureFlags.Wings;
        if ((value & CreatureFlags.Claw) != 0) result |= PictomancerCreatureFlags.Claw;
        if ((value & CreatureFlags.MooglePortait) != 0) result |= PictomancerCreatureFlags.MooglePortrait;
        if ((value & CreatureFlags.MadeenPortrait) != 0) result |= PictomancerCreatureFlags.MadeenPortrait;
        return result;
    }

    private static BeastmasterAffinity MapBeastmasterAffinity(ClientStructsGauge.BeastmasterAffinity value) => value switch
    {
        ClientStructsGauge.BeastmasterAffinity.Volant => BeastmasterAffinity.Volant,
        ClientStructsGauge.BeastmasterAffinity.Rampant => BeastmasterAffinity.Rampant,
        ClientStructsGauge.BeastmasterAffinity.Durant => BeastmasterAffinity.Durant,
        ClientStructsGauge.BeastmasterAffinity.Eldritch => BeastmasterAffinity.Eldritch,
        ClientStructsGauge.BeastmasterAffinity.Sunstrider => BeastmasterAffinity.Sunstrider,
        ClientStructsGauge.BeastmasterAffinity.Moonstalker => BeastmasterAffinity.Moonstalker,
        _ => BeastmasterAffinity.None
    };
}
