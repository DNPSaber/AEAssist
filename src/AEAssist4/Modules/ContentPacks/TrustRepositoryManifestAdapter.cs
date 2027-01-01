using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework.Async;

namespace AEAssist4.ContentPacks;

// Trust manifests retain their script checks, credentials and per-character repository settings.
internal sealed class TrustRepositoryManifestAdapter(DutyFlowRepositoryService service)
{
    internal DutyFlowRepositoryService Service { get; } = service;

    private sealed record MergedSources(IReadOnlyList<ContentPackRepositorySourceSnapshot> Packs,
        IReadOnlyList<DutyFlowSourceSnapshot> Trust, IReadOnlyList<ContentPackRepositorySourceSnapshot> Combined);

    private MergedSources? _lastMerge;

    internal static string? ResolveSourceUrl(string url)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(url, out var location, out _) || location is null)
            return null;
        return location.Provider is DutyFlowRepositoryProvider.GitHub or DutyFlowRepositoryProvider.Gitee
            || location.DirectManifestUri?.AbsolutePath.EndsWith("/" + DutyFlowRepositoryUrlResolver.ManifestFileName,
                StringComparison.OrdinalIgnoreCase) == true
            ? location.NormalizedInputUrl
            : null;
    }

    internal bool Owns(string url) =>
        Service.Snapshot.Sources.Any(s => string.Equals(s.Url, url.Trim(), StringComparison.OrdinalIgnoreCase));

    internal IReadOnlyList<ContentPackRepositorySourceSnapshot> Merge(IReadOnlyList<ContentPackRepositorySourceSnapshot> packs)
    {
        var sources = Service.Snapshot.Sources;
        if (sources.Count == 0)
            return packs;
        var previous = Volatile.Read(ref _lastMerge);
        if (ReferenceEquals(packs, previous?.Packs) && ReferenceEquals(sources, previous.Trust))
            return previous.Combined;

        var result = new List<ContentPackRepositorySourceSnapshot>(packs);
        foreach (var source in sources)
        {
            if (packs.Any(p => string.Equals(p.Url, source.Url, StringComparison.OrdinalIgnoreCase)))
                continue;
            var state = source.State switch
            {
                DutyFlowSourceProbeState.Ready => ContentPackRepoProbeState.Ready,
                DutyFlowSourceProbeState.Failed => ContentPackRepoProbeState.Failed,
                DutyFlowSourceProbeState.Probing => ContentPackRepoProbeState.Probing,
                _ => ContentPackRepoProbeState.Idle,
            };
            result.Add(new(source.Url, source.Label, state, null, source.Error,
                LastProbedUtc: source.LastProbedAtUtc?.ToString("O")) { IsTrustRepository = true });
        }
        var merged = new MergedSources(packs, sources, result.ToArray());
        Volatile.Write(ref _lastMerge, merged);
        return merged.Combined;
    }

    internal async ContextFreeTask<ContentPackInstallResult> InstallAsync(string url, string packageId, CancellationToken ct)
    {
        var wasInstalled = Service.Snapshot.InstalledByPackageId.ContainsKey(packageId);
        if (await Service.InstallOrUpdatePackageAsync(url, packageId, ct).ConfigureAwait(false)
            && Service.Snapshot.InstalledByPackageId.TryGetValue(packageId, out var installed))
            return new(true, packageId, installed.Version, installed.Sha256, null, wasInstalled);

        Service.Snapshot.OperationsByPackageId.TryGetValue(packageId, out var status);
        return new(false, packageId, null, null, status?.Error ?? "Repository installation could not start.", false);
    }

    internal async ContextFreeTask<(string? ArchiveSha, string? Error)> StageAsync(
        string sourceUrl, Uri manifestUri, DutyFlowRepositoryPackage package, string stagingDir, CancellationToken token)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(sourceUrl, out var location, out var urlError))
            return (null, urlError ?? "Invalid repository URL.");

        var candidates = DutyFlowRepositoryUrlResolver.BuildPackageZipCandidates(location!, manifestUri, package);
        if (candidates.Count > 0 && string.IsNullOrWhiteSpace(package.Sha256))
            return (null, "SHA-256 is required for zip package downloads.");

        string? lastError = null;
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var downloadUri = candidate.Uri;
                if (candidate.IsGiteeLatestReleaseApi)
                {
                    var release = await Service.FetchBytesForSourceAsync(sourceUrl, downloadUri, manifestUri, token);
                    if (!DutyFlowRepositoryUrlResolver.TryExtractGiteeReleaseAssetUrl(release, candidate.AssetName ?? string.Empty, out var asset))
                    {
                        lastError = $"Latest Gitee release does not contain asset '{candidate.AssetName}'.";
                        continue;
                    }
                    downloadUri = asset!;
                }

                var bytes = await Service.FetchBytesForSourceAsync(sourceUrl, downloadUri, manifestUri, token);
                if (!DutyFlowPackageInstaller.VerifySha256(bytes, package.Sha256))
                    return (null, "SHA-256 verification failed for downloaded package archive.");
                if (!DutyFlowPackageInstaller.TryStageFromZip(bytes, package.PackageId, stagingDir, out var error, token))
                    return (null, error ?? "Archive extraction failed.");
                return (package.Sha256, null);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or RepositoryEndpointException)
            {
                // Policy and authorization failures cannot fall back to a different download.
                return (null, ex.Message);
            }
            catch (Exception ex) when (!token.IsCancellationRequested && DutyFlowRepositoryService.IsTransientOrFormatError(ex))
            {
                lastError = ex.Message;
            }
        }

        if (package.Files.Count == 0)
            return (null, lastError ?? "No downloadable package files.");
        if (package.Files.Count > DutyFlowPackageInstaller.MaxArchiveEntries)
            return (null, "Too many package files.");

        var files = new List<(string RelativePath, byte[] Bytes)>(package.Files.Count);
        var remaining = DutyFlowPackageInstaller.MaxArchiveUncompressedBytes;
        foreach (var entry in package.Files)
        {
            token.ThrowIfCancellationRequested();
            if (!DutyFlowPackageInstaller.TryValidateRelativePath(entry.Path, out var path, out var error))
                return (null, error ?? $"Invalid file path '{entry.Path}'.");
            if (!DutyFlowRepositoryUrlResolver.TryResolvePackageFileUri(manifestUri, entry, out var uri))
                return (null, $"Invalid file URL for '{path}'.");

            var bytes = await Service.FetchBytesForSourceAsync(sourceUrl, uri!, manifestUri, token);
            remaining -= bytes.Length;
            if (remaining < 0)
                return (null, "Package total size exceeds limit.");
            if (DutyFlowPackageInstaller.RequiresSha256ForLooseFile(path))
            {
                if (!DutyFlowPackageInstaller.VerifySha256(bytes, entry.Sha256))
                    return (null, $"SHA-256 is required and must match for script file '{path}'.");
            }
            else if (!string.IsNullOrWhiteSpace(entry.Sha256) && !DutyFlowPackageInstaller.VerifySha256(bytes, entry.Sha256))
                return (null, $"SHA-256 verification failed for '{path}'.");
            files.Add((path, bytes));
        }

        return DutyFlowPackageInstaller.TryStageFromFiles(files, package.PackageId, stagingDir, out var stageError)
            ? (null, null)
            : (null, stageError ?? "File staging failed.");
    }

    internal async ContextFreeTask<bool> ProbeAsync(string url, object probe, CancellationToken cancellationToken)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(url, out var location, out var parseError))
        {
            Service.UpdateSourceState(url, probe, DutyFlowSourceProbeState.Failed, null, null, parseError);
            return false;
        }

        if (!Service.UpdateSourceState(url, probe, DutyFlowSourceProbeState.Probing, null, null, null))
            return false;

        var candidates = DutyFlowRepositoryUrlResolver.BuildManifestProbeCandidates(location!);
        string? lastError = null;

        foreach (var candidate in candidates)
        {
            try
            {
                Uri manifestUri;
                if (candidate.IsGiteeLatestReleaseApi)
                {
                    var releaseJson = await Service.FetchBytesForSourceAsync(url, candidate.Uri, candidate.Uri, cancellationToken);
                    if (!DutyFlowRepositoryUrlResolver.TryExtractGiteeReleaseAssetUrl(
                            releaseJson,
                            DutyFlowRepositoryUrlResolver.ManifestFileName,
                            out var resolvedAsset))
                    {
                        lastError = $"Latest Gitee release does not contain {DutyFlowRepositoryUrlResolver.ManifestFileName} asset.";
                        continue;
                    }
                    manifestUri = resolvedAsset!;
                }
                else
                {
                    manifestUri = candidate.Uri;
                }

                var manifestBytes = await Service.FetchBytesForSourceAsync(url, manifestUri, manifestUri, cancellationToken);
                if (!DutyFlowRepositoryManifest.TryParse(manifestBytes, out var manifest, out var manifestError))
                {
                    lastError = manifestError;
                    continue;
                }

                return Service.UpdateSourceState(url, probe, DutyFlowSourceProbeState.Ready, manifest, manifestUri, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Service.UpdateSourceState(url, probe, DutyFlowSourceProbeState.Idle, null, null, null);
                throw;
            }
            catch (UnauthorizedAccessException ex) when (!cancellationToken.IsCancellationRequested)
            {
                lastError = ex.Message;
                break;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && DutyFlowRepositoryService.IsTransientOrFormatError(ex))
            {
                lastError = ex.Message;
            }
        }

        Service.UpdateSourceState(url, probe, DutyFlowSourceProbeState.Failed, null, null, lastError ?? $"Failed to locate {DutyFlowRepositoryUrlResolver.ManifestFileName}.");
        return false;
    }
}
