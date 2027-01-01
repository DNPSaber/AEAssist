using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine.Contracts;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Simulator;

/// <summary>Projects recorded world coordinates into a top-down map or an orbiting perspective camera.</summary>
internal sealed class ReplayPreviewScene
{
    private readonly ReplayFightTimeline _tape;
    private readonly List<Pose> _poses = [];
    private readonly record struct Pose(ReplayActorTrack Track, Vector2 Position, float Facing, bool Targetable, float Depth);

    private Vector2 _focus;
    private Vector2 _screen;
    private float _zoom = 1f;
    private float _span;
    private float _heading;
    private float _pitch = .85f;
    private float _sin;
    private float _cos;
    private float _tilt;
    private float _elevation;

    public ReplayPreviewScene(ReplayFightTimeline tape) => _tape = tape;

    public bool Perspective { get; set; }

    public void Reset()
    {
        _heading = 0f;
        _pitch = .85f;
        _zoom = 1f;
    }

    public void MoveCamera(Vector2 drag, float wheel)
    {
        _zoom = Math.Clamp(_zoom * MathF.Exp(.12f * wheel), .25f, 6f);
        if (!Perspective)
            return;
        _heading += drag.X * .01f;
        _pitch = Math.Clamp(_pitch + drag.Y * .008f, .25f, 1.45f);
    }

    public void Draw(ImDrawListPtr draw, Vector2 origin, Vector2 size, long atMs, IEnumerable<ReplayCastWindow> casts)
    {
        _screen = origin + size * .5f;
        _span = Math.Min(size.X, size.Y) * .018f * _zoom;
        (_sin, _cos) = MathF.SinCos(Perspective ? _heading : 0f);
        (_tilt, _elevation) = Perspective ? MathF.SinCos(_pitch) : (1f, 0f);
        draw.AddRectFilled(origin, origin + size, 0xff241609u);
        _poses.Clear();
        Vector2? boss = null;
        Vector2? party = null;
        foreach (var track in _tape.Actors)
        {
            if (track.Waypoints.Count == 0 || !track.IsPresentAt(atMs))
                continue;
            track.SamplePoseAt(atMs, out var point, out var facing, out _, out var targetable);
            if (track.Kind == ReplayEntityKind.Boss && targetable)
                boss ??= point;
            if (track.Kind == ReplayEntityKind.Player)
                party ??= point;
            _poses.Add(new Pose(track, point, facing, targetable, Depth(point)));
        }
        _focus = boss ?? party ?? (_poses.Count > 0 ? _poses[0].Position : default);

        for (var grid = -40; grid <= 40; grid += 5)
        {
            var color = grid == 0 ? 0xff80532au : 0xff47301cu;
            draw.AddLine(Project(_focus + new Vector2(-40, grid)), Project(_focus + new Vector2(40, grid)), color, 1f);
            draw.AddLine(Project(_focus + new Vector2(grid, -40)), Project(_focus + new Vector2(grid, 40)), color, 1f);
        }
        draw.AddText(Project(_focus - new Vector2(0, 20)), 0xffe2ddd2u, "N");

        var line = 0;
        foreach (var cast in casts)
        {
            if (cast.Event.CastGeometry is { } shape)
                DrawShape(draw, shape);
            else if (_tape.HitRules.TryGetValue(cast.Event.ActionId, out var rule)
                && rule.OuterRadius > 0 && rule.Kind is ReplayHitRuleKind.Circle or ReplayHitRuleKind.Donut
                && (rule.CenterX ?? cast.Event.X) is float x && (rule.CenterZ ?? cast.Event.Z) is float z)
            {
                DrawRing(draw, new Vector2(x, z), rule.OuterRadius);
                if (rule.Kind == ReplayHitRuleKind.Donut)
                    DrawRing(draw, new Vector2(x, z), rule.InnerRadiusOrHalfWidth);
            }
            if (line < 5)
                draw.AddText(origin + new Vector2(8, 7 + line++ * 17), 0xff8192ffu,
                    $"#{cast.Event.ActionId}   {(cast.EndMs - atMs) / 1000f:F2}s");
        }

        _poses.Sort(static (a, b) => a.Depth.CompareTo(b.Depth));
        foreach (var pose in _poses)
            DrawActor(draw, pose, atMs);
        if (_poses.Count == 0)
            draw.AddText(_screen - new Vector2(88, 7), 0xffe2ddd2u, "No positions at this time");
    }

