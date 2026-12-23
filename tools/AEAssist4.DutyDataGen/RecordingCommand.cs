using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using AEAssist4.DutyFlow;

namespace AEAssist4.DutyDataGen;

/// <summary>把原始录制文件转换为 DutyFlow 流程草稿的离线命令。</summary>
internal static class RecordingCommand
{
    internal static void PrintUsage()
    {
        Console.WriteLine("  generate-from-recording --recording <file.recording.json> --out <file.flow.json> [--report <report.json>] [--entry-mode trust|dutysupport|dutyfinder] [--route-step YALMS] [--clear-radius YALMS] [--max-segment YALMS]");
        Console.WriteLine("    --clear-radius sets ClearRadiusYalms on generated route anchors (default 18, same as the recorder).");
        Console.WriteLine("    --max-segment splits long routes so adjacent route anchors are at most YALMS apart horizontally (default 80).");
        Console.WriteLine("    Writes output even on validation errors (exit 1). Warnings alone return 0. Invalid arguments or input return 2.");
    }

    internal static int Run(string[] args)
    {
        try
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 1; i < args.Length; i += 2)
            {
                var key = args[i].ToLowerInvariant();
                if (key is not ("--recording" or "--out" or "--report" or "--entry-mode" or "--route-step" or "--clear-radius" or "--max-segment") ||
                    i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal) ||
                    !values.TryAdd(key, args[i + 1]))
                    throw new ArgumentException($"Unknown, repeated or incomplete option: {key}");
            }

            if (!values.TryGetValue("--recording", out var source) || !values.TryGetValue("--out", out var output))
                throw new ArgumentException("Both --recording and --out are required.");
            values.TryGetValue("--report", out var report);
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(source) };
            if (!paths.Add(Path.GetFullPath(output)) || (report != null && !paths.Add(Path.GetFullPath(report))))
                throw new ArgumentException("Recording, flow and report must use distinct paths.");

            var options = new DutyFlowRecordingImportOptions();
            if (values.TryGetValue("--entry-mode", out var mode))
                options.EntryMode = mode.ToLowerInvariant() switch
                {
                    "trust" => DutyEntryMode.Trust,
                    "dutysupport" => DutyEntryMode.DutySupport,
                    "dutyfinder" => DutyEntryMode.DutyFinder,
                    _ => throw new ArgumentException($"Unknown entry mode: {mode}")
                };
            if (values.TryGetValue("--route-step", out var step))
                options.RouteStepYalms = ParsePositive(step, "--route-step");
            if (values.TryGetValue("--clear-radius", out var radius))
                options.RouteClearRadiusYalms = ParsePositive(radius, "--clear-radius");
            if (values.TryGetValue("--max-segment", out var segment))
                options.MaxRouteSegmentYalms = ParsePositive(segment, "--max-segment");

            var result = new DutyFlowRecordingImporter().Import(File.ReadAllText(source), options);
            var context = DutyFlowJsonContext.Default;
            var flowJson = JsonSerializer.Serialize(result.Document, context.DutyFlowDocument);
            var reportJson = JsonSerializer.Serialize(result.Report, context.DutyFlowRecordingImportReport);
            Write(output, flowJson);
            if (report != null)
                Write(report, reportJson);
            Console.WriteLine(reportJson);
            return result.Report.Validation.IsValid ? 0 : 1;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException
                                   or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            Console.Error.WriteLine(ex.Message);
            PrintUsage();
            return 2;
        }
    }

    private static float ParsePositive(string text, string option)
    {
        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !float.IsFinite(value) || value <= 0)
            throw new ArgumentException($"Expected a finite positive number for {option}.");
        return value;
    }

    private static void Write(string path, string json)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, json);
    }
}
