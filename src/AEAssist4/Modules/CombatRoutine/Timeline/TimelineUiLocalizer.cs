namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴界面状态枚举、加载诊断与外部仓库错误文案的本地化映射工具。
/// 底层服务保留英文日志与错误原文以保证日志与测试契约稳定，界面绘制时按当前语言实时翻译。
/// </summary>
internal static class TimelineUiLocalizer
{
    /// <summary>本地化时间轴加载结果枚举。</summary>
    public static string LocalizeLoadOutcome(EncounterTimelineLoadOutcome outcome, Func<string, object?[], string> localize) => outcome switch
    {
        EncounterTimelineLoadOutcome.Loaded => localize("combat.timeline_outcome_loaded", []),
        EncounterTimelineLoadOutcome.InvalidJson => localize("combat.timeline_outcome_invalid_json", []),
        EncounterTimelineLoadOutcome.InvalidReference => localize("combat.timeline_outcome_invalid_reference", []),
        _ => localize("combat.timeline_outcome_none", []),
    };

    /// <summary>本地化时间轴脚本运行状态枚举。</summary>
    public static string LocalizeScriptState(TimelineScriptRuntimeState state, Func<string, object?[], string> localize) => state switch
    {
        TimelineScriptRuntimeState.Active => localize("combat.timeline_script_active", []),
        TimelineScriptRuntimeState.Tripped => localize("combat.timeline_script_tripped_badge", []),
        _ => localize("combat.timeline_script_none", []),
    };

    /// <summary>将时间轴加载/校验诊断原文映射为当前界面语言，未匹配已知模板时原样返回。</summary>
    public static string LocalizeTimelineDiagnostic(string? rawDiagnostic, Func<string, object?[], string> localize)
    {
        if (string.IsNullOrWhiteSpace(rawDiagnostic))
            return string.Empty;

        var text = rawDiagnostic.Trim();
        if (string.Equals(text, "Loaded.", StringComparison.Ordinal))
            return localize("combat.timeline_diag_loaded", []);

        if (string.Equals(text, "Schema error: top-level JSON must be an object.", StringComparison.Ordinal))
            return localize("combat.timeline_diag_schema_root_object", []);

        if (TryStripPrefix(text, "File read failed: ", out var detail))
            return localize("combat.timeline_diag_file_read_failed", [detail]);

        if (TryStripPrefix(text, "Schema error: ", out detail))
            return localize("combat.timeline_diag_schema_error", [detail]);

        if (TryStripPrefix(text, "Response error: ", out detail))
            return localize("combat.timeline_diag_response_error", [detail]);

        if (TryStripPrefix(text, "Response file read failed: ", out detail))
            return localize("combat.timeline_diag_response_read_failed", [detail]);

        if (TryStripPrefix(text, "Runtime rejected timeline: ", out detail))
            return localize("combat.timeline_diag_runtime_rejected", [detail]);

        if (TryExtractSingleQuoted(text, "Timeline watch references undeclared command '", "'.", out var name))
            return localize("combat.timeline_diag_undeclared_command", [name]);

        if (TryExtractSingleQuoted(text, "Timeline confirmation references undeclared action '", "'.", out name))
            return localize("combat.timeline_diag_undeclared_action", [name]);

        if (TryExtractSingleQuoted(text, "Timeline watch references undeclared mutation '", "'.", out name))
            return localize("combat.timeline_diag_undeclared_mutation", [name]);

        if (TryExtractSingleQuoted(text, "Timeline watch references undeclared hotkey '", "'.", out name))
            return localize("combat.timeline_diag_undeclared_hotkey", [name]);

        if (TryStripPrefix(text, "Encounter hash mismatch for '", out detail))
        {
            var endQuote = detail.IndexOf('\'');
            if (endQuote > 0)
            {
                var encounterId = detail[..endQuote];
                var rest = detail[(endQuote + 1)..].TrimStart(':', ' ');
                return localize("combat.timeline_diag_encounter_hash_mismatch", [encounterId, rest]);
            }
        }

        return text;
    }

    /// <summary>将外部时间轴仓库地址解析与探测/安装错误原文映射为当前界面语言，未匹配已知模板时原样返回。</summary>
    public static string LocalizeRepositoryError(string? rawError, Func<string, object?[], string> localize)
    {
        if (string.IsNullOrWhiteSpace(rawError))
            return string.Empty;

        var text = rawError.Trim();
        switch (text)
        {
            case "Repository URL cannot be empty.":
                return localize("combat.timeline_repo_err_empty_url", []);
            case "Invalid URL format.":
                return localize("combat.timeline_repo_err_invalid_url", []);
            case "Only HTTPS URLs are supported (HTTP is allowed only for localhost/127.0.0.1).":
                return localize("combat.timeline_repo_err_https_only", []);
            case "Expected GitHub repository URL: https://github.com/<owner>/<repo>[/tree/<branch>]":
                return localize("combat.timeline_repo_err_github_format", []);
            case "Expected Gitee repository URL: https://gitee.com/<owner>/<repo>[/tree/<branch>]":
                return localize("combat.timeline_repo_err_gitee_format", []);
            case "Repository URL is already configured.":
                return localize("combat.timeline_repo_err_duplicate_url", []);
            case "Failed to locate timeline-repo.json.":
                return localize("combat.timeline_repo_err_manifest_not_found", []);
            case "Direct timeline-repo.json URLs cannot be installed; use a GitHub or Gitee repository URL.":
                return localize("combat.timeline_repo_err_direct_install_unsupported", []);
            case "Failed to download timeline repository archive.":
                return localize("combat.timeline_repo_err_archive_download_failed", []);
            case "official baseline repository already exists":
                return localize("combat.timeline_repo_err_official_exists", []);
            case "directory exists without 'timeline-repo.json'":
                return localize("combat.timeline_repo_err_missing_manifest", []);
        }

        const string idPrefix = "repository id '";
        const string idMid = "' is already used by '";
        if (text.StartsWith(idPrefix, StringComparison.Ordinal) && text.EndsWith('\''))
        {
            var midIndex = text.IndexOf(idMid, idPrefix.Length, StringComparison.Ordinal);
            if (midIndex > idPrefix.Length)
            {
                var repoId = text[idPrefix.Length..midIndex];
                var conflict = text[(midIndex + idMid.Length)..^1];
                return localize("combat.timeline_repo_err_id_conflict", [repoId, conflict]);
            }
        }

        return text;
    }

    private static bool TryStripPrefix(string text, string prefix, out string remainder)
    {
        if (text.StartsWith(prefix, StringComparison.Ordinal))
        {
            remainder = text[prefix.Length..];
            return true;
        }

        remainder = string.Empty;
        return false;
    }

    private static bool TryExtractSingleQuoted(string text, string prefix, string suffix, out string value)
    {
        if (text.StartsWith(prefix, StringComparison.Ordinal)
            && text.EndsWith(suffix, StringComparison.Ordinal)
            && text.Length > prefix.Length + suffix.Length)
        {
            value = text[prefix.Length..^suffix.Length];
            return true;
        }

        value = string.Empty;
        return false;
    }
}
