using System.IO.Compression;
using System.Numerics;
using System.Text;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 离线回放输入加载器（<see cref="ReplayInputLoader"/>）与模拟战斗世界（<see cref="SimulatedCombatWorld"/>）
/// 高保真对齐回归测试：覆盖外部事件采集合入与游标推进、场地标点透传、小队站位保留、新增事件种类、
/// 不可选中机制实体属性、<c>actionName</c> 回落、<c>.zip</c> 归档加载及 <c>trust.*</c> 实况决策解析。
/// </summary>
public sealed class ReplayInputAndWorldFidelityTests
{
    private sealed class FakeCombatEventCapture : IMemApiCombatEventCapture
    {
        private readonly Queue<CombatEvent> _pending = new();

        public bool Started { get; private set; }
        public int TotalAdvanced { get; private set; }
        public int PendingCount => _pending.Count;
        public bool ForceOverflow { get; set; }

        public bool IsActionEffectHookActive => Started;

        public void Start() => Started = true;

        public void Stop()
        {
            Started = false;
            _pending.Clear();
        }

        public void Enqueue(in CombatEvent ev) => _pending.Enqueue(ev);

        public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
        {
            overflowed = ForceOverflow || _pending.Count > destination.Length;
            var count = 0;
            foreach (var ev in _pending)
            {
                if (count >= destination.Length)
                    break;
                destination[count++] = ev;
            }

            return count;
        }

        public void AdvancePublished(int count)
        {
            for (var i = 0; i < count && _pending.Count > 0; i++)
            {
                _pending.Dequeue();
                TotalAdvanced++;
            }
        }
    }

    [Fact]
    public void SimulatedCombatWorldDrainsAttachedEventCaptureIntoCombatFrameAndAdvancesOnPublished()
    {
        var world = new SimulatedCombatWorld();
        var capture = new FakeCombatEventCapture();
        world.AttachCombatEventCapture(capture);

        var headmarker = new CombatEvent(
            CombatEventKind.Headmarker,
            0x4000_0001UL,
            0x00A1u,
            1500L,
            SourceOrdinal: 10,
            SourceSequence: 1UL,
            TargetObjectId: world.Player.ObjectId);
        var tether = new CombatEvent(
            CombatEventKind.Tether,
            0x4000_0001UL,
            0x0054u,
            1500L,
            SourceOrdinal: 10,
            SourceSequence: 2UL,
            TargetObjectId: world.Player.ObjectId);
        var actionEffect = new CombatEvent(
            CombatEventKind.ActionEffect,
            0x4000_0001UL,
            39001u,
            1500L,
            SourceOrdinal: 10,
            SourceSequence: 3UL,
            TargetObjectId: world.Player.ObjectId)
        {
            EffectPositionYalms = new Vector3(102f, 0f, 98f),
            TargetsLocalPlayer = true,
        };

        capture.Enqueue(in headmarker);
        capture.Enqueue(in tether);
        capture.Enqueue(in actionEffect);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        CombatEvent[]? received = null;
        EventLoss receivedLoss = default;

        var published = publisher.TryPublish((in CombatFrame frame) =>
        {
            received = frame.Events.Events.ToArray();
            receivedLoss = frame.Events.Loss;
        });

        Assert.True(published);
        Assert.True(capture.Started);
        Assert.Equal(EventLossKind.Complete, receivedLoss.Kind);
        Assert.NotNull(received);
        Assert.Equal(3, received!.Length);
        Assert.Contains(received, e => e.Kind == CombatEventKind.Headmarker && e.ActionId == 0x00A1u);
        Assert.Contains(received, e => e.Kind == CombatEventKind.Tether && e.ActionId == 0x0054u);
        Assert.Contains(received, e =>
            e.Kind == CombatEventKind.ActionEffect
            && e.ActionId == 39001u
            && e.TargetsLocalPlayer
            && e.EffectPositionYalms == new Vector3(102f, 0f, 98f));

        Assert.Equal(0, capture.PendingCount);
        Assert.Equal(3, capture.TotalAdvanced);

        // 下一帧无新事件时不再重复收到已提交事件。
        CombatEvent[]? secondFrame = null;
        Assert.True(publisher.TryPublish((in CombatFrame frame) => secondFrame = frame.Events.Events.ToArray()));
        Assert.NotNull(secondFrame);
        Assert.Empty(secondFrame!);
    }

