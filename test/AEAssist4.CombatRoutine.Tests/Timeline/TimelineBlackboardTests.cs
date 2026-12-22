using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Timeline;

// Verifies that TimelineInterpreter's embedded single-run blackboard resets atomically on RunGeneration change
// and never leaks state across separate interpreter instances (no global static singleton).
public sealed class TimelineBlackboardTests
{
    [Fact]
    public void SeparateInterpretersDoNotShareGlobalBlackboardState()
    {
        var a = new TimelineInterpreter();
        var b = new TimelineInterpreter();

        a.Blackboard.SetFlag("shared_key", true, "enc");
        a.Blackboard.SetInt("counter", 42L, "enc");
        a.Blackboard.SetVec2("anchor", new Vector2(10f, 20f), "enc");

        Assert.True(a.BlackboardReadView.GetFlag("shared_key"));
        Assert.Equal(42L, a.BlackboardReadView.GetInt("counter"));
        Assert.Equal(new Vector2(10f, 20f), a.BlackboardReadView.GetVec2("anchor"));

        Assert.False(b.BlackboardReadView.GetFlag("shared_key"));
        Assert.Equal(0L, b.BlackboardReadView.GetInt("counter"));
        Assert.Equal(Vector2.Zero, b.BlackboardReadView.GetVec2("anchor"));
    }

    [Fact]
    public void ClearingInterpreterResetsEmbeddedBlackboardAndAdvancesRunGeneration()
    {
        var interpreter = new TimelineInterpreter();
        var genBefore = interpreter.RunGeneration;

        interpreter.Blackboard.SetFlag("p2_ready", true, "enc");
        interpreter.Blackboard.SetInt("quote_idx", 3L, "enc");
        interpreter.Blackboard.SetEntityId("tether_src", 0x1001UL, "enc");
        interpreter.Blackboard.RecordSpatial("neurolink", 500UL, 100u, new Vector2(1f, 2f), 0f, "P1", 1.5f);

        Assert.True(interpreter.BlackboardReadView.GetFlag("p2_ready"));
        Assert.Equal(1, interpreter.BlackboardReadView.GetSpatialCount());

        interpreter.Clear();

        Assert.True(interpreter.RunGeneration > genBefore);
        Assert.False(interpreter.BlackboardReadView.GetFlag("p2_ready"));
        Assert.Equal(0L, interpreter.BlackboardReadView.GetInt("quote_idx"));
        Assert.Equal(0UL, interpreter.BlackboardReadView.GetEntityId("tether_src"));
        Assert.Equal(0, interpreter.BlackboardReadView.GetSpatialCount());
    }
}
