using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using AEAssist4.ReleaseTool.Core;
using AEAssist4.ReleaseTool.Models;
using AEAssist4.ReleaseTool.Services;
using Microsoft.Win32;

namespace AEAssist4.ReleaseTool;

// 发布主窗口：验证清单 → 对比云端 → 发布；所有网络/哈希工作在后台线程，界面只消费进度快照。
public partial class MainWindow : Window
{
    private readonly ObservableCollection<AcrPackageChoice> _packages = [];
    private readonly ReleaseToolConfig _config;
    private readonly string _configPath;
    private readonly string _versionFilePath;
    private ReleaseVersionFile? _versionFile;
    private ReleaseBuildResult? _buildResult;
    private ReleaseManifest? _manifest;
    private ReleasePlan? _plan;
    private readonly List<(ReleaseModuleDefinition Definition, ReleaseModuleBuildResult Build)> _modulePreviews = [];
    private string? _validatedTarget;
    private CancellationTokenSource? _cancellation;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();

        _config = ToolConfigStore.Load(out _configPath);
        OssDirectoryBox.Text = ResolveInput(_config.Source, ToolPaths.DefaultOssDirectory);
        AcrDirectoryBox.Text = ResolveInput(_config.Acr, ToolPaths.DefaultAcrDirectory);
        BucketBox.Text = _config.Bucket;
        RegionBox.Text = _config.Region;
        PrefixBox.Text = _config.Prefix;
        SecretIdBox.Password = _config.SecretId;
        SecretKeyBox.Password = _config.SecretKey;
        _versionFilePath = ToolPaths.DefaultVersionFile();
        try
        {
            _versionFile = ReleaseVersionFile.Read(_versionFilePath);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or FormatException)
        {
            _versionFile = null;
            AppendLog($"版本文件读取失败：{_versionFilePath}：{ex.Message}");
        }

        IncludePdbBox.IsChecked = _config.IncludePdb;
        KeepStaleBox.IsChecked = _config.KeepStale;
        PackageList.ItemsSource = _packages;

        BucketBox.TextChanged += (_, _) => UpdateManifestUrl();
        RegionBox.TextChanged += (_, _) => UpdateManifestUrl();
        PrefixBox.TextChanged += (_, _) => UpdateManifestUrl();

