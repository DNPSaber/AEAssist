# BMR Exported Encounter Timelines (Schema v4 Drafts)

> **Draft Notice**: These files are automatically exported **draft** encounter timelines derived from BossModReborn (BMR) `StateMachineBuilder` definitions. They are kept strictly separate from the curated production timelines in `data/packs/_official/duties/<dutyKey>/timeline/` and are **not** drop-in replacements for `Packs/_official/duties/<dutyKey>/timeline/` schedules. Review and refine phase graphs, action names, timings, and windows before promoting any timeline.

- Source BMR commit: `5497d73c` (`5497d73c5d9759c93aef04bc08bddbae46edad0d`)
- Export command: `dotnet Output/Tools/DutyDataGen/AEAssist4.DutyDataGen.dll export-bmr-timelines --bmr-dir <path-to-BossmodReborn> --out acr/config/timelines/_bmr_drafts`
- Total timelines exported: **160** (`128` with cast events, `32` with 0 cast events including `3` containing untargetable windows only)
- Unique duties covered: **96**
- Schema v4 validation:
  - `AEAssist4.Timeline.Validator --dir acr/config/timelines/_bmr_drafts` (L1 schema): **160 / 160** valid
  - `AEAssist4.Timeline.Validator validate --level=L2 --encounter <file>` (L1 + L2 phase graph): **160 / 160** pass (**0** errors, **0** warnings)
- Total events: **1724** | Total downtime windows: **82**

## Event & Window Breakdown

| Category | Count | Representation in Schema v4 |
|---|---:|---|
| Raidwide | 302 | `kind: "Raidwide"` (`severity: "High"`) |
| TankBuster | 84 | `kind: "TankBuster"` (`severity: "High"`) |
| Knockback | 8 | `kind: "Knockback"` (`severity: "Medium"`, tag `knockback-immune-valid`) |
| Positioning | 44 start / 2 end | `kind: "Mechanic"` with tags `positioning-start` (44) / `positioning-end` (2) |
| Downtime | 82 windows / 2 end tags | `windows[]` with `window: "untargetable"` (82), event tag `downtime-end` (2) |
| Other Mechanic | 1282 | `kind: "Mechanic"` without positioning/downtime-end tags (total `Mechanic` = 1330) |

## Category Summary

| Category | Timelines |
|---|---:|
| alliance | 18 |
| chaotic | 1 |
| criterion | 32 |
| deepdungeon | 1 |
| dungeon | 2 |
| extreme | 28 |
| foray | 24 |
| quantum | 1 |
| quest | 3 |
| raid | 1 |
| savage | 28 |
| trial | 4 |
| ultimate | 8 |
| unreal | 6 |
| variantcriterion | 3 |

## Exported Timelines