    [Fact]
    public void SimulatedCombatWorldPreservesUnpublishedCaptureEventsAndRespectsDestinationCapacity()
    {
        var world = new SimulatedCombatWorld();
        var capture = new FakeCombatEventCapture();
        world.AttachCombatEventCapture(capture);

        for (ulong i = 1; i <= 5; i++)
        {
            capture.Enqueue(new CombatEvent(
                CombatEventKind.MapEffect,
                0UL,
                (uint)(100 + i),
                2000L,
                SourceOrdinal: 10,
                SourceSequence: i,
                AuxiliaryValue: (uint)i));
        }

        // 第一次 CopyEvents 仅提供容量 2，不调用 OnPublished（模拟跳帧）：队列游标不得推进。
        Span<CombatEvent> small = stackalloc CombatEvent[2];
        var firstCount = world.CopyEvents(0L, 2000L, small, out var firstLoss);
        Assert.Equal(2, firstCount);
        Assert.Equal(EventLossKind.Partial, firstLoss.Kind);
        Assert.Equal(5, capture.PendingCount);
        Assert.Equal(0, capture.TotalAdvanced);

        // Reset 清空已复制计数，后续误触 OnPublished 也不得推进采集游标。
        world.Reset();
        world.OnPublished();
        Assert.Equal(5, capture.PendingCount);
        Assert.Equal(0, capture.TotalAdvanced);

        // 再次拷贝前 2 条并真正发布，仅推进前 2 条，剩余 3 条在下一批完整送出。
        var secondCount = world.CopyEvents(0L, 2000L, small, out var secondLoss);
        Assert.Equal(2, secondCount);
        Assert.Equal(EventLossKind.Partial, secondLoss.Kind);
        world.OnPublished();
        Assert.Equal(3, capture.PendingCount);
        Assert.Equal(2, capture.TotalAdvanced);

        Span<CombatEvent> rest = stackalloc CombatEvent[8];
        var thirdCount = world.CopyEvents(2000L, 2100L, rest, out var thirdLoss);
        Assert.Equal(3, thirdCount);
        Assert.Equal(EventLossKind.Complete, thirdLoss.Kind);
        world.OnPublished();
        Assert.Equal(0, capture.PendingCount);
        Assert.Equal(5, capture.TotalAdvanced);
    }

    [Fact]
    public void SimulatedCombatWorldPopulatesFieldWaymarksAndPreservesPlayerResolvedPartyPosition()
    {
        var world = new SimulatedCombatWorld();
        var waymarks = default(FieldWaymarkSnapshot)
            .With(FieldWaymarkSlot.A, new Vector3(100f, 0f, 88f))
            .With(FieldWaymarkSlot.One, new Vector3(112f, 0f, 100f));
        world.SetFieldWaymarks(waymarks);

        var player = SimulatedPlayer.Default with
        {
            ObjectId = 0x1000_0001UL,
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            PositionYalms = new Vector3(95f, 0f, 105f),
            CurrentHp = 82_000u,
            MaxHp = 100_000u,
        };
        world.SetPlayer(player);

        ReadOnlySpan<PartyMemberSnapshot> party =
        [
            new PartyMemberSnapshot(1, player.ObjectId, player.Job, player.Level, player.CurrentHp, player.MaxHp, player.CurrentMp, player.MaxMp, false)
            {
                Role = JobRole.MeleeDps,
                ResolvedPartyPosition = PartyPosition.D2,
                PositionYalms = player.PositionYalms,
            },
            new PartyMemberSnapshot(2, 0x1000_0002UL, JobId.WhiteMage, 100, 90_000u, 90_000u, 10_000u, 10_000u, false)
            {
                Role = JobRole.Healer,
                ResolvedPartyPosition = PartyPosition.H1,
                PositionYalms = new Vector3(104f, 0f, 104f),
            },
        ];
        world.SetParty(party);

        // 通过 SetPlayer 再次刷新玩家状态（触发 SyncPlayerToParty -> OverlayPlayerOntoPartyMember）。
        var movedPlayer = player with
        {
            PositionYalms = new Vector3(101.5f, 0f, 99.5f),
            CurrentHp = 77_500u,
        };
        world.SetPlayer(movedPlayer);

        var publisher = new CombatFramePublisher(world, new TargetMemory());
        FieldWaymarkSnapshot publishedWaymarks = default;
        PartyMemberSnapshot[]? publishedParty = null;

        var ok = publisher.TryPublish((in CombatFrame frame) =>
        {
            publishedWaymarks = frame.FieldWaymarks;
            publishedParty = frame.Party.ToArray();
        });

        Assert.True(ok);
        Assert.True(publishedWaymarks.IsActive(FieldWaymarkSlot.A));
        Assert.True(publishedWaymarks.TryGet(FieldWaymarkSlot.A, out var posA));
        Assert.Equal(new Vector3(100f, 0f, 88f), posA);
        Assert.True(publishedWaymarks.IsActive(FieldWaymarkSlot.One));
        Assert.True(publishedWaymarks.TryGet(FieldWaymarkSlot.One, out var pos1));
        Assert.Equal(new Vector3(112f, 0f, 100f), pos1);

        Assert.NotNull(publishedParty);
        Assert.Equal(2, publishedParty!.Length);
        Assert.Equal(player.ObjectId, publishedParty[0].ObjectId);
        Assert.Equal(PartyPosition.D2, publishedParty[0].ResolvedPartyPosition);
        Assert.Equal(new Vector3(101.5f, 0f, 99.5f), publishedParty[0].PositionYalms);
        Assert.Equal(77_500u, publishedParty[0].CurrentHp);
        Assert.Equal(PartyPosition.H1, publishedParty[1].ResolvedPartyPosition);

        // Reset 后应清空场地标点。
        world.Reset();
        FieldWaymarkSnapshot afterResetWaymarks = default;
        Assert.True(publisher.TryPublish((in CombatFrame frame) => afterResetWaymarks = frame.FieldWaymarks));
        Assert.Equal((byte)0, afterResetWaymarks.ActiveMask);
    }