        RefreshPackages();
        UpdateManifestUrl();
        UpdateTargetUiState();
        AppendLog("配置文件：" + _configPath);
        AppendLog("版本文件：" + _versionFilePath);
        AppendLog("工具就绪。版本索引：" + ReleaseObjectKeys.IndexUrl(_config.Bucket, _config.Region, _config.Prefix));
    }

    private static string ResolveInput(string value, Func<string> fallback)
        => string.IsNullOrWhiteSpace(value) ? fallback() : ToolPaths.ResolveInputPath(value);

    private void UpdateManifestUrl()
    {
        var bucket = BucketBox.Text.Trim();
        var region = RegionBox.Text.Trim();
        var prefix = ReleaseObjectKeys.NormalizePrefix(PrefixBox.Text);
        ManifestUrlText.Text = string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(region)
            ? "-"
            : ReleaseObjectKeys.IndexUrl(bucket, region, prefix);
    }

    private void RefreshPackages_Click(object sender, RoutedEventArgs e) => RefreshPackages();

    private void RefreshPackages()
    {
        var previous = _packages.Where(package => package.IsSelected)
            .Select(package => package.FolderName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var configured = _config.Packages.ToHashSet(StringComparer.OrdinalIgnoreCase);

        _packages.Clear();
        var acrDirectory = AcrDirectoryBox.Text.Trim();
        if (!Directory.Exists(acrDirectory))
        {
            AppendLog($"ACR 目录不存在：{acrDirectory}");
            return;
        }

        foreach (var directory in Directory.GetDirectories(acrDirectory).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(directory);
            if (!File.Exists(Path.Combine(directory, name + ".dll")))
                continue;
            if (File.Exists(Path.Combine(directory, ".acr-source.json")))
            {
                AppendLog($"跳过外部仓库管理的 ACR：{name}");
                continue;
            }

            var selected = previous.Count == 0
                ? configured.Count == 0 || configured.Contains(name)
                : previous.Contains(name);
            _packages.Add(new AcrPackageChoice(name, selected));
        }

        AppendLog($"发现 {_packages.Count} 个可发布 ACR 包。");
    }

    private void BrowseOss_Click(object sender, RoutedEventArgs e)
    {
        if (PickFolder("选择 OssRelease 目录", OssDirectoryBox.Text) is { } directory)
            OssDirectoryBox.Text = directory;
    }

    private void BrowseAcr_Click(object sender, RoutedEventArgs e)
    {
        if (PickFolder("选择 ACR 目录", AcrDirectoryBox.Text) is { } directory)
        {
            AcrDirectoryBox.Text = directory;
            RefreshPackages();
        }
    }

    private static string? PickFolder(string title, string current)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (Directory.Exists(current))
            dialog.InitialDirectory = current;
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    private void SelectAllPackages_Click(object sender, RoutedEventArgs e)
    {
        foreach (var package in _packages)
            package.IsSelected = true;
    }

    private void SelectNoPackages_Click(object sender, RoutedEventArgs e)
    {
        foreach (var package in _packages)
            package.IsSelected = false;
    }

    private string SelectedPublishTarget()
        => (PublishTargetBox?.SelectedItem as ComboBoxItem)?.Tag as string ?? "full";

    private static bool IsStandaloneModuleTarget(string target)
        => target is "timelines" or "timeline-skills" or "modules-all";

    private ReleaseVersionBump SelectedBump()
        => ReleaseSemanticVersion.TryParseBump((BumpModeBox?.SelectedItem as ComboBoxItem)?.Tag as string, out var bump)
            ? bump
            : ReleaseVersionBump.Minor;

    private ReleaseSemanticVersion? ResolveTargetVersion()
        => _versionFile?.ResolveTargetVersion(SelectedBump());

    private void BumpMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        _manifest = null;
        _plan = null;
        _modulePreviews.Clear();
        _validatedTarget = null;
        UpdateTargetUiState();
    }

    private void PublishTarget_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded)
            return;

        _manifest = null;
        _plan = null;
        _modulePreviews.Clear();
        _validatedTarget = null;
        UpdateTargetUiState();
    }

    private void UpdateTargetUiState()
    {
        var target = SelectedPublishTarget();
        var standalone = IsStandaloneModuleTarget(target);
        if (BumpModeBox is not null)
            BumpModeBox.IsEnabled = !_busy && !standalone;

        if (VersionBox is not null)
        {
            if (standalone)
            {
                VersionBox.Text = "（独立模块由云端 versions.json 自动递增）";
                VersionBox.ToolTip = "独立模块版本号由云端 versions.json 推导，不修改本地 version.json。";
            }
            else
            {
                var targetVersion = ResolveTargetVersion();
                VersionBox.Text = targetVersion?.ToString() ?? "-";
                VersionBox.ToolTip = _versionFile is null
                    ? $"版本文件读取失败：{_versionFilePath}"
                    : _versionFile.SchemaVersion == ReleaseVersionFile.LegacyNextVersionSchemaVersion
                        ? $"来自 {_versionFilePath}（schema v1）；发布成功后自增并写入下一版本。"
                        : $"上次已发布：{_versionFile.Version}；本次将发布：{targetVersion}，成功后记录为 {_versionFile.ResolveNextStoredVersion(targetVersion!.Value, SelectedBump())}。";
            }
        }

        if (OssDirectoryBox is not null)
            OssDirectoryBox.IsEnabled = !_busy && !standalone;
        if (BrowseOssButton is not null)
            BrowseOssButton.IsEnabled = !_busy && !standalone;
        if (AcrDirectoryBox is not null)
            AcrDirectoryBox.IsEnabled = !_busy && !standalone;
        if (BrowseAcrButton is not null)
            BrowseAcrButton.IsEnabled = !_busy && !standalone;
        if (RefreshPackagesButton is not null)
            RefreshPackagesButton.IsEnabled = !_busy && !standalone;
        if (PackageList is not null)
            PackageList.IsEnabled = !_busy && !standalone;
        if (SelectAllPackagesButton is not null)
            SelectAllPackagesButton.IsEnabled = !_busy && !standalone;
        if (SelectNoPackagesButton is not null)
            SelectNoPackagesButton.IsEnabled = !_busy && !standalone;
    }

    private async void Validate_Click(object sender, RoutedEventArgs e) => await ValidateAsync();

    private async Task ValidateAsync()
    {
        if (_busy)
            return;

        SetBusy(true);
        _cancellation = new CancellationTokenSource();
        try
        {
            await RunValidateCoreAsync(_cancellation.Token);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async Task<bool> RunValidateCoreAsync(CancellationToken cancellationToken)
    {
        var target = SelectedPublishTarget();
        if (IsStandaloneModuleTarget(target))
            return await RunValidateModulesCoreAsync(target, cancellationToken);

        var options = BuildOptions();
        if (options is null)
            return false;

        try
        {
            _manifest = null;
            _plan = null;
            _modulePreviews.Clear();
            _validatedTarget = null;
            var progress = new Progress<ReleaseBuildProgress>(value =>
            {
                StatusText.Text = $"校验 {value.Completed}/{value.Total}";
                ProgressBar.Value = value.Total > 0 ? (double)value.Completed / value.Total * 100 : 0;
            });

            _buildResult = await Task.Run(
                () => ReleaseManifestBuilder.Build(options, progress, cancellationToken),
                cancellationToken);
            _manifest = _buildResult.Manifest;

            var manifestPath = LocalManifestPath(options.OssDirectory);
            ReleaseManifestJson.Write(manifestPath, _manifest);

            if (string.Equals(target, "full", StringComparison.Ordinal))
            {
                foreach (var definition in ReleaseModuleCatalog.All)
                {
                    var moduleDir = Path.Combine(
                        options.OssDirectory,
                        definition.BundlePrefix.TrimEnd('/').Replace('/', Path.DirectorySeparatorChar));
                    if (!Directory.Exists(moduleDir))
                        continue;

                    var modBuild = await Task.Run(
                        () => ReleaseManifestBuilder.BuildModule(
                            new ReleaseModuleBuildOptions
                            {
                                ModuleId = definition.Id,
                                SourceDirectory = moduleDir,
                                ReleaseVersion = options.ReleaseVersion,
                                IncludePdb = options.IncludePdb,
                                DisplayKey = definition.DisplayKey,
                                DefaultSelected = definition.DefaultSelected,
                            },
                            progress: null,
                            cancellationToken),
                        cancellationToken);
                    _modulePreviews.Add((definition, modBuild));
                    foreach (var warning in modBuild.Warnings)
                        AppendLog($"警告 [{definition.Id}]：{warning}");
                }
            }

            _validatedTarget = target;
            SaveSettings();

            AppendLog($"清单已生成：{manifestPath}");
            AppendLog($"文件 {_manifest.Files.Count} 个，ACR {_buildResult.AcrPackages.Count} 个包，releaseId={_manifest.ReleaseId}");
            if (_modulePreviews.Count > 0)
                AppendLog($"待同步可选包：{string.Join(", ", _modulePreviews.Select(static m => $"{m.Definition.Id}({m.Build.Manifest.Files.Count})"))}");
            foreach (var warning in _buildResult.Warnings)
                AppendLog("警告：" + warning);
            StatusText.Text = "清单校验通过";
            ProgressBar.Value = 100;
            return true;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已取消";
            AppendLog("校验已取消。");
            return false;
        }
        catch (Exception ex)
        {
            StatusText.Text = "校验失败";
            AppendLog("校验失败：" + ex.Message);
            MessageBox.Show(this, ex.Message, "校验失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private async Task<bool> RunValidateModulesCoreAsync(string target, CancellationToken cancellationToken)
    {
        try
        {
            _manifest = null;
            _plan = null;
            _modulePreviews.Clear();
            _validatedTarget = null;

            var selection = string.Equals(target, "modules-all", StringComparison.Ordinal) ? "all" : target;
            var moduleIds = ReleaseModuleCatalog.ParseSelection(selection);
            var includePdb = IncludePdbBox.IsChecked == true;
            var repoRoot = ToolPaths.DetectRepoRoot() ?? Environment.CurrentDirectory;
            var outputDir = Path.Combine(repoRoot, "Output", "Release");

            for (var i = 0; i < moduleIds.Count; i++)
            {
                var moduleId = moduleIds[i];
                var definition = ReleaseModuleCatalog.GetRequired(moduleId);
                var sourceDir = ToolPaths.DefaultModuleDirectory(definition.Id);
                var progress = new Progress<ReleaseBuildProgress>(value =>
                {
                    StatusText.Text = $"校验 {definition.Id} {value.Completed}/{value.Total}";
                    ProgressBar.Value = value.Total > 0 ? (double)value.Completed / value.Total * 100 : 0;
                });

                var build = await Task.Run(
                    () => ReleaseManifestBuilder.BuildModule(
                        new ReleaseModuleBuildOptions
                        {
                            ModuleId = definition.Id,
                            SourceDirectory = sourceDir,
                            ReleaseVersion = "0.0.0",
                            IncludePdb = includePdb,
                            DisplayKey = definition.DisplayKey,
                            DefaultSelected = definition.DefaultSelected,
                        },
                        progress,
                        cancellationToken),
                    cancellationToken);

                _modulePreviews.Add((definition, build));
                var manifestPath = Path.Combine(outputDir, $"ReleaseModuleManifest-{definition.Id}.json");
                ReleaseManifestJson.Write(manifestPath, build.Manifest);
                AppendLog($"[{definition.Id}] 来源：{sourceDir}");
                AppendLog($"[{definition.Id}] 清单：{manifestPath}（{build.Manifest.Files.Count} 个文件，releaseId={build.Manifest.ReleaseId}）");
                foreach (var warning in build.Warnings)
                    AppendLog($"警告 [{definition.Id}]：{warning}");
            }

            _validatedTarget = target;
            SaveSettings();
            StatusText.Text = "模块清单校验通过";
            ProgressBar.Value = 100;
            return true;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已取消";
            AppendLog("校验已取消。");
            return false;
        }
        catch (Exception ex)
        {
            StatusText.Text = "校验失败";
            AppendLog("校验失败：" + ex.Message);
            MessageBox.Show(this, ex.Message, "校验失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private ReleaseBuildOptions? BuildOptions()
    {
        var oss = OssDirectoryBox.Text.Trim();
        var acr = AcrDirectoryBox.Text.Trim();

        if (!Directory.Exists(oss))
        {
            MessageBox.Show(this, "OssRelease 目录不存在。请先运行 build-release.bat。", "目录无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (!Directory.Exists(acr))
        {
            MessageBox.Show(this, "ACR 目录不存在。请先运行 build-release.bat。", "目录无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        if (ResolveTargetVersion() is not { } version)
        {
            MessageBox.Show(this, $"版本文件无效：{_versionFilePath}", "版本无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var selected = SelectedPackageNames();
        var all = _packages.Count;
        if (all == 0)
        {
            MessageBox.Show(this, "没有可发布的 ACR 包。", "ACR 为空", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        return new ReleaseBuildOptions
        {
            OssDirectory = Path.GetFullPath(oss),
            AcrDirectory = Path.GetFullPath(acr),
            SelectedAcrPackages = selected.Count == all ? null : selected,
            IncludePdb = IncludePdbBox.IsChecked == true,
            ReleaseVersion = version.ToString(),
            VerifyOssHashes = true,
            ExcludeOptionalModules = true,
        };
    }

    private List<string> SelectedPackageNames()
        => _packages.Where(package => package.IsSelected).Select(package => package.FolderName).ToList();

    private static string LocalManifestPath(string ossDirectory)
    {
        var normalized = Path.GetFullPath(ossDirectory).TrimEnd(Path.DirectorySeparatorChar);
        var parent = Path.GetDirectoryName(normalized) ?? normalized;
        return Path.Combine(parent, "ReleaseManifest.json");
    }

    private async void Diff_Click(object sender, RoutedEventArgs e) => await DiffAsync();

    private async Task DiffAsync()
    {
        if (_busy)
            return;

        SetBusy(true);
        _cancellation = new CancellationTokenSource();
        try
        {
            var target = SelectedPublishTarget();
            var isStandalone = IsStandaloneModuleTarget(target);
            if (!string.Equals(_validatedTarget, target, StringComparison.Ordinal)
                || (isStandalone ? _modulePreviews.Count == 0 : _manifest is null))
            {
                if (!await RunValidateCoreAsync(_cancellation.Token))
                    return;
            }

            var publisher = CreatePublisher();
            if (publisher is null)
                return;

            if (isStandalone)
            {
                StatusText.Text = "读取云端索引...";
                string? indexErr = null;
                var index = await Task.Run(() => publisher.TryGetIndex(out indexErr), _cancellation.Token);
                if (index is null)
                    throw new InvalidOperationException(indexErr ?? "读取 versions.json 失败。");
                if (index.Versions.Count == 0)
                    throw new InvalidOperationException("云端 versions.json 尚无主程序版本，无法单独发布可选包。");

                var keepStale = KeepStaleBox.IsChecked == true;
                foreach (var (definition, build) in _modulePreviews)
                {
                    var decision = ReleaseModuleVersioning.ResolveNextVersion(index, definition.Id, build.Manifest.ReleaseId!);
                    if (decision.IsNoOp)
                    {
                        AppendLog($"[{definition.Id}] 内容未变化，保持云端版本 {decision.Version}（releaseId={build.Manifest.ReleaseId}）。");
                        continue;
                    }

                    var targetVer = decision.Version.ToString();
                    string? modErr = null;
                    var remoteMod = await Task.Run(() => publisher.TryGetRemoteModuleManifest(definition.Id, targetVer, out modErr), _cancellation.Token);
                    if (modErr is not null)
                        throw new InvalidOperationException(modErr);

                    var modManifest = WithModuleReleaseVersion(build.Manifest, targetVer);
                    var modPlan = ReleaseDiff.Compute(modManifest, remoteMod, new ReleaseDiffOptions { KeepStale = keepStale });
                    AppendLog(
                        $"[{definition.Id}] {decision.PreviousVersion ?? "(首次)"} → {targetVer}：" +
                        $"上传 {modPlan.Upload.Count} 个（{modPlan.UploadBytes / 1024.0 / 1024.0:F2} MB），" +
                        $"删除 {modPlan.Delete.Count} 个，跳过 {modPlan.Unchanged.Count} 个。");
                }

                StatusText.Text = "对比完成";
                ProgressBar.Value = 100;
                return;
            }

            if (_manifest is null)
                return;

            if (ResolveTargetVersion() is not { } version)
            {
                MessageBox.Show(this, $"版本文件无效：{_versionFilePath}", "版本无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StatusText.Text = "读取云端清单...";
            string? error = null;
            var remote = await Task.Run(() => publisher.TryGetRemoteManifest(version.ToString(), out error), _cancellation.Token);
            if (error is not null)
                throw new InvalidOperationException(error);

            _plan = ReleaseDiff.Compute(
                _manifest,
                remote,
                new ReleaseDiffOptions
                {
                    KeepStale = KeepStaleBox.IsChecked == true,
                    SelectedAcrPackages = SelectedPackageNames(),
                });

            AppendLog(_plan.FirstPublish
                ? "云端尚无清单：首次发布。"
                : $"云端清单：{remote?.Files.Count ?? 0} 个文件。");
            AppendLog($"上传 {_plan.Upload.Count} 个（{_plan.UploadBytes / 1024.0 / 1024.0:F2} MB），" +
                      $"删除 {_plan.Delete.Count} 个，跳过 {_plan.Unchanged.Count} 个。");

            if (_modulePreviews.Count > 0)
            {
                string? idxErr = null;
                var idx = await Task.Run(() => publisher.TryGetIndex(out idxErr), _cancellation.Token);
                if (idx is null)
                    throw new InvalidOperationException(idxErr ?? "读取 versions.json 失败。");

                foreach (var (definition, build) in _modulePreviews)
                {
                    var decision = ReleaseModuleVersioning.ResolveNextVersion(
                        idx,
                        definition.Id,
                        build.Manifest.ReleaseId!,
                        preferredInitialVersion: version.ToString());
                    if (decision.IsNoOp)
                    {
                        AppendLog($"[可选包 {definition.Id}] 未变化，保持 {decision.Version}。");
                    }
                    else
                    {
                        AppendLog($"[可选包 {definition.Id}] 将同步为 {decision.Version}（{build.Manifest.Files.Count} 个文件）。");
                    }
                }
            }

            StatusText.Text = "对比完成";
            ProgressBar.Value = 100;
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已取消";
        }
        catch (Exception ex)
        {
            StatusText.Text = "对比失败";
            AppendLog("对比失败：" + ex.Message);
            MessageBox.Show(this, ex.Message, "对比失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            SetBusy(false);
        }
    }

    private async void Publish_Click(object sender, RoutedEventArgs e) => await PublishAsync();

    private async Task PublishAsync()
    {
        if (_busy)
            return;

        SetBusy(true);
        _cancellation = new CancellationTokenSource();
        try
        {
            var target = SelectedPublishTarget();
            var isStandalone = IsStandaloneModuleTarget(target);
            if (!string.Equals(_validatedTarget, target, StringComparison.Ordinal)
                || (isStandalone ? _modulePreviews.Count == 0 : _manifest is null))
            {
                if (!await RunValidateCoreAsync(_cancellation.Token))
                    return;
            }

            var publisher = CreatePublisher();
            if (publisher is null)
                return;

            if (isStandalone)
            {
                await PublishStandaloneModulesAsync(publisher, _cancellation.Token);
                return;
            }

            if (_manifest is null)
                return;

            if (_versionFile is null || ResolveTargetVersion() is not { } version)
            {
                MessageBox.Show(this, $"版本文件无效：{_versionFilePath}", "版本无效", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var bump = SelectedBump();

            string? error = null;
            StatusText.Text = "读取版本索引...";
            var index = await Task.Run(() => publisher.TryGetIndex(out error), _cancellation.Token);
            if (index is null)
            {
                MessageBox.Show(this, error ?? "读取 versions.json 失败。", "读取版本索引失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var remote = await Task.Run(() => publisher.TryGetRemoteManifest(version.ToString(), out error), _cancellation.Token);
            if (error is not null)
            {
                MessageBox.Show(this, error, "读取云端清单失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var keepStale = KeepStaleBox.IsChecked == true;
            _plan = ReleaseDiff.Compute(
                _manifest,
                remote,
                new ReleaseDiffOptions
                {
                    KeepStale = keepStale,
                    SelectedAcrPackages = SelectedPackageNames(),
                });

            var oss = Path.GetFullPath(OssDirectoryBox.Text.Trim());
            var acr = Path.GetFullPath(AcrDirectoryBox.Text.Trim());
            var outputParent = Path.GetDirectoryName(oss.TrimEnd(Path.DirectorySeparatorChar))!;
            var moduleItems = new List<ModulePublishItem>();
            foreach (var (definition, modBuild) in _modulePreviews)
            {
                var decision = ReleaseModuleVersioning.ResolveNextVersion(
                    index,
                    definition.Id,
                    modBuild.Manifest.ReleaseId!,
                    preferredInitialVersion: version.ToString());
                if (decision.IsNoOp)
                {
                    AppendLog($"[可选包 {definition.Id}] 未变化，保持 {decision.Version}。");
                    continue;
                }

                var modVersion = decision.Version.ToString();
                var modManifest = WithModuleReleaseVersion(modBuild.Manifest, modVersion);
                var modManifestPath = Path.Combine(outputParent, $"ReleaseModuleManifest-{definition.Id}.json");
                ReleaseManifestJson.Write(modManifestPath, modManifest);

                string? modErr = null;
                var remoteMod = await Task.Run(() => publisher.TryGetRemoteModuleManifest(definition.Id, modVersion, out modErr), _cancellation.Token);
                if (modErr is not null)
                {
                    MessageBox.Show(this, modErr, "读取云端模块清单失败", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var modPlan = ReleaseDiff.Compute(modManifest, remoteMod, new ReleaseDiffOptions { KeepStale = keepStale });
                index.UpsertModule(definition.Id, CreateModuleIndexEntry(modManifest));
                moduleItems.Add(CreateModulePublishItem(definition, modVersion, modManifest, modManifestPath, modPlan, modBuild.SourceDirectory));
            }

            var entry = new ReleaseVersionEntry
            {
                Version = version.ToString(),
                ReleaseId = _manifest.ReleaseId ?? string.Empty,
                PublishedAtUtc = DateTimeOffset.UtcNow,
                FileCount = _manifest.Files.Count,
                TotalBytes = _manifest.Files.Sum(file => file.Size),
            };
            index.Upsert(entry);
            var expired = index.Trim(3);
            var expiredText = expired.Count == 0 ? "无" : string.Join(", ", expired.Select(item => item.Version));
            var moduleSummary = moduleItems.Count == 0
                ? "无变更可选包"
                : string.Join(", ", moduleItems.Select(static m => $"{m.ModuleId}@{m.Version}"));

            var confirm = MessageBox.Show(
                this,
                $"发布 {version} 到\n{publisher.IndexUrl}\n\n" +
                $"主程序上传 {_plan.Upload.Count} 个文件（{_plan.UploadBytes / 1024.0 / 1024.0:F2} MB），删除 {_plan.Delete.Count} 个旧文件。\n" +
                $"同步可选包：{moduleSummary}\n" +
                $"保留最近 3 个版本，本次删除过期版本：{expiredText}\n继续？",
                "确认发布",
                MessageBoxButton.OKCancel,
                MessageBoxImage.Question);
            if (confirm != MessageBoxResult.OK)
                return;

            var manifestPath = LocalManifestPath(oss);
            var progress = new Progress<ReleaseProgress>(value =>
            {
                StatusText.Text = value.Message;
                ProgressBar.IsIndeterminate = value.Fraction < 0;
                if (value.Fraction >= 0)
                    ProgressBar.Value = value.Fraction * 100;
            });

            await publisher.PublishAsync(
                _manifest,
                manifestPath,
                _plan.Upload,
                _plan.Delete,
                path => path.StartsWith("ACR/", StringComparison.Ordinal)
                    ? Path.Combine(acr, path[4..].Replace('/', Path.DirectorySeparatorChar))
                    : Path.Combine(oss, path.Replace('/', Path.DirectorySeparatorChar)),
                entry,
                index,
                expired,
                keepStale,
                progress,
                _cancellation.Token,
                moduleItems,
                keepModuleVersions: 3);

            var nextStored = _versionFile.ResolveNextStoredVersion(version, bump);
            ReleaseVersionFile.WriteVersion(_versionFilePath, nextStored, _versionFile.SchemaVersion);
            _versionFile = ReleaseVersionFile.Read(_versionFilePath);
            UpdateTargetUiState();

            SaveSettings();
            AppendLog($"发布成功：{publisher.IndexUrl}（{version}）；version.json -> {nextStored}");
            StatusText.Text = "发布成功";
            ProgressBar.IsIndeterminate = false;
            ProgressBar.Value = 100;
            try
            {
                Clipboard.SetText(publisher.IndexUrl);
            }
            catch
            {
                // 剪贴板被占用时忽略，URL 已写入日志。
            }

            MessageBox.Show(
                this,
                $"发布 {version} 成功，版本索引 URL 已复制到剪贴板：\n{publisher.IndexUrl}\n\n" +
                $"version.json 已更新为 {nextStored}，记得提交并推送。",
                "发布成功",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "已取消";
            AppendLog("发布已取消；manifest.json 未更新。");
        }
        catch (Exception ex)
        {
            StatusText.Text = "发布失败";
            AppendLog("发布失败：" + ex.Message);
            MessageBox.Show(this, ex.Message, "发布失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            _cancellation?.Dispose();
            _cancellation = null;
            ProgressBar.IsIndeterminate = false;
            SetBusy(false);
        }
    }

    private async Task PublishStandaloneModulesAsync(CosReleasePublisher publisher, CancellationToken cancellationToken)
    {
        string? error = null;
        StatusText.Text = "读取版本索引...";
        var index = await Task.Run(() => publisher.TryGetIndex(out error), cancellationToken);
        if (index is null)
        {
            MessageBox.Show(this, error ?? "读取 versions.json 失败。", "读取版本索引失败", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        if (index.Versions.Count == 0)
        {
            MessageBox.Show(this, "云端 versions.json 尚无主程序版本，无法单独发布可选包。", "无法发布模块", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var keepStale = KeepStaleBox.IsChecked == true;
        var repoRoot = ToolPaths.DetectRepoRoot() ?? Environment.CurrentDirectory;
        var outputDir = Path.Combine(repoRoot, "Output", "Release");
        var items = new List<ModulePublishItem>();
        var summaryLines = new List<string>();

        foreach (var (definition, build) in _modulePreviews)
        {
            var decision = ReleaseModuleVersioning.ResolveNextVersion(index, definition.Id, build.Manifest.ReleaseId!);
            if (decision.IsNoOp)
            {
                AppendLog($"[{definition.Id}] 内容未变化，保持 {decision.Version}（跳过）。");
                continue;
            }

            var modVersion = decision.Version.ToString();
            var modManifest = WithModuleReleaseVersion(build.Manifest, modVersion);
            var modManifestPath = Path.Combine(outputDir, $"ReleaseModuleManifest-{definition.Id}.json");
            ReleaseManifestJson.Write(modManifestPath, modManifest);

            string? modErr = null;
            var remoteMod = await Task.Run(() => publisher.TryGetRemoteModuleManifest(definition.Id, modVersion, out modErr), cancellationToken);
            if (modErr is not null)
            {
                MessageBox.Show(this, modErr, "读取云端模块清单失败", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var modPlan = ReleaseDiff.Compute(modManifest, remoteMod, new ReleaseDiffOptions { KeepStale = keepStale });
            index.UpsertModule(definition.Id, CreateModuleIndexEntry(modManifest));
            items.Add(CreateModulePublishItem(definition, modVersion, modManifest, modManifestPath, modPlan, build.SourceDirectory));
            summaryLines.Add($"- {definition.Id}：{decision.PreviousVersion ?? "(首次)"} → {modVersion}（上传 {modPlan.Upload.Count} 个，{modPlan.UploadBytes / 1024.0 / 1024.0:F2} MB）");
        }

        if (items.Count == 0)
        {
            StatusText.Text = "无变更";
            ProgressBar.Value = 100;
            MessageBox.Show(this, "所选可选包与云端内容完全一致，无需发布。", "无需发布", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var confirm = MessageBox.Show(
            this,
            $"单独发布可选包到\n{publisher.IndexUrl}\n\n" +
            string.Join(Environment.NewLine, summaryLines) +
            "\n\n不会改动 version.json 与主程序版本。继续？",
            "确认独立发布",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.OK)
            return;

        var progress = new Progress<ReleaseProgress>(value =>
        {
            StatusText.Text = value.Message;
            ProgressBar.IsIndeterminate = value.Fraction < 0;
            if (value.Fraction >= 0)
                ProgressBar.Value = value.Fraction * 100;
        });

        await publisher.PublishModulesAsync(items, index, keepVersions: 3, keepStale, progress, cancellationToken);
        SaveSettings();
        var publishedSummary = string.Join(", ", items.Select(static i => $"{i.ModuleId}@{i.Version}"));
        AppendLog($"独立模块发布成功：{publishedSummary}（version.json 未改动）");
        StatusText.Text = "独立模块发布成功";
        ProgressBar.IsIndeterminate = false;
        ProgressBar.Value = 100;

        MessageBox.Show(
            this,
            $"独立模块发布成功：\n{publishedSummary}\n\nversion.json 未改动，无需 git 提交。",
            "发布成功",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private static ReleaseManifest WithModuleReleaseVersion(ReleaseManifest source, string version) => new()
    {
        SchemaVersion = source.SchemaVersion,
        Version = source.Version,
        ContractVersion = source.ContractVersion,
        MinLoaderVersion = source.MinLoaderVersion,
        ReleaseVersion = version,
        ReleaseId = source.ReleaseId,
        RuntimeIgnoredPaths = source.RuntimeIgnoredPaths,
        OptionalModules = source.OptionalModules,
        Loader = source.Loader,
        Files = source.Files,
    };

    private static ReleaseModuleIndexEntry CreateModuleIndexEntry(ReleaseManifest manifest)
    {
        var moduleMeta = manifest.OptionalModules[0];
        return new ReleaseModuleIndexEntry
        {
            Version = manifest.ReleaseVersion ?? string.Empty,
            ReleaseId = manifest.ReleaseId ?? string.Empty,
            DisplayKey = moduleMeta.DisplayKey,
            DefaultSelected = moduleMeta.DefaultSelected,
            PublishedAtUtc = DateTimeOffset.UtcNow,
            FileCount = manifest.Files.Count,
            SizeBytes = manifest.Files.Sum(static f => f.Size),
        };
    }

    private static ModulePublishItem CreateModulePublishItem(
        ReleaseModuleDefinition definition,
        string version,
        ReleaseManifest manifest,
        string manifestPath,
        ReleasePlan plan,
        string sourceDirectory)
    {
        return new ModulePublishItem(
            definition.Id,
            version,
            manifest,
            manifestPath,
            plan.Upload,
            plan.Delete,
            path =>
            {
                var rel = path.StartsWith(definition.BundlePrefix, StringComparison.Ordinal)
                    ? path[definition.BundlePrefix.Length..]
                    : path;
                return Path.Combine(sourceDirectory, rel.Replace('/', Path.DirectorySeparatorChar));
            });
    }

    private CosReleasePublisher? CreatePublisher()
    {
        var bucket = BucketBox.Text.Trim();
        var region = RegionBox.Text.Trim();
        var prefix = PrefixBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(region))
        {
            MessageBox.Show(this, "Bucket 与 Region 不能为空。", "COS 配置无效", MessageBoxButton.OK, MessageBoxImage.Warning);
            return null;
        }

        var secretId = SecretIdBox.Password;
        var secretKey = SecretKeyBox.Password;
        if (string.IsNullOrWhiteSpace(secretId))
            secretId = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_ID") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(secretKey))
            secretKey = Environment.GetEnvironmentVariable("TENCENTCLOUD_SECRET_KEY") ?? string.Empty;

        if (string.IsNullOrWhiteSpace(secretId) || string.IsNullOrWhiteSpace(secretKey))
        {
            MessageBox.Show(
                this,
                "缺少 COS 凭据。请填写 SecretId/SecretKey，或设置环境变量 TENCENTCLOUD_SECRET_ID / TENCENTCLOUD_SECRET_KEY。",
                "缺少凭据",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return null;
        }

        return new CosReleasePublisher(bucket, region, prefix, secretId, secretKey);
    }

    private void SaveSettings()
    {
        _config.Source = OssDirectoryBox.Text.Trim();
        _config.Acr = AcrDirectoryBox.Text.Trim();
        _config.Bucket = BucketBox.Text.Trim();
        _config.Region = RegionBox.Text.Trim();
        _config.Prefix = PrefixBox.Text.Trim();
        _config.Packages = _packages.Where(package => package.IsSelected).Select(package => package.FolderName).ToList();
        _config.IncludePdb = IncludePdbBox.IsChecked == true;
        _config.KeepStale = KeepStaleBox.IsChecked == true;
        _config.SecretId = SecretIdBox.Password;
        _config.SecretKey = SecretKeyBox.Password;
        ToolConfigStore.Save(_config, _configPath);
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        if (PublishTargetBox is not null)
            PublishTargetBox.IsEnabled = !busy;
        if (BumpModeBox is not null)
            BumpModeBox.IsEnabled = !busy;
        VersionBox.IsEnabled = !busy;
        BucketBox.IsEnabled = !busy;
        RegionBox.IsEnabled = !busy;
        PrefixBox.IsEnabled = !busy;
        SecretIdBox.IsEnabled = !busy;
        SecretKeyBox.IsEnabled = !busy;
        IncludePdbBox.IsEnabled = !busy;
        KeepStaleBox.IsEnabled = !busy;
        ValidateButton.IsEnabled = !busy;
        DiffButton.IsEnabled = !busy;
        PublishButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        UpdateTargetUiState();
        if (!busy)
            ProgressBar.IsIndeterminate = false;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        _cancellation?.Cancel();
        StatusText.Text = "正在取消...";
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(FileLog.LogPath) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "无法打开日志", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AppendLog(string message)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        LogBox.ScrollToEnd();
        FileLog.Write(message);
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _cancellation?.Cancel();
        base.OnClosing(e);
    }
}