    private float Depth(Vector2 v) => _sin * v.X + _cos * v.Y;

    private Vector2 Project(Vector2 pos, float height = 0)
    {
        var p = pos - _focus;
        var forward = Depth(p);
        var scale = Perspective ? 80f / Math.Max(8f, 80f - forward * _elevation - height * _tilt) : 1f;
        return _screen + new Vector2(_cos * p.X - _sin * p.Y, forward * _tilt - height * _elevation) * (_span * scale);
    }

    private void DrawActor(ImDrawListPtr draw, Pose pose, long atMs)
    {
        var actor = pose.Track;
        if (Vector2.DistanceSquared(pose.Position, _focus) > 80 * 80)
            return;
        var color = actor.Kind switch
        {
            ReplayEntityKind.Boss => 0xff7474f8u,
            ReplayEntityKind.Player => 0xffffcf58u,
            ReplayEntityKind.EventObj => 0xff63c2f8u,
            _ => 0xffd79ac6u,
        };
        if (actor.DeathAtMs <= atMs || !pose.Targetable)
            color = 0xff817769u;
        var isBoss = actor.Kind == ReplayEntityKind.Boss;
        var foot = Project(pose.Position);
        var top = Project(pose.Position, isBoss ? 4 : 2);
        var radius = Math.Clamp(_span * (isBoss ? 1.4f : .55f), 4f, 24f);
        if (Perspective)
        {
            draw.AddCircleFilled(foot, radius, 0x93000000u);
            draw.AddLine(foot, top, color, radius * 1.55f);
        }
        draw.AddCircleFilled(top, radius, color);
        var facing = new Vector2(MathF.Sin(pose.Facing), MathF.Cos(pose.Facing));
        draw.AddLine(top, Project(pose.Position + facing * (isBoss ? 2.4f : 1.5f), isBoss ? 4 : 2), 0xffffffffu, 2f);
        if (isBoss || actor.Kind == ReplayEntityKind.Player)
        {
            var label = isBoss ? $"Boss {actor.DataId}" :
                actor.PartyPosition == PartyPosition.None ? actor.JobId.ToString() : actor.PartyPosition.ToString();
            draw.AddText(top - new Vector2(9f, 18f + radius), 0xffffffffu, label);
        }
    }

    private void DrawShape(ImDrawListPtr draw, ReplayCastGeometry shape)
    {
        var center = new Vector2(shape.X, shape.Z);
        var facing = new Vector2(MathF.Sin(shape.FacingRad), MathF.Cos(shape.FacingRad));
        if (shape.Shape is "circle" or "donut")
        {
            DrawRing(draw, center, shape.Param1);
            if (shape.Shape == "donut")
                DrawRing(draw, center, shape.Param2);
        }
        else if (shape.Shape == "cone")
        {
            DrawRing(draw, center, shape.Param1, shape.FacingRad - shape.Param2, shape.Param2 * 2);
        }
        else if (shape.Shape is "rect" or "cross")
        {
            var cross = shape.Shape == "cross";
            DrawRect(facing);
            if (cross)
                DrawRect(new Vector2(facing.Y, -facing.X));

            void DrawRect(Vector2 direction)
            {
                var side = new Vector2(direction.Y, -direction.X) * shape.Param2;
                var start = cross ? center - direction * shape.Param1 : center;
                var end = center + direction * shape.Param1;
                draw.AddQuad(Project(start - side), Project(start + side), Project(end + side), Project(end - side), 0xff6d57ffu, 2f);
            }
        }
    }

    private void DrawRing(ImDrawListPtr draw, Vector2 center, float radius, float start = 0, float sweep = MathF.Tau)
    {
        var last = center;
        for (var i = 0; i <= 64; i++)
        {
            var angle = start + sweep * i / 64;
            var next = center + new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * radius;
            if (i != 0 || sweep < MathF.Tau)
                draw.AddLine(Project(last), Project(next), 0xff6d57ffu, 2f);
            last = next;
        }
        if (sweep < MathF.Tau)
            draw.AddLine(Project(last), Project(center), 0xff6d57ffu, 2f);
    }
}
