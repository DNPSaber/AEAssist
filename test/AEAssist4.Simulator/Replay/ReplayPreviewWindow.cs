using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.Simulation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Simulator;

/// <summary>Interactive tape preview with independent seek and an optional host-time view.</summary>
internal sealed class ReplayPreviewWindow(ReplayFightTimeline tape, FightSchedule? schedule)
{
    private readonly ReplayPreviewPlayer _player = new(tape, schedule);
    private readonly ReplayPreviewScene _scene = new(tape);
    private bool _followHost = true;
    private long? _scrubMs;

    public void Tick(double seconds) => _player.Tick(seconds);

    public void Draw(ReplayWorldPlayer host, SimulatedCombatWorld world)
    {
        ImGui.SetNextWindowPos(new Vector2(590f, 35f), ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(new Vector2(655f, 600f), ImGuiCond.FirstUseEver);
        using var window = UiWindow.Begin("Replay preview###SimulatorReplay", ImGuiWindowFlags.None);
        if (!window.Visible)
            return;

        if (ImGui.Button(_player.Playing ? "Pause" : "Play"))
        {
            if (_player.Playing)
                _player.Pause();
            else
            {
                if (_followHost)
                    _player.Seek(host.ElapsedMs);
                _followHost = false;
                _player.Play();
            }
        }

        ImGui.SameLine();
        if (ImGui.Button("Host time"))
        {
            _player.Pause();
            _followHost = true;
            _scrubMs = null;
        }
        foreach (var speed in (ReadOnlySpan<double>)[0.25d, 0.5d, 1d, 2d, 4d])
        {
            ImGui.SameLine();
            if (ImGui.Button(speed == _player.Speed ? $"[{speed}x]" : $"{speed}x"))
                _player.Speed = speed;
        }
        ImGui.SameLine();
        if (ImGui.Button(_scene.Perspective ? "View 2D" : "View 3D"))
            _scene.Perspective = !_scene.Perspective;
        ImGui.SameLine();
        if (ImGui.Button("Reset view"))
            _scene.Reset();

        long CurrentMs() => _scrubMs ?? (_followHost ? host.ElapsedMs : _player.ElapsedMs);
        var seconds = CurrentMs() * .001f;
        ImGui.SetNextItemWidth(-1f);
        if (UiInput.SliderFloat("##TapeTime", ref seconds, 0f, Math.Max(.001f, tape.DurationMs * .001f), "%.3f s"))
        {
            _player.Pause();
            _followHost = false;
            _scrubMs = Math.Clamp((long)Math.Round(seconds * 1000d), 0, tape.DurationMs);
        }
        // Draw while dragging, reconstruct the simulation once on release.
        if (_scrubMs is long at && !ImGui.IsItemActive())
        {
            _player.Seek(at);
            _scrubMs = null;
        }

        var time = CurrentMs();
        var phase = (_followHost ? world : _player.World).CurrentPhaseId;
        var mode = _followHost ? "Host" : _scrubMs.HasValue ? "Seeking" : "Preview";
        if (_scrubMs.HasValue || string.IsNullOrEmpty(phase))
            phase = $"P{1 + tape.RecordedPhaseStartMs.Count(t => t <= time)}";
        var applied = _followHost ? host.AppliedEvents : _player.AppliedEvents;
        ImGui.TextUnformatted($"{mode}   {Clock(time)} / {Clock(tape.DurationMs)}   {phase}   {applied}/{tape.Events.Count} events");
        ImGui.TextDisabled("Scrub or play in a separate simulation. Drag to orbit in 3D. Scroll to zoom.");

        var area = Vector2.Max(ImGui.GetContentRegionAvail(), new Vector2(140f, 120f));
        var origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##ReplayMap", area);
        if (ImGui.IsItemHovered() || ImGui.IsItemActive())
        {
            var io = ImGui.GetIO();
            _scene.MoveCamera(ImGui.IsItemActive() ? io.MouseDelta : Vector2.Zero, io.MouseWheel);
        }
        var draw = ImGui.GetWindowDrawList();
        using var clip = new ClipRectScope(draw, origin, origin + area);
        _scene.Draw(draw, origin, area, time, _player.ActiveCasts(time));
    }

    private static string Clock(long ms) => $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
}