    [Fact]
    public void ReplayInputLoaderParsesNewEventKindsMechanicActorsActionNameFallbackAndLiveDecisions()
    {
        var jsonl = string.Join('\n',
        [
            """{"t":0,"ev":"combat.start","d":{"schemaVersion":1,"territoryId":1362,"fightId":"fidelity_test_1","jobId":"BLM","partyPosition":"D4","encounterTimeline":null}}""",
            """{"t":-5000,"ev":"trust.context","d":{"dutyKey":"ex75","scriptState":"Loaded","activeModule":"Ex75EncounterScript"}}""",
            """{"t":500,"ev":"frame.actors","d":{"actors":[{"id":268435457,"x":100.0,"z":108.0,"f":0.0,"tgt":true,"kind":"player","jobId":"BLM","pos":"D4"},{"id":1073741825,"x":100.0,"z":92.0,"f":3.14,"tgt":false,"kind":"mechanic","dataId":18501,"bnpcNameId":13621,"rf":2048}]}}""",
            """{"t":1000,"ev":"enc.event","d":{"kind":"TetherBroken","actorId":1073741825,"targetId":268435457,"actionId":84}}""",
            """{"t":1200,"ev":"enc.event","d":{"kind":"CastFinished","actorId":1073741825,"actionId":41001,"actionName":"SolarFlare","castX":100.0,"castZ":100.0}}""",
            """{"t":1300,"ev":"enc.event","d":{"kind":"CastCancelled","actorId":1073741825,"actionId":41002,"label":"ExplicitLabel","actionName":"IgnoredFallback"}}""",
            """{"t":1400,"ev":"enc.event","d":{"kind":"EventObjectState","actorId":1073741825,"actionId":1,"aux":2}}""",
            """{"t":1500,"ev":"enc.event","d":{"kind":"EventObjectAnimation","actorId":1073741825,"actionId":16,"aux":32}}""",
            """{"t":1600,"ev":"enc.event","d":{"kind":"EventVfx","actorId":1073741825,"targetId":268435457,"actionId":777}}""",
            """{"t":1700,"ev":"enc.event","d":{"kind":"DirectorUpdate","actorId":0,"actionId":1073741825,"aux":1}}""",
            """{"t":1800,"ev":"enc.event","d":{"kind":"LegacyMapEffect","actorId":0,"actionId":131073,"aux":5}}""",
            """{"t":2000,"ev":"trust.phase","d":{"fromPhase":"P1","toPhase":"P2_Towers","trigger":"cast_41001","phaseElapsedMs":2000}}""",
            """{"t":2100,"ev":"trust.slot.assign","d":{"mechanic":"tower_soak","slot":3,"spot":"D4","partyMask":128,"reason":"role_priority"}}""",
            """{"t":2200,"ev":"trust.slot.rebind","d":{"mechanic":"tower_soak","oldSlot":3,"newSlot":1,"reason":"ally_dead","spot":"D4"}}""",
            """{"t":2300,"ev":"trust.move.plan","d":{"kind":"Goal","x":106.5,"z":94.25,"dist":6.4,"urgency":0.9,"reason":"soak_tower","topHazardActionId":41001}}""",
            """{"t":2500,"ev":"trust.hit.unplanned","d":{"actionId":41009,"actionName":"RaidwideBleed","sourceEntityId":1073741825,"sourceDataId":18501,"damage":42000,"mechanicHint":"overlap_spread","playerX":106.2,"playerZ":94.1}}""",
            """{"t":3000,"ev":"combat.end","d":{"durationMs":3000}}""",
        ]);

        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(jsonl);

        Assert.Equal(1362u, timeline.TerritoryId);
        Assert.Equal("fidelity_test_1", timeline.FightKey);
        Assert.Equal("ex75", timeline.ModuleKeyHint);

        // 验证 "mechanic" 实体保留为不可选中 Helper 并携带 RenderFlags / BattleNpcNameId。
        var mechanic = Assert.Single(timeline.Actors, a => a.ActorId == 1073741825L);
        Assert.Equal(ReplayEntityKind.Helper, mechanic.Kind);
        Assert.False(mechanic.InitialTargetable);
        Assert.Equal(18501u, mechanic.DataId);
        Assert.Equal(13621u, mechanic.BattleNpcNameId);
        Assert.Equal(2048u, mechanic.RenderFlags);
        Assert.NotEmpty(mechanic.Waypoints);
        Assert.Equal(2048u, mechanic.Waypoints[0].RenderFlags);
        Assert.Equal(13621u, mechanic.Waypoints[0].BattleNpcNameId);

        // 验证全部新增 enc.event 类型解析。
        Assert.Equal(8, timeline.Events.Count);
        Assert.Equal(ReplayTimelineEventKind.TetherBroken, timeline.Events[0].Kind);
        Assert.Equal(ReplayTimelineEventKind.CastFinished, timeline.Events[1].Kind);
        Assert.Equal("SolarFlare", timeline.Events[1].Label);
        Assert.Equal(ReplayTimelineEventKind.CastCancelled, timeline.Events[2].Kind);
        Assert.Equal("ExplicitLabel", timeline.Events[2].Label);
        Assert.Equal(ReplayTimelineEventKind.EventObjectState, timeline.Events[3].Kind);
        Assert.Equal(ReplayTimelineEventKind.EventObjectAnimation, timeline.Events[4].Kind);
        Assert.Equal(ReplayTimelineEventKind.EventVfx, timeline.Events[5].Kind);
        Assert.Equal(ReplayTimelineEventKind.DirectorUpdate, timeline.Events[6].Kind);
        Assert.Equal(ReplayTimelineEventKind.LegacyMapEffect, timeline.Events[7].Kind);
        Assert.Equal((byte)5, timeline.Events[7].MapEffectIndex);
        Assert.Equal(131073u, timeline.Events[7].MapEffectState);

        // 验证 trust.* 实况决策解析。
        Assert.Equal(5, timeline.RecordedLiveDecisions.Count);

        var phaseDec = timeline.RecordedLiveDecisions[0];
        Assert.Equal(2000L, phaseDec.ElapsedMs);
        Assert.Equal("trust.phase", phaseDec.EventKind);
        Assert.Equal("P2_Towers", phaseDec.PhaseName);
        Assert.Equal("cast_41001", phaseDec.Reason);

        var assignDec = timeline.RecordedLiveDecisions[1];
        Assert.Equal(2100L, assignDec.ElapsedMs);
        Assert.Equal("trust.slot.assign", assignDec.EventKind);
        Assert.Equal(3, assignDec.SlotIndex);
        Assert.Equal("role_priority", assignDec.Reason);

        var rebindDec = timeline.RecordedLiveDecisions[2];
        Assert.Equal(2200L, rebindDec.ElapsedMs);
        Assert.Equal("trust.slot.rebind", rebindDec.EventKind);
        Assert.Equal(1, rebindDec.SlotIndex);
        Assert.Equal("ally_dead", rebindDec.Reason);

        var moveDec = timeline.RecordedLiveDecisions[3];
        Assert.Equal(2300L, moveDec.ElapsedMs);
        Assert.Equal("trust.move.plan", moveDec.EventKind);
        Assert.Equal(106.5f, moveDec.TargetX);
        Assert.Equal(94.25f, moveDec.TargetZ);
        Assert.Equal(41001u, moveDec.ActionId);
        Assert.Equal("soak_tower", moveDec.Reason);

        var hitDec = timeline.RecordedLiveDecisions[4];
        Assert.Equal(2500L, hitDec.ElapsedMs);
        Assert.Equal("trust.hit.unplanned", hitDec.EventKind);
        Assert.Equal(106.2f, hitDec.TargetX);
        Assert.Equal(94.1f, hitDec.TargetZ);
        Assert.Equal(41009u, hitDec.ActionId);
        Assert.Equal("overlap_spread", hitDec.Reason);
    }

