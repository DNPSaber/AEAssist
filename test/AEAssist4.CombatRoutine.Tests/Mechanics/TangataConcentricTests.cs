using System.Numerics;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class TangataConcentricTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void PlainPound_LocksEachWaveToItsOpener(bool effectFirst, bool hasCastLocation)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var file = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "scripts", "d_w1d2_1245", "DW1d21245EncounterScript.cs");
        using var cache = new TemporaryDirectory();
        using var compiled = new EncounterScriptCompiler().CompileFromFiles([file], cache.Path);
        Assert.True(compiled.Succeeded, compiled.ErrorSummary);
        var script = Assert.IsAssignableFrom<MultiBossEncounterScript>(compiled.Script);

        var boss = new EncounterActor
        {
            EntityId = 1, DataId = 0x4645u, IsHostile = true, IsTargetable = true,
            PositionYalms = new Vector3(-258.18f, 16.866f, 17.907f)
        };
        var firstHelper = boss with { EntityId = 2, DataId = 9020u };
        var secondHelper = firstHelper with { EntityId = 3 };
        var state = new EncounterRunState();
        var actors = new[] { boss, firstHelper, secondHelper };
        var initial = new EncounterWorldView { NowSec = 60f, RunState = state, Actors = actors };
        var module = script.SyncActiveBoss(in initial);
        Assert.NotNull(module);
        var sink = new EncounterMechanicSink();

        void Emit(float now)
        {
            var world = new EncounterWorldView { NowSec = now, Arena = module.CurrentBounds, RunState = state, Actors = actors };
            sink.BeginFrame(now);
            module.Update(in world);
            module.Emit(in world, sink);
        }

        void Check(float now, Vector2 center, uint action, HazardKind kind, float innerRadius, float outerRadius)
        {
            Emit(now);
            var hazard = Assert.Single(sink.Hazards.ToArray());
            Assert.Equal(action, Assert.Single(sink.HazardMeta.ToArray()).ActionId);
            Assert.Equal(center, hazard.Origin);
            Assert.Equal(kind, hazard.Kind);
            Assert.Equal(outerRadius, hazard.Param1);
            Assert.Equal(innerRadius, hazard.Param2);
        }

        void Resolve(uint action, float time)
        {
            var source = action switch { 40600u => firstHelper, 40601u => secondHelper, _ => boss };
            // 效果事件可比读条结束早几毫秒，且可能携带接近原点的坐标。
            var effect = new ActorCastInfo { ActionId = action, HasLocation = true, LocationXZ = new Vector2(-0.015f) };
            var finish = new ActorCastInfo { ActionId = action };
            if (effectFirst)
            {
                module.DispatchEventCast(in source, in effect, time);
                module.DispatchCastFinished(in source, in finish, time + 0.007f);
            }
            else
            {
                module.DispatchCastFinished(in source, in finish, time);
                module.DispatchEventCast(in source, in effect, time + 0.007f);
            }
        }

        var cast = new ActorCastInfo
        {
            ActionId = 40599u, StartSec = 60f, EndSec = 65f, HasLocation = hasCastLocation,
            LocationXZ = new Vector2(-258.198f, 17.899f)
        };
        var origin = hasCastLocation ? cast.LocationXZ : boss.PosXZ;
        module.DispatchCastStarted(in boss, in cast, 60f);
        var second = cast with { ActionId = 40600u, EndSec = 68f };
        var third = cast with { ActionId = 40601u, EndSec = 71f };
        module.DispatchCastStarted(in firstHelper, in second, 60f);
        module.DispatchCastStarted(in secondHelper, in third, 60f);
        Check(64.9f, origin, 40599u, HazardKind.Circle, 0f, 10f);
        Resolve(40599u, 64.992f);
        Check(65f, origin, 40600u, HazardKind.Donut, 10f, 20f);
        Resolve(40600u, 67.992f);
        Check(68f, origin, 40601u, HazardKind.Donut, 20f, 30f);
        Resolve(40601u, 71.014f);
        Emit(71.1f);
        Assert.Empty(sink.Hazards.ToArray());

        // 新一轮用自己的起手，合法的零坐标也应保留。
        var again = cast with { HasLocation = true, LocationXZ = Vector2.Zero, StartSec = 146f, EndSec = 151f };
        module.DispatchCastStarted(in boss, in again, 146f);
        Resolve(40599u, 151f);
        Check(151.2f, Vector2.Zero, 40600u, HazardKind.Donut, 10f, 20f);
        Emit(158.1f);
        Assert.Empty(sink.Hazards.ToArray());
    }
}
