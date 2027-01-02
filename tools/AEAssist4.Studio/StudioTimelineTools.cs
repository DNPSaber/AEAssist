using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework.Services;

namespace AEAssist4.Studio;

/// <summary>Resolves the shipped validator and its job profiles without accepting executable paths over HTTP.</summary>
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Offline Studio drains the validator process streams and observes cancellation outside the game.")]
internal sealed class StudioTimelineTools
{
    private const string Entry = "AEAssist4.Timeline.Validator.dll";
    private readonly string? _validator;
    private readonly string? _acr;
    private readonly Dictionary<string, string> _profiles = new(StringComparer.Ordinal);

    public IEnumerable<string> Profiles => _profiles.Keys.Order(StringComparer.Ordinal);
    public bool CanValidate => _acr != null && _validator != null && _profiles.Count != 0;

    public StudioTimelineTools(StudioOptions options)
    {
        var toolRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var explicitPath = Environment.GetEnvironmentVariable("AEASSIST4_TIMELINE_CLI");
        var candidates = new[]
        {
            explicitPath,
            Path.Combine(toolRoot, "TimelineSkills", "cli", Entry),
            Path.Combine(toolRoot, "Timeline.Validator", Entry),
            Path.Combine(toolRoot, "cli", Entry),
        };
        _validator = candidates.FirstOrDefault(p => File.Exists(p) && string.Equals(Path.GetFileName(p), Entry, StringComparison.OrdinalIgnoreCase));
        if (_validator == null)
            return;
        _validator = Path.GetFullPath(_validator);
        var cli = Path.GetDirectoryName(_validator)!;
        var root = new[] { Path.Combine(cli, "job-profiles"), Path.Combine(cli, "..", "job-profiles") }
            .FirstOrDefault(Directory.Exists);
        if (root != null)
        {
            foreach (var file in Directory.EnumerateFiles(root, "*.json"))
            {
                var key = Path.GetFileNameWithoutExtension(file);
                if (key.Length > 0 && key.All(char.IsAsciiLetterLower))
                    _profiles.TryAdd(key, Path.GetFullPath(file));
            }
        }

        _acr = new[] { options.DefaultAcrDirectory, options.UserAcrDirectory }.FirstOrDefault(Directory.Exists);
        if (_acr == null && Path.GetFileName(toolRoot).Equals("Tools", StringComparison.OrdinalIgnoreCase)
            && string.Equals(Path.GetFileName(Path.GetDirectoryName(toolRoot)), "Output", StringComparison.OrdinalIgnoreCase))
        {
            var output = Path.GetDirectoryName(toolRoot)!;
            _acr = new[] { Path.Combine(output, "Release", "ACR"), Path.Combine(output, "Debug", "ACR") }
                .FirstOrDefault(Directory.Exists);
        }
        if (_acr != null)
            _acr = Path.GetFullPath(_acr);
    }

    public string GetProfileFile(string name)
    {
        if (_validator == null || _profiles.Count == 0)
            throw new InvalidOperationException("Timeline.Validator and job profiles must be installed with Studio.");
        if (string.IsNullOrEmpty(name) || !_profiles.TryGetValue(name, out var path))
            throw new InvalidDataException("Select a job from the installed profiles.");
        return path;
    }

    public async Task GenerateAsync(string root, string profile, string job, CancellationToken token)
    {
        var (code, output) = await RunAsync(root, token,
            "generate-job", "--encounter-file", "encounter.json", "--profile", GetProfileFile(profile),
            "--out", job).ConfigureAwait(false);
        if (code != 0 || !File.Exists(Path.Combine(root, job)))
            throw new InvalidDataException($"Timeline generation failed. {output}");
    }

    public async Task<JsonElement> ValidateAsync(string root, string profile, string job, CancellationToken token)
    {
        if (_acr == null)
            throw new InvalidOperationException("Configure Studio with an ACR directory for L1–L5 validation.");
        var (code, output) = await RunAsync(root, token, "validate", "--level=all",
            "--encounter", "encounter.json", "--job", job, "--profile", GetProfileFile(profile),
            "--acr-dir", _acr, "--json", "validation.json").ConfigureAwait(false);
        var path = Path.Combine(root, "validation.json");
        if (!File.Exists(path))
            throw new InvalidOperationException($"No validation report was produced. {output}");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(path, token).ConfigureAwait(false));
        return ReadValidationReport(doc.RootElement, code);
    }

    internal static JsonElement ReadValidationReport(JsonElement report, int code)
    {
        var levels = report.GetProperty("levels");
        var complete = levels.EnumerateArray().Select(l => l.GetProperty("level").GetString()).Order()
            .SequenceEqual(["L1", "L2", "L3", "L4", "L5"]);
        var passed = complete && code == 0 && report.GetProperty("passed").GetBoolean()
            && levels.EnumerateArray().All(l => l.GetProperty("passed").GetBoolean());
        return JsonSerializer.SerializeToElement(new
        {
            passed, complete, levels, summary = report.GetProperty("summary"),
            findings = report.GetProperty("findings"),
            metrics = report.TryGetProperty("metrics", out var metrics) ? (JsonElement?)metrics : null,
        });
    }

    private async Task<(int ExitCode, string Output)> RunAsync(string root, CancellationToken token, params string[] args)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(4));
        var command = DotnetHostResolver.ResolveLaunchCommand(_validator!);
        var start = DotnetHostResolver.CreateProcessStartInfo(command, root);
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardOutputEncoding = Encoding.UTF8;
        start.StandardErrorEncoding = Encoding.UTF8;
        foreach (var arg in args)
            start.ArgumentList.Add(arg);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Failed to start Timeline.Validator.");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        try
        {
            await child.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!child.HasExited)
                child.Kill(entireProcessTree: true);
            await child.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            throw new TimeoutException("Timeline.Validator timed out.");
        }
        var message = $"{await stderr.ConfigureAwait(false)} {await stdout.ConfigureAwait(false)}".Trim();
        return (child.ExitCode, message[..Math.Min(message.Length, 1600)]);
    }
}
