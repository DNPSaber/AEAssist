using AEAssist4.CombatReplay;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator;

/// <summary>Rewinds a private simulation without replaying events into the live mock host.</summary>
internal sealed class ReplayPreviewPlayer
{
    private readonly FightSchedule? _schedule;
    private readonly IReadOnlyList<ReplayCastWindow> _casts;
    private ReplayWorldPlayer _driver;
    private double _fractionalMs;
    private double _speed = 1d;

    public ReplayPreviewPlayer(ReplayFightTimeline tape, FightSchedule? schedule = null)
    {
        Tape = tape;
        _schedule = schedule;
        _driver = new ReplayWorldPlayer(World, tape, schedule);
        _casts = tape.BuildHostileCastTrack();
    }

    public ReplayFightTimeline Tape { get; }
    public SimulatedCombatWorld World { get; private set; } = new();
    public long ElapsedMs => _driver.ElapsedMs;
    public int AppliedEvents => _driver.AppliedEvents;
    public bool Playing { get; private set; }
    public double Speed
    {
        get => _speed;
        set => _speed = double.IsFinite(value) && value is >= 0.25 and <= 4
            ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }

    public void Play()
    {
        if (ElapsedMs >= Tape.DurationMs)
            Seek(0);
        Playing = Tape.DurationMs > 0;
    }

    public void Pause() => Playing = false;

    public void Seek(long atMs)
    {
        Pause();
        _fractionalMs = 0;
        atMs = Math.Clamp(atMs, 0, Tape.DurationMs);
        if (atMs < ElapsedMs)
        {
            World = new SimulatedCombatWorld();
            _driver = new ReplayWorldPlayer(World, Tape, _schedule);
        }
        _driver.RunTo(atMs);
    }

    public void Tick(double seconds)
    {
        if (!Playing || !double.IsFinite(seconds) || seconds <= 0d)
            return;
        var remaining = Tape.DurationMs - ElapsedMs;
        var delta = Math.Min(remaining, seconds * 1000d * Speed + _fractionalMs);
        var elapsed = (long)delta;
        _fractionalMs = delta - elapsed;
        if (elapsed > 0)
            _driver.RunTo(ElapsedMs + elapsed);
        if (ElapsedMs >= Tape.DurationMs)
            Pause();
    }

    public IEnumerable<ReplayCastWindow> ActiveCasts(long atMs)
    {
        var low = 0;
        var high = _casts.Count;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (_casts[mid].Event.AtMs <= atMs - 120_000L)
                low = mid + 1;
            else
                high = mid;
        }
        for (var i = low; i < _casts.Count && _casts[i].Event.AtMs <= atMs; i++)
            if (_casts[i].EndMs > atMs)
                yield return _casts[i];
    }
}
