using System.Net;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>Opens finished combat logs without exposing machine paths in navigation URLs.</summary>
public sealed partial class StudioServer
{
    private async Task<(string? Content, string? Error, HttpStatusCode Status)> ReadReplaySourceAsync(
        string? content, string? filePath)
    {
        var raw = content;
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (string.IsNullOrWhiteSpace(filePath))
                return (null, "Provide either inputContent or inputPath.", HttpStatusCode.BadRequest);

            if (!_pathGuard.TryResolveSafeReadPath(
                    filePath,
                    StudioPathGuard.AllowedLogAndReplayExtensions,
                    _workspace.CombatLogsDirectory,
                    out var safePath,
                    out var pathErr,
                    out var pathCode))
            {
                var status = pathCode == "STUDIO-PATH-OUTSIDE-ROOT" ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest;
                return (null, pathErr, status);
            }

            if (!File.Exists(safePath))
                return (null, $"Input file not found: {safePath}", HttpStatusCode.NotFound);

            var fileInfo = new FileInfo(safePath);
            if (fileInfo.Length > MaxLocalInputFileBytes)
                return (null, $"Input file exceeds {MaxLocalInputFileBytes} bytes.", HttpStatusCode.RequestEntityTooLarge);

            raw = await File.ReadAllTextAsync(safePath, Encoding.UTF8, _cts.Token).ConfigureAwait(false);
        }

        return (raw, null, HttpStatusCode.OK);
    }

    private sealed record PreviewRequest(string? InputContent, string? InputPath, string? PartyPosition);

    private async Task HandleReplayTapeAsync(HttpListenerContext ctx)
    {
        var (req, status, err, code) = await ReadJsonBodyAsync<PreviewRequest>(
            ctx.Request, _cts.Token, MaxReplayBodyBytes).ConfigureAwait(false);
        if (req == null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, err!, code!)).ConfigureAwait(false);
            return;
        }
        var (tape, error, loadStatus) = await LoadTimelineFromInputAsync(
            req.InputContent, req.InputPath, "fflogs").ConfigureAwait(false);
        if (tape == null)
        {
            await WriteJsonAsync(ctx.Response, loadStatus, new StudioErrorResponse(false, error!, "STUDIO-TAPE-INPUT")).ConfigureAwait(false);
            return;
        }
        try
        {
            var trace = StudioReplayTape.Build(tape, req.PartyPosition);
            await WriteJsonAsync(ctx.Response, HttpStatusCode.OK, new
            {
                ok = true, tape.TerritoryId, tape.DutyName, trace,
            }).ConfigureAwait(false);
        }
        catch (InvalidDataException ex)
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.BadRequest,
                new StudioErrorResponse(false, ex.Message, "STUDIO-TAPE-INPUT")).ConfigureAwait(false);
        }
    }

    private sealed record FixtureRequest(string? InputPath, string? InputContent, long FromMs, long ToMs);

    private async Task HandleExportFixtureAsync(HttpListenerContext ctx)
    {
        var (req, status, error, code) = await ReadJsonBodyAsync<FixtureRequest>(ctx.Request, _cts.Token, MaxReplayBodyBytes).ConfigureAwait(false);
        if (req is null)
        {
            await WriteJsonAsync(ctx.Response, status, new StudioErrorResponse(false, error!, code!)).ConfigureAwait(false);
            return;
        }

        var (source, sourceError, sourceStatus) = await ReadReplaySourceAsync(req.InputContent, req.InputPath).ConfigureAwait(false);
        if (source is null)
        {
            await WriteJsonAsync(ctx.Response, sourceStatus, new StudioErrorResponse(false, sourceError!, "STUDIO-FIXTURE-INPUT")).ConfigureAwait(false);
            return;
        }

        try
        {
            var zip = CombatLogFixture.CreateArchive(source, req.FromMs, req.ToMs);
            await WriteArchiveAsync(ctx.Response, zip, "combat-fixture.zip").ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or FormatException)
        {
            await WriteJsonAsync(ctx.Response, HttpStatusCode.BadRequest, new StudioErrorResponse(false, ex.Message, "STUDIO-FIXTURE-RANGE")).ConfigureAwait(false);
        }
    }

    private async Task WriteArchiveAsync(HttpListenerResponse response, byte[] zip, string filename)
    {
        response.StatusCode = (int)HttpStatusCode.OK;
        response.ContentType = "application/zip";
        response.Headers["Content-Disposition"] = $"attachment; filename=\"{filename}\"";
        response.Headers["Cache-Control"] = "no-store";
        response.ContentLength64 = zip.LongLength;
        await response.OutputStream.WriteAsync(zip, _cts.Token).ConfigureAwait(false);
    }

    private async Task HandleLatestReplayAsync(HttpListenerContext ctx)
    {
        var root = _workspace.CombatLogsDirectory;
        var directory = new DirectoryInfo(Path.Combine(root, "combats"));
        if (!directory.Exists)
            directory = new DirectoryInfo(root);

        if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            foreach (var file in directory.EnumerateFiles("*.jsonl")
                         .Where(static file => (file.Attributes & FileAttributes.ReparsePoint) == 0)
                         .OrderByDescending(static file => file.LastWriteTimeUtc)
                         .ThenByDescending(static file => file.Name, StringComparer.Ordinal))
            {
                _cts.Token.ThrowIfCancellationRequested();
                if (!_pathGuard.TryResolveSafeReadPath(file.FullName, [".jsonl"], root, out var path, out _, out _))
                    continue;

                try
                {
                    if (!HasCombatEnd(path))
                        continue;
                    if (file.Length > MaxLocalInputFileBytes)
                    {
                        await WriteJsonAsync(ctx.Response, HttpStatusCode.RequestEntityTooLarge,
                            new StudioErrorResponse(false, "Latest log exceeds the local input limit.", "STUDIO-FILE-TOO-LARGE"))
                            .ConfigureAwait(false);
                        return;
                    }

                    var content = await File.ReadAllTextAsync(path, Encoding.UTF8, _cts.Token).ConfigureAwait(false);
                    var result = StudioCombatLogParser.ParseJsonl(content);
                    await WriteJsonAsync(ctx.Response, HttpStatusCode.OK,
                        new { inputPath = Path.GetRelativePath(root, path), log = result }).ConfigureAwait(false);
                    return;
                }
                catch (FileNotFoundException)
                {
                    // Log rotation can remove a file after enumeration.
                }
            }
        }

        await WriteJsonAsync(ctx.Response, HttpStatusCode.NotFound,
            new StudioErrorResponse(false, "No completed combat log was found.", "STUDIO-NO-COMPLETED-LOG"))
            .ConfigureAwait(false);
    }

    private static bool HasCombatEnd(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length > 64 * 1024)
            stream.Seek(-64 * 1024, SeekOrigin.End);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string? last = null;
        while (reader.ReadLine() is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
                last = line;
        }
        if (last is null)
            return false;

        try
        {
            using var doc = JsonDocument.Parse(last);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("ev", out var ev) && ev.ValueKind == JsonValueKind.String
                && ev.ValueEquals("combat.end")
                && (!root.TryGetProperty("d", out var data) || data.ValueKind != JsonValueKind.Object
                    || !data.TryGetProperty("hadCombat", out var hadCombat) || hadCombat.ValueKind != JsonValueKind.False);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
