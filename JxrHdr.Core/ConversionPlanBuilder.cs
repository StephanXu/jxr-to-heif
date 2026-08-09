namespace JxrHdr.Core;

/// <summary>Creates the editable PowerRename-style output preview.</summary>
public static class ConversionPlanBuilder
{
    public static IReadOnlyList<ConversionPlanItem> Build(
        IEnumerable<string> sourceFiles,
        ConversionOptions options,
        IReadOnlyDictionary<string, string>? outputFileNameOverrides = null,
        IReadOnlyDictionary<string, bool>? selectionOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(sourceFiles);
        ArgumentNullException.ThrowIfNull(options);

        var sources = sourceFiles
            .Where(FileScanner.IsSupported)
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var chosenOutputRoot = ResolveChosenOutputRoot(options);
        var usedOutputPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var draft = new List<Draft>(sources.Length);

        foreach (var source in sources)
        {
            var selected = selectionOverrides?.TryGetValue(source, out var overrideSelected) == true
                ? overrideSelected
                : true;

            var outputRoot = options.OutputMode == OutputLocationMode.AlongsideSource
                ? Path.GetDirectoryName(source)
                : chosenOutputRoot;

            if (string.IsNullOrEmpty(outputRoot))
            {
                draft.Add(new Draft(source, string.Empty, selected, PlanItemState.Invalid, "请先选择输出文件夹。"));
                continue;
            }

            var fileName = outputFileNameOverrides?.TryGetValue(source, out var overrideName) == true
                ? overrideName
                : DefaultOutputFileName(source, options);

            if (!TryValidateOutputFileName(fileName, out var fileNameError))
            {
                draft.Add(new Draft(source, string.Empty, false, PlanItemState.Invalid, fileNameError));
                continue;
            }

            var output = Path.Combine(outputRoot, fileName);
            if (options.ExistingFilePolicy == ExistingFilePolicy.AutoRename)
            {
                output = FindAvailablePath(output, usedOutputPaths);
            }

            usedOutputPaths.Add(output);
            draft.Add(new Draft(source, output, selected, PlanItemState.Ready, "待转换"));
        }

        var duplicateOutputs = draft
            .Where(item => !string.IsNullOrEmpty(item.OutputPath))
            .GroupBy(item => item.OutputPath, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .SelectMany(group => group)
            .ToHashSet();

        return draft.Select(item =>
        {
            if (duplicateOutputs.Contains(item))
            {
                return ToPlanItem(item with
                {
                    Selected = false,
                    State = PlanItemState.Conflict,
                    Status = "输出名称与清单中的其他文件重复。",
                });
            }

            if (item.State != PlanItemState.Ready || !File.Exists(item.OutputPath))
            {
                return ToPlanItem(item);
            }

            return options.ExistingFilePolicy switch
            {
                ExistingFilePolicy.Skip => ToPlanItem(item with
                {
                    Selected = false,
                    State = PlanItemState.ExistingFile,
                    Status = "目标文件已存在，将跳过。",
                }),
                ExistingFilePolicy.Overwrite => ToPlanItem(item with { Status = "目标文件已存在，将覆盖。" }),
                _ => ToPlanItem(item),
            };
        }).ToArray();
    }

    public static string DefaultOutputFileName(string sourcePath, ConversionOptions options)
    {
        var suffix = options.OutputMode == OutputLocationMode.AlongsideSource ? options.Suffix : string.Empty;
        return $"{Path.GetFileNameWithoutExtension(sourcePath)}{suffix}.heic";
    }

    public static bool TryValidateOutputFileName(string? fileName, out string error)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            error = "输出文件名不能为空。";
            return false;
        }

        if (!string.Equals(fileName, Path.GetFileName(fileName), StringComparison.Ordinal))
        {
            error = "输出文件名不能包含文件夹路径。";
            return false;
        }

        if (fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "输出文件名包含 Windows 不支持的字符。";
            return false;
        }

        if (!string.Equals(Path.GetExtension(fileName), ".heic", StringComparison.OrdinalIgnoreCase))
        {
            error = "输出扩展名必须是 .heic。";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static string? ResolveChosenOutputRoot(ConversionOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.OutputDirectory))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(options.OutputDirectory);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static string FindAvailablePath(string candidate, ISet<string> usedPaths)
    {
        if (!File.Exists(candidate) && !usedPaths.Contains(candidate))
        {
            return candidate;
        }

        var directory = Path.GetDirectoryName(candidate)!;
        var name = Path.GetFileNameWithoutExtension(candidate);
        var extension = Path.GetExtension(candidate);
        for (var index = 2; ; index++)
        {
            var renamed = Path.Combine(directory, $"{name} ({index}){extension}");
            if (!File.Exists(renamed) && !usedPaths.Contains(renamed))
            {
                return renamed;
            }
        }
    }

    private static ConversionPlanItem ToPlanItem(Draft draft) => new(
        Guid.NewGuid(),
        draft.SourcePath,
        draft.OutputPath,
        draft.Selected,
        draft.State,
        draft.Status);

    private sealed record Draft(
        string SourcePath,
        string OutputPath,
        bool Selected,
        PlanItemState State,
        string Status);
}