| ID | File | GroupID | Expansion | Category | Events | Windows | Length (ms) | Valid |
|---|---|---:|---|---|---:|---:|---:|---|
| `a10rhalgremissary` | `alliance/a10rhalgremissary.encounter.json` | 866 | Endwalker | Alliance | 6 | 0 | 35600 | OK |
| `a11byregot` | `alliance/a11byregot.encounter.json` | 866 | Endwalker | Alliance | 6 | 0 | 35600 | OK |
| `a12rhalgr` | `alliance/a12rhalgr.encounter.json` | 866 | Endwalker | Alliance | 12 | 0 | 71400 | OK |
| `a13azeyma` | `alliance/a13azeyma.encounter.json` | 866 | Endwalker | Alliance | 14 | 0 | 73300 | OK |
| `a14naldthal` | `alliance/a14naldthal.encounter.json` | 866 | Endwalker | Alliance | 8 | 3 | 66000 | OK |
| `a21nophica` | `alliance/a21nophica.encounter.json` | 911 | Endwalker | Alliance | 13 | 0 | 67900 | OK |
| `a22althyknymeia` | `alliance/a22althyknymeia.encounter.json` | 911 | Endwalker | Alliance | 0 | 0 | 10000 | OK |
| `a23halone` | `alliance/a23halone.encounter.json` | 911 | Endwalker | Alliance | 11 | 1 | 86400 | OK |
| `a24menphina` | `alliance/a24menphina.encounter.json` | 911 | Endwalker | Alliance | 21 | 1 | 94400 | OK |
| `a31thaliak` | `alliance/a31thaliak.encounter.json` | 962 | Endwalker | Alliance | 14 | 0 | 58500 | OK |
| `a32llymlaen` | `alliance/a32llymlaen.encounter.json` | 962 | Endwalker | Alliance | 13 | 0 | 83000 | OK |
| `a33oschon` | `alliance/a33oschon.encounter.json` | 962 | Endwalker | Alliance | 0 | 0 | 10000 | OK |
| `a34eulogia` | `alliance/a34eulogia.encounter.json` | 962 | Endwalker | Alliance | 17 | 0 | 111400 | OK |
| `a11prishe` | `alliance/a11prishe.encounter.json` | 1015 | Dawntrail | Alliance | 14 | 0 | 64000 | OK |
| `a12fafnir` | `alliance/a12fafnir.encounter.json` | 1015 | Dawntrail | Alliance | 15 | 0 | 69800 | OK |
| `a13arkangels` | `alliance/a13arkangels.encounter.json` | 1015 | Dawntrail | Alliance | 0 | 1 | 10000 | OK |
| `a14shadowlord` | `alliance/a14shadowlord.encounter.json` | 1015 | Dawntrail | Alliance | 14 | 0 | 80200 | OK |
| `a35shinryuparadox` | `alliance/a35shinryuparadox.encounter.json` | 1117 | Dawntrail | Alliance | 8 | 1 | 154100 | OK |
| `ch01cloudofdarkness` | `chaotic/ch01cloudofdarkness.encounter.json` | 1010 | Dawntrail | Chaotic | 16 | 0 | 114500 | OK |
| `c011nsilkie` | `criterion/c011nsilkie.encounter.json` | 878 | Endwalker | Criterion | 17 | 0 | 87700 | OK |
| `c012ngladiator` | `criterion/c012ngladiator.encounter.json` | 878 | Endwalker | Criterion | 13 | 0 | 66200 | OK |
| `c013nshadowcaster` | `criterion/c013nshadowcaster.encounter.json` | 878 | Endwalker | Criterion | 24 | 0 | 186800 | OK |
| `c011ssilkie` | `criterion/c011ssilkie.encounter.json` | 879 | Endwalker | Criterion | 17 | 0 | 87700 | OK |
| `c012sgladiator` | `criterion/c012sgladiator.encounter.json` | 879 | Endwalker | Criterion | 13 | 0 | 66200 | OK |
| `c013sshadowcaster` | `criterion/c013sshadowcaster.encounter.json` | 879 | Endwalker | Criterion | 24 | 0 | 186800 | OK |
| `c020ntrash1` | `criterion/c020ntrash1.encounter.json` | 946 | Endwalker | Criterion | 0 | 0 | 10000 | OK |
| `c021nshishio` | `criterion/c021nshishio.encounter.json` | 946 | Endwalker | Criterion | 17 | 0 | 77700 | OK |
| `c022ngorai` | `criterion/c022ngorai.encounter.json` | 946 | Endwalker | Criterion | 17 | 1 | 119200 | OK |
| `c023nmoko` | `criterion/c023nmoko.encounter.json` | 946 | Endwalker | Criterion | 14 | 1 | 99300 | OK |
| `c020strash1` | `criterion/c020strash1.encounter.json` | 947 | Endwalker | Criterion | 0 | 0 | 10000 | OK |
| `c021sshishio` | `criterion/c021sshishio.encounter.json` | 947 | Endwalker | Criterion | 17 | 0 | 77700 | OK |
| `c022sgorai` | `criterion/c022sgorai.encounter.json` | 947 | Endwalker | Criterion | 17 | 1 | 119200 | OK |
| `c023smoko` | `criterion/c023smoko.encounter.json` | 947 | Endwalker | Criterion | 14 | 1 | 99300 | OK |
| `c030nislekeeper` | `criterion/c030nislekeeper.encounter.json` | 979 | Endwalker | Criterion | 4 | 0 | 34100 | OK |
| `c030nkiwakin` | `criterion/c030nkiwakin.encounter.json` | 979 | Endwalker | Criterion | 3 | 0 | 19000 | OK |
| `c030nmonk` | `criterion/c030nmonk.encounter.json` | 979 | Endwalker | Criterion | 4 | 0 | 28000 | OK |
| `c030nray` | `criterion/c030nray.encounter.json` | 979 | Endwalker | Criterion | 3 | 0 | 22100 | OK |
| `c030nsnipper` | `criterion/c030nsnipper.encounter.json` | 979 | Endwalker | Criterion | 3 | 0 | 18600 | OK |
| `c030nwoodgolem` | `criterion/c030nwoodgolem.encounter.json` | 979 | Endwalker | Criterion | 3 | 0 | 14000 | OK |
| `c031nketuduke` | `criterion/c031nketuduke.encounter.json` | 979 | Endwalker | Criterion | 16 | 0 | 102200 | OK |
| `c032nlala` | `criterion/c032nlala.encounter.json` | 979 | Endwalker | Criterion | 15 | 0 | 94000 | OK |
| `c033nstatice` | `criterion/c033nstatice.encounter.json` | 979 | Endwalker | Criterion | 28 | 1 | 217400 | OK |
| `c030sislekeeper` | `criterion/c030sislekeeper.encounter.json` | 980 | Endwalker | Criterion | 4 | 0 | 34100 | OK |
| `c030skiwakin` | `criterion/c030skiwakin.encounter.json` | 980 | Endwalker | Criterion | 3 | 0 | 19000 | OK |
| `c030smonk` | `criterion/c030smonk.encounter.json` | 980 | Endwalker | Criterion | 4 | 0 | 28000 | OK |
| `c030sray` | `criterion/c030sray.encounter.json` | 980 | Endwalker | Criterion | 3 | 0 | 22100 | OK |
| `c030ssnipper` | `criterion/c030ssnipper.encounter.json` | 980 | Endwalker | Criterion | 3 | 0 | 18600 | OK |
| `c030swoodgolem` | `criterion/c030swoodgolem.encounter.json` | 980 | Endwalker | Criterion | 3 | 0 | 14000 | OK |
| `c031sketuduke` | `criterion/c031sketuduke.encounter.json` | 980 | Endwalker | Criterion | 16 | 0 | 102200 | OK |
| `c032slala` | `criterion/c032slala.encounter.json` | 980 | Endwalker | Criterion | 15 | 0 | 94000 | OK |
| `c033sstatice` | `criterion/c033sstatice.encounter.json` | 980 | Endwalker | Criterion | 28 | 1 | 217400 | OK |
| `dd180dendainsonne` | `deepdungeon/dd180dendainsonne.encounter.json` | 216 | Heavensward | DeepDungeon | 0 | 0 | 10000 | OK |
| `d150xelphatolswiftbeak` | `dungeon/d150xelphatolswiftbeak.encounter.json` | 182 | Heavensward | Dungeon | 0 | 0 | 10000 | OK |
| `d050forgivenprejudice` | `dungeon/d050forgivenprejudice.encounter.json` | 659 | Shadowbringers | Dungeon | 0 | 0 | 10000 | OK |
| `ex4ifrit` | `extreme/ex4ifrit.encounter.json` | 63 | RealmReborn | Extreme | 2 | 0 | 30400 | OK |
| `ex3titan` | `extreme/ex3titan.encounter.json` | 64 | RealmReborn | Extreme | 9 | 2 | 54700 | OK |
| `ex2garuda` | `extreme/ex2garuda.encounter.json` | 65 | RealmReborn | Extreme | 4 | 5 | 76400 | OK |
| `ex2ravana` | `extreme/ex2ravana.encounter.json` | 87 | Heavensward | Extreme | 11 | 0 | 157000 | OK |
| `ex3thordan` | `extreme/ex3thordan.encounter.json` | 91 | Heavensward | Extreme | 26 | 1 | 142400 | OK |
| `ex4sephirot` | `extreme/ex4sephirot.encounter.json` | 135 | Heavensward | Extreme | 0 | 0 | 10000 | OK |
| `ex5nidhogg` | `extreme/ex5nidhogg.encounter.json` | 170 | Heavensward | Extreme | 9 | 3 | 93000 | OK |
| `ex6sophia` | `extreme/ex6sophia.encounter.json` | 184 | Heavensward | Extreme | 16 | 2 | 89900 | OK |
| `ex7zurvan` | `extreme/ex7zurvan.encounter.json` | 224 | Heavensward | Extreme | 0 | 0 | 10000 | OK |
| `ex3shinryu` | `extreme/ex3shinryu.encounter.json` | 278 | Stormblood | Extreme | 1 | 0 | 10000 | OK |
| `ex6byakko` | `extreme/ex6byakko.encounter.json` | 291 | Stormblood | Extreme | 25 | 0 | 144200 | OK |
| `ex7suzaku` | `extreme/ex7suzaku.encounter.json` | 597 | Stormblood | Extreme | 9 | 2 | 85500 | OK |
| `ex8seiryu` | `extreme/ex8seiryu.encounter.json` | 638 | Stormblood | Extreme | 1 | 1 | 43700 | OK |
| `ex2hydaelyn` | `extreme/ex2hydaelyn.encounter.json` | 791 | Endwalker | Extreme | 16 | 1 | 113300 | OK |
| `ex1zodiark` | `extreme/ex1zodiark.encounter.json` | 803 | Endwalker | Extreme | 13 | 2 | 113300 | OK |
| `ex1valigarmanda` | `extreme/ex1valigarmanda.encounter.json` | 833 | Dawntrail | Extreme | 20 | 1 | 141700 | OK |
| `ex3endsinger` | `extreme/ex3endsinger.encounter.json` | 846 | Endwalker | Extreme | 21 | 0 | 127600 | OK |
| `ex4barbariccia` | `extreme/ex4barbariccia.encounter.json` | 871 | Endwalker | Extreme | 9 | 1 | 66500 | OK |
| `ex5rubicante` | `extreme/ex5rubicante.encounter.json` | 924 | Endwalker | Extreme | 13 | 1 | 79300 | OK |
| `ex6golbez` | `extreme/ex6golbez.encounter.json` | 950 | Endwalker | Extreme | 19 | 0 | 92000 | OK |
| `ex7zeromus` | `extreme/ex7zeromus.encounter.json` | 965 | Endwalker | Extreme | 18 | 0 | 126000 | OK |
| `ex2zoraalja` | `extreme/ex2zoraalja.encounter.json` | 996 | Dawntrail | Extreme | 35 | 0 | 273100 | OK |
| `ex3queeneternal` | `extreme/ex3queeneternal.encounter.json` | 1017 | Dawntrail | Extreme | 20 | 1 | 142500 | OK |
| `ex4zelenia` | `extreme/ex4zelenia.encounter.json` | 1031 | Dawntrail | Extreme | 6 | 0 | 33400 | OK |
| `ex6guardianarkveld` | `extreme/ex6guardianarkveld.encounter.json` | 1044 | Dawntrail | Extreme | 0 | 0 | 10000 | OK |
| `ex5necron` | `extreme/ex5necron.encounter.json` | 1062 | Dawntrail | Extreme | 2 | 1 | 31800 | OK |
| `ex7doomtrain` | `extreme/ex7doomtrain.encounter.json` | 1077 | Dawntrail | Extreme | 5 | 3 | 62600 | OK |
| `ex8enuo` | `extreme/ex8enuo.encounter.json` | 1116 | Dawntrail | Extreme | 17 | 0 | 93210 | OK |
| `ba1art` | `foray/ba1art.encounter.json` | 639 | Stormblood | Foray | 7 | 0 | 32100 | OK |
| `ba1owain` | `foray/ba1owain.encounter.json` | 639 | Stormblood | Foray | 11 | 0 | 57900 | OK |
| `ba2raiden` | `foray/ba2raiden.encounter.json` | 639 | Stormblood | Foray | 11 | 3 | 78100 | OK |
| `ba3absolutevirtue` | `foray/ba3absolutevirtue.encounter.json` | 639 | Stormblood | Foray | 9 | 0 | 45400 | OK |
| `ba4protoozma` | `foray/ba4protoozma.encounter.json` | 639 | Stormblood | Foray | 0 | 0 | 10000 | OK |
| `duel1gabriel` | `foray/duel1gabriel.encounter.json` | 735 | Shadowbringers | Foray | 4 | 0 | 19000 | OK |
| `drs1trinityseeker` | `foray/drs1trinityseeker.encounter.json` | 761 | Shadowbringers | Foray | 26 | 0 | 94400 | OK |
| `drs2stygimolochwarrior` | `foray/drs2stygimolochwarrior.encounter.json` | 761 | Shadowbringers | Foray | 15 | 0 | 95300 | OK |
| `drs3dahu` | `foray/drs3dahu.encounter.json` | 761 | Shadowbringers | Foray | 7 | 0 | 40800 | OK |
| `drs4queensguard` | `foray/drs4queensguard.encounter.json` | 761 | Shadowbringers | Foray | 0 | 0 | 10000 | OK |
| `drs5phantom` | `foray/drs5phantom.encounter.json` | 761 | Shadowbringers | Foray | 4 | 1 | 61100 | OK |
| `drs6trinityavowed` | `foray/drs6trinityavowed.encounter.json` | 761 | Shadowbringers | Foray | 25 | 2 | 186200 | OK |
| `drs7stygimolochlord` | `foray/drs7stygimolochlord.encounter.json` | 761 | Shadowbringers | Foray | 14 | 0 | 57800 | OK |
| `drs8queen` | `foray/drs8queen.encounter.json` | 761 | Shadowbringers | Foray | 19 | 3 | 110400 | OK |
| `duel4dabog` | `foray/duel4dabog.encounter.json` | 778 | Shadowbringers | Foray | 20 | 0 | 125200 | OK |
| `duel5menenius` | `foray/duel5menenius.encounter.json` | 778 | Shadowbringers | Foray | 11 | 0 | 71500 | OK |
| `ftb1demontablet` | `foray/ftb1demontablet.encounter.json` | 1018 | Dawntrail | Foray | 0 | 0 | 10000 | OK |
| `ftb2deadstars` | `foray/ftb2deadstars.encounter.json` | 1018 | Dawntrail | Foray | 1 | 0 | 10000 | OK |
| `ftb3marbledragon` | `foray/ftb3marbledragon.encounter.json` | 1018 | Dawntrail | Foray | 0 | 0 | 10000 | OK |
| `ftb4magitaur` | `foray/ftb4magitaur.encounter.json` | 1018 | Dawntrail | Foray | 0 | 0 | 10000 | OK |
| `ftme1twoheadedaevis` | `foray/ftme1twoheadedaevis.encounter.json` | 1114 | Dawntrail | Foray | 8 | 0 | 37100 | OK |
| `ftme2sworddancer` | `foray/ftme2sworddancer.encounter.json` | 1114 | Dawntrail | Foray | 9 | 0 | 44300 | OK |
| `ftme3necrophobia` | `foray/ftme3necrophobia.encounter.json` | 1114 | Dawntrail | Foray | 15 | 0 | 120400 | OK |
| `ftme4index` | `foray/ftme4index.encounter.json` | 1114 | Dawntrail | Foray | 12 | 0 | 92900 | OK |
| `q1finalverse` | `quantum/q1finalverse.encounter.json` | 1063 | Dawntrail | Quantum | 3 | 0 | 31300 | OK |
| `grynewaht` | `quest/grynewaht.encounter.json` | 67894 | Heavensward | Quest | 0 | 0 | 10000 | OK |
| `magitekvanguardiprototype` | `quest/magitekvanguardiprototype.encounter.json` | 67989 | Stormblood | Quest | 0 | 0 | 10000 | OK |
| `endwalker` | `quest/endwalker.encounter.json` | 70000 | Endwalker | Quest | 0 | 0 | 10000 | OK |
| `t05twintania` | `raid/t05twintania.encounter.json` | 97 | RealmReborn | Raid | 0 | 1 | 72700 | OK |
| `p4s1` | `savage/p4s1.encounter.json` | 801 | Endwalker | Savage | 22 | 1 | 183300 | OK |
| `p4s2` | `savage/p4s2.encounter.json` | 801 | Endwalker | Savage | 21 | 0 | 173200 | OK |
| `p3s` | `savage/p3s.encounter.json` | 807 | Endwalker | Savage | 22 | 2 | 183700 | OK |
| `p1s` | `savage/p1s.encounter.json` | 809 | Endwalker | Savage | 9 | 0 | 59200 | OK |
| `p2s` | `savage/p2s.encounter.json` | 811 | Endwalker | Savage | 15 | 1 | 96700 | OK |
| `p5s` | `savage/p5s.encounter.json` | 873 | Endwalker | Savage | 16 | 1 | 134900 | OK |
| `p7s` | `savage/p7s.encounter.json` | 877 | Endwalker | Savage | 21 | 0 | 119400 | OK |
| `p6s` | `savage/p6s.encounter.json` | 881 | Endwalker | Savage | 31 | 2 | 182900 | OK |
| `p8s1` | `savage/p8s1.encounter.json` | 884 | Endwalker | Savage | 19 | 1 | 119200 | OK |
| `p8s2` | `savage/p8s2.encounter.json` | 884 | Endwalker | Savage | 21 | 3 | 165800 | OK |
| `p9skokytos` | `savage/p9skokytos.encounter.json` | 937 | Endwalker | Savage | 17 | 1 | 98200 | OK |
| `p10spandaemonium` | `savage/p10spandaemonium.encounter.json` | 939 | Endwalker | Savage | 22 | 0 | 106100 | OK |
| `p11sthemis` | `savage/p11sthemis.encounter.json` | 941 | Endwalker | Savage | 12 | 0 | 80100 | OK |
| `p12s1athena` | `savage/p12s1athena.encounter.json` | 943 | Endwalker | Savage | 17 | 2 | 128100 | OK |
| `p12s2pallasathena` | `savage/p12s2pallasathena.encounter.json` | 943 | Endwalker | Savage | 27 | 0 | 223600 | OK |
| `m01sblackcat` | `savage/m01sblackcat.encounter.json` | 986 | Dawntrail | Savage | 31 | 0 | 175700 | OK |
| `m02shoneyblovely` | `savage/m02shoneyblovely.encounter.json` | 988 | Dawntrail | Savage | 17 | 0 | 127100 | OK |
| `m03sbrutebomber` | `savage/m03sbrutebomber.encounter.json` | 990 | Dawntrail | Savage | 19 | 1 | 115000 | OK |
| `m04swickedthunder` | `savage/m04swickedthunder.encounter.json` | 992 | Dawntrail | Savage | 13 | 1 | 61100 | OK |
| `m05sdancinggreen` | `savage/m05sdancinggreen.encounter.json` | 1020 | Dawntrail | Savage | 7 | 0 | 39400 | OK |
| `m06ssugarriot` | `savage/m06ssugarriot.encounter.json` | 1022 | Dawntrail | Savage | 9 | 0 | 134500 | OK |
| `m07sbruteabombinator` | `savage/m07sbruteabombinator.encounter.json` | 1024 | Dawntrail | Savage | 11 | 1 | 97400 | OK |
| `m08showlingblade` | `savage/m08showlingblade.encounter.json` | 1026 | Dawntrail | Savage | 6 | 1 | 27600 | OK |
| `m09svampfatale` | `savage/m09svampfatale.encounter.json` | 1069 | Dawntrail | Savage | 14 | 0 | 101300 | OK |
| `m10sthextremes` | `savage/m10sthextremes.encounter.json` | 1071 | Dawntrail | Savage | 18 | 2 | 165300 | OK |
| `m11sthetyrant` | `savage/m11sthetyrant.encounter.json` | 1073 | Dawntrail | Savage | 1 | 0 | 10000 | OK |
| `m12s2thelindwurm` | `savage/m12s2thelindwurm.encounter.json` | 1075 | Dawntrail | Savage | 32 | 0 | 251100 | OK |
| `m12slindwurm` | `savage/m12slindwurm.encounter.json` | 1075 | Dawntrail | Savage | 0 | 0 | 10000 | OK |
| `t01ravana` | `trial/t01ravana.encounter.json` | 86 | Heavensward | Trial | 0 | 3 | 92300 | OK |
| `t03shinryu` | `trial/t03shinryu.encounter.json` | 239 | Stormblood | Trial | 0 | 0 | 10000 | OK |
| `susano` | `trial/susano.encounter.json` | 243 | Stormblood | Trial | 0 | 0 | 10000 | OK |
| `t07doomtrain` | `trial/t07doomtrain.encounter.json` | 1076 | Dawntrail | Trial | 2 | 2 | 30900 | OK |
| `ucob` | `ultimate/ucob.encounter.json` | 280 | Stormblood | Ultimate | 0 | 0 | 10000 | OK |
| `uwu` | `ultimate/uwu.encounter.json` | 539 | Stormblood | Ultimate | 0 | 0 | 10000 | OK |
| `tea` | `ultimate/tea.encounter.json` | 694 | Shadowbringers | Ultimate | 0 | 0 | 10000 | OK |
| `dsw1` | `ultimate/dsw1.encounter.json` | 788 | Endwalker | Ultimate | 0 | 0 | 10000 | OK |
| `dsw2` | `ultimate/dsw2.encounter.json` | 788 | Endwalker | Ultimate | 8 | 2 | 56000 | OK |
| `top` | `ultimate/top.encounter.json` | 908 | Endwalker | Ultimate | 0 | 0 | 19000 | OK |
| `fru` | `ultimate/fru.encounter.json` | 1006 | Dawntrail | Ultimate | 0 | 0 | 10000 | OK |
| `dmu` | `ultimate/dmu.encounter.json` | 1094 | Dawntrail | Ultimate | 11 | 1 | 79300 | OK |
| `un2sephirot` | `unreal/un2sephirot.encounter.json` | 875 | Endwalker | Unreal | 0 | 0 | 10000 | OK |
| `un3sophia` | `unreal/un3sophia.encounter.json` | 926 | Endwalker | Unreal | 16 | 2 | 89900 | OK |
| `un4zurvan` | `unreal/un4zurvan.encounter.json` | 951 | Endwalker | Unreal | 0 | 0 | 10000 | OK |
| `un5thordan` | `unreal/un5thordan.encounter.json` | 963 | Endwalker | Unreal | 26 | 1 | 142400 | OK |
| `un1byakko` | `unreal/un1byakko.encounter.json` | 1007 | Dawntrail | Unreal | 25 | 0 | 144200 | OK |
| `un5shinryu` | `unreal/un5shinryu.encounter.json` | 1118 | Dawntrail | Unreal | 1 | 0 | 10000 | OK |
| `c011daryatheseamaid` | `variantcriterion/c011daryatheseamaid.encounter.json` | 1079 | Dawntrail | VariantCriterion | 16 | 0 | 140600 | OK |
| `c012loneswordmaster` | `variantcriterion/c012loneswordmaster.encounter.json` | 1079 | Dawntrail | VariantCriterion | 14 | 0 | 100100 | OK |
| `c013pariofplenty` | `variantcriterion/c013pariofplenty.encounter.json` | 1079 | Dawntrail | VariantCriterion | 13 | 1 | 99500 | OK |
