using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>Imports recordings and builds draft bundles in request-scoped directories.</summary>
public sealed partial class StudioServer
{
    private sealed record TimelineSourceRequest(string? InputPath, string? InputContent, string InputKind = "auto");
    private sealed record GenerateDraftRequest(
        StudioTimelineDraft Draft, string Profile, Dictionary<string, long>? Edits, bool Validate);

    private async Task HandleAnalyzeTimelineAsync(HttpListenerContext ctx)
    {
        var (req, status, err, code) = await ReadJsonBodyAsync<TimelineSourceRequest>(ctx.Request, _cts.Token, MaxReplayBodyBytes).ConfigureAwait(false);
        if (req == null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, code!)).ConfigureAwait(false);
            return;
        }

        var (tape, error, loadStatus) = await LoadTimelineFromInputAsync(
            req.InputContent, req.InputPath, req.InputKind).ConfigureAwait(false);
        if (tape == null)
        {
            await WriteJsonAsync(ctx.Response, loadStatus, new StudioErrorResponse(false, error!, "STUDIO-TIMELINE-INPUT")).ConfigureAwait(false);
            return;
        }

        try
        {
            var draft = StudioTimelineAnalyzer.Analyze(tape);
            var tools = new StudioTimelineTools(_options);
            var profiles = tools.Profiles.ToArray();
            var profile = tape.Actors.Where(a => a.Kind == ReplayEntityKind.Player)
                .Select(a => a.JobId.ToString().ToLowerInvariant()).FirstOrDefault(p => profiles.Contains(p))
                ?? profiles.FirstOrDefault(p => p == "bard") ?? profiles.FirstOrDefault();
            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
            {
                ok = true, draft, profile, profiles, tools.CanValidate,
            }).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.BadRequest, new StudioErrorResponse(false, ex.Message, "STUDIO-TIMELINE-INPUT")).ConfigureAwait(false);
        }
    }

    private async Task HandleGenerateTimelineAsync(HttpListenerContext ctx)
    {
        var (req, _, err, code) = await ReadJsonBodyAsync<GenerateDraftRequest>(ctx.Request, _cts.Token).ConfigureAwait(false);
        if (req?.Draft == null)
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, err ?? "Missing draft.", code ?? "STUDIO-TIMELINE-DRAFT")).ConfigureAwait(false);
            return;
        }

        var ct = _cts.Token;
        await _compileGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var encounter = StudioTimelineComposer.Compose(req.Draft);
            var tools = new StudioTimelineTools(_options);
            var edits = req.Edits ?? [];
            if (edits.Count > 8192)
                throw new InvalidDataException("Too many edits.");

            var temp = Directory.CreateTempSubdirectory("ae4-timeline-");
            object response;
            try
            {
                var root = temp.FullName;
                var job = $"draft_{req.Draft.TerritoryId}.job.json";
                await File.WriteAllTextAsync(Path.Combine(root, "encounter.json"), encounter.Json, ct).ConfigureAwait(false);
                await tools.GenerateAsync(root, req.Profile, job, ct).ConfigureAwait(false);
                var jobJson = await File.ReadAllTextAsync(Path.Combine(root, job), ct).ConfigureAwait(false);
                using var document = JsonDocument.Parse(jobJson);
                var acr = document.RootElement.GetProperty("acrId").GetString();
                if (string.IsNullOrEmpty(acr) || !acr.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-')
                    || acr is "." or "..")
                    throw new InvalidDataException("Invalid generated ACR ID.");

                var plan = new StudioGeneratedPlan(encounter);
                var files = new Dictionary<string, string>
                {
                    ["timeline/encounter.json"] = encounter.Json,
                    [$"timeline/jobs/{acr}/{job}"] = jobJson,
                };
                foreach (var script in document.RootElement.GetProperty("scripts").EnumerateArray())
                {
                    var name = script.GetString();
                    if (string.IsNullOrEmpty(name) || Path.GetFileName(name) != name || !name.EndsWith(".cs", StringComparison.Ordinal)
                        || name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('.' or '_')))
                        throw new InvalidDataException("Unexpected generated script name.");
                    var path = Path.Combine(root, name);
                    var original = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
                    var generated = plan.Read(original, edits);
                    if (generated != original)
                        await File.WriteAllTextAsync(path, generated, ct).ConfigureAwait(false);
                    files.Add($"timeline/jobs/{acr}/{name}", generated);
                }
                if (edits.Count != 0)
                    throw new InvalidDataException("Job windows have changed. Regenerate the plan before editing.");
                JsonElement? validation = req.Validate
                    ? await tools.ValidateAsync(root, req.Profile, job, ct).ConfigureAwait(false)
                    : null;
                response = new
                {
                    ok = true, plan.Windows, validation, files = files.Keys,
                    archive = CreateTimelineBundle(files),
                };
            }
            finally
            {
            try
            {
                temp.Delete(recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Trace.TraceWarning("Could not clean up the timeline workspace ({0}).", ex.GetType().Name);
            }
            }
            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, response).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidDataException
            or InvalidOperationException or ArgumentException or TimeoutException)
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, ex.Message, "STUDIO-TIMELINE-GENERATE")).ConfigureAwait(false);
        }
        finally
        {
            _compileGate.Release();
        }
    }

    private static byte[] CreateTimelineBundle(Dictionary<string, string> files)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, text) in files)
            {
                var entry = zip.CreateEntry(name, CompressionLevel.Fastest);
                entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(text));
            }
        }
        return output.ToArray();
    }
}
