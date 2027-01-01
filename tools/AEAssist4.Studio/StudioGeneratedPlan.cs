using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace AEAssist4.Studio;

/// <summary>Only numeric offsets in freshly generated scripts are editable from the browser.</summary>
internal sealed class StudioGeneratedPlan(StudioTimelineComposer.Encounter encounter)
{
    public sealed record Window(
        string Key, string Kind, string Command, long AtMs, long DurationMs, long MinMs, long MaxMs);

    private readonly List<Window> _windows = [];
    public IReadOnlyList<Window> Windows => _windows;

    public string Read(string script, Dictionary<string, long> edits)
    {
        var root = CSharpSyntaxTree.ParseText(script).GetRoot();
        if (root.ContainsDiagnostics)
            throw new InvalidDataException("The generated script could not be parsed.");

        var changes = new Dictionary<ExpressionSyntax, long>();
        foreach (var call in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            var method = MethodName(call);
            if (method is not ("OnMechanic" or "AllowBurstWindow" or "HoldBurstWindow"))
                continue;
            var args = call.ArgumentList.Arguments;
            var id = Literal(args[0]);
            var key = $"{_windows.Count}/{method}/{id}";
            var edited = edits.Remove(key, out var requested);
            if (method == "OnMechanic")
            {
                var impact = encounter.Impacts[id];
                var phase = encounter.Phases[impact.PhaseId];
                var lead = Number(args[2]);
                var duration = Number(args[3]);
                var command = call.Ancestors().OfType<InvocationExpressionSyntax>()
                    .FirstOrDefault(x => MethodName(x) == "UseCommand");
                var label = command == null ? id : Literal(command.ArgumentList.Arguments[0]);
                var offset = edited ? requested : impact.AtMs - lead;
                var max = Math.Min(phase.EndMs - 1, impact.AtMs);
                if (edited)
                {
                    CheckOffset(offset, phase.StartMs, max);
                    changes.Add(args[2].Expression, impact.AtMs - offset);
                }
                _windows.Add(new Window(key, "mitigation", label, offset, duration, phase.StartMs, max));
            }
            else
            {
                var phase = encounter.Phases[id];
                var start = Number(args[1]);
                var duration = Number(args[2]) - start;
                var at = edited ? requested : phase.StartMs + start;
                var max = phase.EndMs - duration;
                if (edited)
                {
                    CheckOffset(at, phase.StartMs, max);
                    changes.Add(args[1].Expression, at - phase.StartMs);
                    changes.Add(args[2].Expression, at - phase.StartMs + duration);
                }
                _windows.Add(new Window(key, method == "AllowBurstWindow" ? "burst" : "hold",
                    id, at, duration, phase.StartMs, max));
            }
        }

        if (changes.Count == 0)
            return script;
        return root.ReplaceNodes(changes.Keys, (node, _) =>
            SyntaxFactory.ParseExpression(changes[node].ToString(CultureInfo.InvariantCulture))
                .WithTriviaFrom(node)).ToFullString();
    }

    private static void CheckOffset(long at, long min, long max)
    {
        if (at < min || at > max)
            throw new InvalidDataException($"The job window must start between {min} ms and {max} ms.");
    }

    private static string? MethodName(InvocationExpressionSyntax call)
        => (call.Expression as MemberAccessExpressionSyntax)?.Name.Identifier.ValueText;

    private static string Literal(ArgumentSyntax arg)
        => arg.Expression is LiteralExpressionSyntax literal
            ? literal.Token.ValueText : throw new InvalidDataException("Expected a generated timeline literal.");

    private static long Number(ArgumentSyntax arg)
        => long.Parse(Literal(arg), NumberStyles.None, CultureInfo.InvariantCulture);
}