    [Fact]
    public void ReplayInputLoaderLoadsCombatLogDirectlyFromZipArchive()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-replay-zip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var zipPath = Path.Combine(tempDir, "combat_pack.zip");
        try
        {
            var jsonl = string.Join('\n',
            [
                """{"t":0,"ev":"combat.start","d":{"schemaVersion":1,"territoryId":1243,"fightId":"zip_pull_1","jobId":"BRD","partyPosition":"D3","encounterTimeline":"ex71"}}""",
                """{"t":400,"ev":"enc.event","d":{"kind":"EventVfx","actorId":1073741825,"actionId":9001,"actionName":"ArcaneSigil"}}""",
                """{"t":900,"ev":"trust.move.plan","d":{"kind":"Avoid","x":92.0,"z":104.0,"dist":4.5,"reason":"dodge_vfx"}}""",
                """{"t":1200,"ev":"combat.end","d":{"durationMs":1200}}""",
            ]);

            using (var fs = new FileStream(zipPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var readme = archive.CreateEntry("notes.txt");
                using (var rw = new StreamWriter(readme.Open(), Encoding.UTF8))
                    rw.Write("metadata");

                var entry = archive.CreateEntry("combats/20261230_T1243_BRD_0001.jsonl");
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
                writer.Write(jsonl);
            }

            var timeline = ReplayInputLoader.LoadFromCombatLogFile(zipPath);

            Assert.Equal(ReplayInputSourceKind.CombatLogV1, timeline.SourceKind);
            Assert.Equal(1243u, timeline.TerritoryId);
            Assert.Equal("zip_pull_1", timeline.FightKey);
            Assert.Equal("ex71", timeline.ModuleKeyHint);
            var ev = Assert.Single(timeline.Events);
            Assert.Equal(ReplayTimelineEventKind.EventVfx, ev.Kind);
            Assert.Equal("ArcaneSigil", ev.Label);
            var decision = Assert.Single(timeline.RecordedLiveDecisions);
            Assert.Equal("trust.move.plan", decision.EventKind);
            Assert.Equal(92.0f, decision.TargetX);
            Assert.Equal(104.0f, decision.TargetZ);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    private sealed class ZeroComputeClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private sealed class FakeContentPackRuntime : IContentPackRuntime
    {
        public ContentPackRuntimeSnapshot Current => ContentPackRuntimeSnapshot.Empty;
        public bool IsInitialized => true;
        public ContentPackLifecycleService Lifecycle => throw new NotSupportedException();
        public event Action<ContentPackRuntimeSnapshot, ContentPackChangeReason>? SnapshotChanged;

        public void RaiseSnapshotChanged(ContentPackChangeReason reason) =>
            SnapshotChanged?.Invoke(Current, reason);

        public bool TryResolve(
            string dutyKey,
            string role,
            string? variant,
            string? sourceId,
            out ResolvedPackEntry? entry,
            out string? reason)
        {
            entry = null;
            reason = "not-found";
            return false;
        }

        public bool TryResolveEncounterAxis(string encounterId, out ResolvedPackEntry? entry)
        {
            entry = null;
            return false;
        }

        public bool TryResolveJobAxis(string encounterId, string acrId, out ResolvedPackEntry? entry)
        {
            entry = null;
            return false;
        }

        public bool TryResolveFlowScript(string scriptKey, out ResolvedPackEntry? entry)
        {
            entry = null;
            return false;
        }

        public bool TryResolveStatic(string variant, out ResolvedPackEntry? entry)
        {
            entry = null;
            return false;
        }

        public void SelectSource(string dutyKey, string role, string variant, string? sourceId) { }

        public ContentPackRuntimeSnapshot Refresh(ContentPackChangeReason reason = ContentPackChangeReason.ManualRefresh)
        {
            RaiseSnapshotChanged(reason);
            return Current;
        }
    }

    [Fact]
    public async Task EncounterHostSnapshotChangedResetsTerritoryAndReloadsScriptOnNextFrame()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "ae4-host-snap-" + Guid.NewGuid().ToString("N"));
        var dutiesRoot = Path.Combine(tempDir, "duties");
        var cacheDir = Path.Combine(tempDir, "cache");
        var globalDutiesDir = Path.Combine(dutiesRoot, "global", "duties");
        var scriptsDir = Path.Combine(dutiesRoot, "duties", "snap_alpha", "scripts");
        Directory.CreateDirectory(globalDutiesDir);
        Directory.CreateDirectory(scriptsDir);

        try
        {
            File.WriteAllText(Path.Combine(globalDutiesDir, "manifest.json"), """
                {
                  "schemaVersion": 1,
                  "dataVersion": "1.0.0",
                  "dutiesFile": "global/duties/metadata.json",
                  "entries": [
                    {
                      "dutyKey": "snap_alpha",
                      "territoryId": 99101,
                      "contentFinderConditionId": 0,
                      "hasCustomScript": true,
                      "scriptDirectory": null
                    }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(globalDutiesDir, "metadata.json"), """
                {
                  "schemaVersion": 1,
                  "duties": [
                    {
                      "dutyKey": "snap_alpha",
                      "territoryId": 99101,
                      "name": "snap_alpha",
                      "defaultArena": {
                        "shape": 2,
                        "centerX": 100,
                        "centerZ": 100,
                        "halfWidthOrRadius": 18,
                        "halfLength": 18,
                        "rotationRad": 0,
                        "edgeInsetYalms": 0.5
                      }
                    }
                  ]
                }
                """);
            File.WriteAllText(Path.Combine(scriptsDir, "SnapAlphaModule.cs"), """
                using System.Numerics;
                using AEAssist4.Mechanics;

                namespace SyntheticSnapDuties;

                public sealed class SnapAlphaModule : EcsEncounterModule
                {
                    private sealed class MarkerComponent(EncounterModule owner) : EncounterComponent(owner)
                    {
                        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                        {
                            var spec = new ArenaBoundsSpec
                            {
                                Shape = ArenaShape.Circle,
                                CenterXZ = new Vector2(123f, 145f),
                                HalfWidthOrRadius = 17.5f
                            };
                            sink.SetArenaBounds(in spec);
                        }
                    }

                    public override string DutyKey => "snap_alpha";
                    public override uint TerritoryId => 99101u;

                    public SnapAlphaModule()
                        : base(new ArenaBoundsSpec { Shape = ArenaShape.Rect, CenterXZ = new Vector2(100f, 100f), HalfWidthOrRadius = 18f, HalfLength = 18f })
                    {
                        ActivatePersistentComponent(new MarkerComponent(this));
                    }

                    protected override void BuildBlueprint(DutyEcsBuilder builder) { }

                    protected override void OnInitializeComponents()
                    {
                        base.OnInitializeComponents();
                        ActivatePersistentComponent(new MarkerComponent(this));
                    }
                }
                """);

            var config = new Configuration();
            config.Mechanics.Enabled = true;
            config.Mechanics.CustomDutiesDirectory = dutiesRoot;

            var fakeRuntime = new FakeContentPackRuntime();
            using var host = new EncounterHost(
                config,
                computeClock: new ZeroComputeClock(),
                scriptCacheDirectoryOverride: cacheDir,
                contentPackRuntime: fakeRuntime);

            Assert.True(host.PrewarmTerritoryForReplay(99101u, TimeSpan.FromSeconds(15)));
            Assert.True(host.IsCustomScriptActive);

            var frame1 = new CombatFrame
            {
                Header = new CombatFrameHeader { SampledAtMs = 1000L, RuntimeSessionId = 1UL },
                Encounter = new EncounterSnapshot { TerritoryId = 99101u },
                Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f), InCombat = true },
            };
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(1.0f);
            Assert.True(host.EvaluateFrame(in frame1, 1.0f, 1L, sink));
            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(123f, sink.ArenaBounds.Center.X);

            // 模拟回放时间轴注入或实机内容包热重载触发 SnapshotChanged：须立即清空已缓存的 TerritoryId。
            fakeRuntime.RaiseSnapshotChanged(ContentPackChangeReason.ReplayOverrideChanged);
            Assert.False(host.IsCustomScriptActive);
            Assert.Equal(0u, host.GetDebugInfo().TerritoryId);

            // 同一 TerritoryId、同一 RuntimeSessionId 的下一帧必须重新触发 SwitchDuty 并恢复自定义脚本，不得永久为 null。
            var frame2 = new CombatFrame
            {
                Header = new CombatFrameHeader { SampledAtMs = 2000L, RuntimeSessionId = 1UL },
                Encounter = new EncounterSnapshot { TerritoryId = 99101u },
                Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f), InCombat = true },
            };
            sink.BeginFrame(2.0f);
            host.EvaluateFrame(in frame2, 2.0f, 1L, sink);
            Assert.Equal(99101u, host.GetDebugInfo().TerritoryId);

            var reloadTask = host.ActivePrewarmTaskForTest;
            if (reloadTask is not null)
                await reloadTask.WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);

            var frame3 = new CombatFrame
            {
                Header = new CombatFrameHeader { SampledAtMs = 3000L, RuntimeSessionId = 1UL },
                Encounter = new EncounterSnapshot { TerritoryId = 99101u },
                Player = new PlayerSnapshot { ObjectId = 1UL, PositionYalms = new Vector3(100f, 0f, 100f), InCombat = true },
            };
            sink.BeginFrame(3.0f);
            Assert.True(host.EvaluateFrame(in frame3, 3.0f, 1L, sink));
            Assert.True(host.IsCustomScriptActive, "EncounterHost must reload the encounter script after ContentPackRuntime.SnapshotChanged.");
            Assert.True(sink.HasArenaBounds);
            Assert.Equal(ArenaBoundsKind.Circle, sink.ArenaBounds.Kind);
            Assert.Equal(123f, sink.ArenaBounds.Center.X);
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Ignore transient file locks on Windows after ALC unload.
            }
        }
    }

    [Fact]
    public void ReplayInputLoaderExpandsDeduplicatedHelperBeginCastIntoDistinctMultiTowerCasts()
    {
        // 1. 单 SourceId（无 sourceInstance 拆分）的并发 4 塔结算：须展开为 4 个互异 (X,Z) 与互异合成 Helper SourceActorId 的 CastStarted。
        var singleSourceBundle = new FflogsCachedFightBundle
        {
            ReportCode = "TEST_TOWERS",
            FightId = 1,
            EncounterId = 101,
            StartTime = 1_000L,
            EndTime = 30_000L,
            Actors =
            [
                new FflogsEncounterActor(1L, 0L, "Tank", "Player", "DarkKnight"),
                new FflogsEncounterActor(65L, 19001L, "Vamp Fatale", "NPC", "NPC"),
            ],
            Events =
            [
                new FflogsEncounterEvent
                {
                    Timestamp = 11_000L,
                    Type = "begincast",
                    SourceId = 65,
                    TargetId = 65,
                    AbilityGameId = 45974u,
                    AbilityName = "Bloody Bondage",
                    Duration = 4_700L,
                },
                // 4 座不同落点的塔在 16_000ms（相对 15_000ms）同时结算，且每座塔有重复日志行（应按位置去重合并）。
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 9151f, 10849f, -708f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 9151f, 10849f, -708f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 10000f, 8800f, -472f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 11200f, 10000f, -315f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 10849f, 10849f, -236f) },
                // 对照：同一落点的多目标技能（20_000 -> 23_000）不得被误展开。
                new FflogsEncounterEvent { Timestamp = 21_000L, Type = "begincast", SourceId = 65, TargetId = 65, AbilityGameId = 45999u, Duration = 3_000L },
                new FflogsEncounterEvent { Timestamp = 24_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45999u, SourceResources = new FflogsResourceSnapshot(null, null, 10000f, 10000f, 0f) },
                new FflogsEncounterEvent { Timestamp = 24_000L, Type = "cast", SourceId = 65, TargetId = 1, AbilityGameId = 45999u, SourceResources = new FflogsResourceSnapshot(null, null, 10010f, 10005f, 0f) },
            ],
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(singleSourceBundle);
        var towerCasts = timeline.Events
            .Where(e => e.Kind == ReplayTimelineEventKind.CastStarted && e.ActionId == 45974u)
            .ToArray();

        Assert.Equal(4, towerCasts.Length);
        Assert.All(towerCasts, c =>
        {
            Assert.Equal(10_000L, c.AtMs);
            Assert.True(c.X.HasValue && c.Z.HasValue);
        });
        var distinctSources = towerCasts.Select(c => c.SourceActorId).Distinct().ToArray();
        Assert.Equal(4, distinctSources.Length);

        var actorById = timeline.Actors.ToDictionary(a => a.ActorId);
        foreach (var srcId in distinctSources)
        {
            Assert.True(actorById.TryGetValue(srcId, out var track));
            Assert.Equal(ReplayEntityKind.Helper, track!.Kind);
        }
        Assert.Equal(4, distinctSources.Select(id => actorById[id].ObjectId).Distinct().Count());

        var towerEffects = timeline.Events
            .Where(e => e.Kind == ReplayTimelineEventKind.ActionEffect && e.ActionId == 45974u)
            .ToArray();
        Assert.Equal(4, towerEffects.Select(e => e.SourceActorId).Distinct().Count());

        // 对照单落点技能保持 1 条 CastStarted。
        Assert.Single(timeline.Events, e => e.Kind == ReplayTimelineEventKind.CastStarted && e.ActionId == 45999u);

        // 2. FFLogs 真实 sourceInstance 拆分场景（如 m9s 45974：仅 inst=4 有 begincast，inst=1..4 在同一时刻结算 4 座塔）。
        var instSplitBundle = new FflogsCachedFightBundle
        {
            ReportCode = "TEST_TOWERS_INST",
            FightId = 2,
            EncounterId = 101,
            StartTime = 1_000L,
            EndTime = 30_000L,
            Actors =
            [
                new FflogsEncounterActor(1L, 0L, "Tank", "Player", "DarkKnight"),
                new FflogsEncounterActor(65L, 19001L, "Vamp Fatale", "NPC", "NPC"),
            ],
            Events =
            [
                new FflogsEncounterEvent { Timestamp = 11_000L, Type = "begincast", SourceId = 65, SourceInstance = 4, TargetId = 65, AbilityGameId = 45974u, Duration = 4_700L },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, SourceInstance = 1, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 11200f, 10000f, -315f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, SourceInstance = 2, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 10000f, 8800f, -472f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, SourceInstance = 3, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 10849f, 10849f, -236f) },
                new FflogsEncounterEvent { Timestamp = 16_000L, Type = "cast", SourceId = 65, SourceInstance = 4, TargetId = 1, AbilityGameId = 45974u, SourceResources = new FflogsResourceSnapshot(null, null, 9151f, 10849f, -708f) },
            ],
        };

        var instTimeline = ReplayInputLoader.BuildFromFflogs(instSplitBundle);
        var instTowerCasts = instTimeline.Events
            .Where(e => e.Kind == ReplayTimelineEventKind.CastStarted && e.ActionId == 45974u)
            .ToArray();
        Assert.Equal(4, instTowerCasts.Length);
        Assert.Equal(4, instTowerCasts.Select(c => c.SourceActorId).Distinct().Count());
        var instActors = instTimeline.Actors.ToDictionary(a => a.ActorId);
        foreach (var tc in instTowerCasts)
        {
            Assert.True(instActors.TryGetValue(tc.SourceActorId, out var helperTrack));
            Assert.True(helperTrack!.SpawnAtMs <= tc.AtMs);
        }
    }

    [Fact]
    public void ReplayInputLoaderTwoPassAssignPartyPositionsAnd24pSliceNeverAssignsDancerToMt()
    {
        // 复现 ch01 24 人团本演员顺序：前排全部为远敏/法系/治疗，坦克排在列表靠后位置。
        var actors = new List<FflogsEncounterActor>
        {
            new(4L, 0L, "P_Pct_A", "Player", "Pictomancer"),
            new(5L, 0L, "P_Whm_B", "Player", "WhiteMage"),
            new(7L, 0L, "P_Rdm_B", "Player", "RedMage"),
            new(8L, 0L, "P_Dnc_B", "Player", "Dancer"),
            new(9L, 0L, "P_Smn_C", "Player", "Summoner"),
            new(10L, 0L, "P_Sch_B", "Player", "Scholar"),
            new(11L, 0L, "P_Sge_C", "Player", "Sage"),
            new(12L, 0L, "P_Sge_A", "Player", "Sage"),
            new(13L, 0L, "P_Whm_C", "Player", "WhiteMage"),
            new(16L, 0L, "P_Drg_C", "Player", "Dragoon"),
            new(17L, 0L, "P_Gnb_C", "Player", "Gunbreaker"),
            new(18L, 0L, "P_Pld_C", "Player", "Paladin"),
            new(19L, 0L, "P_Mch_C", "Player", "Machinist"),
            new(22L, 0L, "P_Pld_A", "Player", "Paladin"),
            new(23L, 0L, "P_Vpr_A", "Player", "Viper"),
            new(24L, 0L, "P_Sam_A", "Player", "Samurai"),
            new(25L, 0L, "P_Brd_A", "Player", "Bard"),
            new(27L, 0L, "P_War_B", "Player", "Warrior"),
            new(29L, 0L, "P_Mnk_B", "Player", "Monk"),
            new(30L, 0L, "P_Drk_B", "Player", "DarkKnight"),
            new(64L, 0L, "P_Ast_A", "Player", "Astrologian"),
            new(65L, 0L, "P_Vpr_C", "Player", "Viper"),
            new(66L, 0L, "P_War_A", "Player", "Warrior"),
            new(68L, 0L, "P_Nin_B", "Player", "Ninja"),
            new(99L, 17912L, "CloudOfDarkness", "Boss", "Boss"),
        };

        var events = new List<FflogsEncounterEvent>();
        // 让全部 24 名玩家活跃，并标记前 3 人（4,5,7）有死亡记录，使首位 0 死亡玩家为 8 (Dancer)。
        long ts = 1_000L;
        foreach (var a in actors.Where(static x => x.Type == "Player"))
        {
            events.Add(new FflogsEncounterEvent
            {
                Timestamp = ts,
                Type = "cast",
                SourceId = a.Id,
                TargetId = 99,
                AbilityGameId = 7u,
            });
            ts += 10L;
        }
        events.Add(new FflogsEncounterEvent { Timestamp = 2_000L, Type = "death", SourceId = 99, TargetId = 4, AbilityGameId = 1u });
        events.Add(new FflogsEncounterEvent { Timestamp = 2_100L, Type = "death", SourceId = 99, TargetId = 5, AbilityGameId = 1u });
        events.Add(new FflogsEncounterEvent { Timestamp = 2_200L, Type = "death", SourceId = 99, TargetId = 7, AbilityGameId = 1u });

        // 构造 B 联盟小队（8 DNC 所在 8 人队：5 WHM, 7 RDM, 8 DNC, 10 SCH, 27 WAR, 29 MNK, 30 DRK, 68 NIN）的同队治疗/增益边。
        long[] allianceB = [5, 7, 8, 10, 27, 29, 30, 68];
        foreach (var member in allianceB)
        {
            if (member == 8) continue;
            events.Add(new FflogsEncounterEvent { Timestamp = 3_000L, Type = "applybuff", SourceId = 8, TargetId = member, AbilityGameId = 1822u });
            events.Add(new FflogsEncounterEvent { Timestamp = 3_100L, Type = "heal", SourceId = 5, TargetId = member, AbilityGameId = 133u });
        }
        events.Add(new FflogsEncounterEvent { Timestamp = 3_100L, Type = "heal", SourceId = 5, TargetId = 8, AbilityGameId = 133u });

        var bundle = new FflogsCachedFightBundle
        {
            ReportCode = "CH01_TEST",
            FightId = 7,
            EncounterId = 2061,
            StartTime = 1_000L,
            EndTime = 10_000L,
            Actors = actors,
            Events = events,
        };

        var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
        var players = timeline.Actors.Where(static a => a.Kind == ReplayEntityKind.Player).ToArray();

        Assert.Equal(8, players.Length);
        var dancer = Assert.Single(players, static p => p.JobId == JobId.Dancer);
        Assert.Equal(PartyPosition.D3, dancer.PartyPosition);
        Assert.NotEqual(PartyPosition.MT, dancer.PartyPosition);
        Assert.NotEqual(PartyPosition.ST, dancer.PartyPosition);

        var mt = Assert.Single(players, static p => p.PartyPosition == PartyPosition.MT);
        var st = Assert.Single(players, static p => p.PartyPosition == PartyPosition.ST);
        Assert.Equal(JobRole.Tank, mt.Role);
        Assert.Equal(JobRole.Tank, st.Role);
        Assert.Equal(2, players.Count(static p => p.Role == JobRole.Healer && p.PartyPosition is PartyPosition.H1 or PartyPosition.H2));
        Assert.Equal(4, players.Count(static p => p.PartyPosition is PartyPosition.D1 or PartyPosition.D2 or PartyPosition.D3 or PartyPosition.D4));

        // 无 heal/applybuff 亲和事件的 24 人团本（纯职能均衡切分 + 两阶段站位分配）同样绝不把 Dancer 分配为 MT。
        var noAffinityEvents = actors
            .Where(static x => x.Type == "Player")
            .Select((a, idx) => new FflogsEncounterEvent
            {
                Timestamp = 1_000L + idx * 10L,
                Type = "cast",
                SourceId = a.Id,
                TargetId = 99,
                AbilityGameId = 7u,
            })
            .ToList();
        var fallbackTimeline = ReplayInputLoader.BuildFromFflogs(new FflogsCachedFightBundle
        {
            ReportCode = "CH01_FALLBACK",
            FightId = 8,
            EncounterId = 2061,
            StartTime = 1_000L,
            EndTime = 10_000L,
            Actors = actors,
            Events = noAffinityEvents,
        });
        var fallbackPlayers = fallbackTimeline.Actors.Where(static a => a.Kind == ReplayEntityKind.Player).ToArray();
        Assert.Equal(8, fallbackPlayers.Length);
        Assert.Equal(JobRole.Tank, Assert.Single(fallbackPlayers, static p => p.PartyPosition == PartyPosition.MT).Role);
        Assert.Equal(JobRole.Tank, Assert.Single(fallbackPlayers, static p => p.PartyPosition == PartyPosition.ST).Role);
        var fallbackDancer = Assert.Single(fallbackPlayers, static p => p.JobId == JobId.Dancer);
        Assert.Equal(PartyPosition.D3, fallbackDancer.PartyPosition);
    }
}
