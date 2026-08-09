using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using JxrHdr.Core;

Console.OutputEncoding = Encoding.UTF8;
Console.Error.WriteLine("JXR HDR → HEIC · Windows native HDR conversion");
return await CliApplication.RunAsync(args);

internal static class CliApplication
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static async Task<int> RunAsync(string[] arguments)
    {
        if (!TryParse(arguments, out var parsed, out var error))
        {
            Console.Error.WriteLine(error);
            PrintUsage();
            return 2;
        }

        if (parsed.ShowHelp)
        {
            PrintUsage();
            return 0;
        }

        var scan = await FileScanner.ScanAsync(parsed.InputPaths, parsed.Options.Recursive);
        foreach (var issue in scan.Issues)
        {
            Console.Error.WriteLine($"警告：{issue.Path}：{issue.Message}");
        }

        var plan = ConversionPlanBuilder.Build(scan.Files, parsed.Options);
        if (parsed.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(plan, JsonOptions));
        }
        else
        {
            PrintPlan(plan);
        }

        var selected = plan.Where(item => item.IsSelectedByDefault).ToArray();
        if (parsed.DryRun)
        {
            return plan.Any(item => item.State is PlanItemState.Invalid or PlanItemState.Conflict) ? 1 : 0;
        }

        if (selected.Length == 0)
        {
            Console.Error.WriteLine(scan.Count == 0 ? "没有找到可转换的 JPEG XR 文件。" : "没有可执行的项目；请处理冲突或已有文件。");
            return 3;
        }

        ConversionEngine engine;
        try
        {
            engine = new ConversionEngine(parsed.Options.ToolDirectory);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(exception.Message);
            return 3;
        }

        var results = new List<ConversionResult>(selected.Length);
        for (var index = 0; index < selected.Length; index++)
        {
            var item = selected[index];
            Console.Error.WriteLine($"[{index + 1}/{selected.Length}] {Path.GetFileName(item.SourcePath)}");
            var progress = new Progress<ConversionProgress>(value =>
            {
                if (value.Fraction is 0.05 or 0.28 or 0.55 or 0.88)
                {
                    Console.Error.WriteLine($"  {value.Stage}");
                }
            });
            var result = await engine.ConvertAsync(item, parsed.Options, progress);
            results.Add(result);
            Console.Error.WriteLine($"  {result.State}: {result.Message}");
        }

        if (parsed.Json)
        {
            Console.WriteLine(JsonSerializer.Serialize(results, JsonOptions));
        }

        if (!parsed.NoHistory)
        {
            try
            {
                await new HistoryStore().AddAsync(new JobHistoryEntry(
                    Guid.NewGuid(),
                    DateTimeOffset.Now,
                    parsed.InputPaths,
                    parsed.Options.Recursive,
                    parsed.Options.OutputMode,
                    parsed.Options.OutputDirectory,
                    parsed.Options.Suffix,
                    parsed.Options.ExistingFilePolicy,
                    parsed.Options.Quality,
                    plan.Count,
                    results.Count(result => result.Succeeded),
                    results.Count(result => result.State == PlanItemState.Failed)));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                Console.Error.WriteLine($"警告：无法保存历史记录：{exception.Message}");
            }
        }

        Console.Error.WriteLine($"完成：{results.Count(result => result.Succeeded)} 成功，{results.Count(result => result.State == PlanItemState.Skipped)} 跳过，{results.Count(result => result.State == PlanItemState.Failed)} 失败。");
        return results.Any(result => result.State == PlanItemState.Failed) ? 1 : 0;
    }

    private static bool TryParse(string[] arguments, out ParsedArguments parsed, out string error)
    {
        var inputs = new List<string>();
        var recursive = false;
        string? outputDirectory = null;
        string? suffix = null;
        var quality = 95;
        var policy = ExistingFilePolicy.Skip;
        var dryRun = false;
        var json = false;
        var noHistory = false;
        var showHelp = false;
        string? toolDirectory = null;
        error = string.Empty;

        for (var index = 0; index < arguments.Length; index++)
        {
            var argument = arguments[index];
            switch (argument)
            {
                case "-h":
                case "--help":
                    showHelp = true;
                    break;
                case "-r":
                case "--recursive":
                    recursive = true;
                    break;
                case "-o":
                case "--output":
                    if (!TryTakeValue(arguments, ref index, out outputDirectory, out error)) return Fail(out parsed);
                    break;
                case "--suffix":
                    if (!TryTakeValue(arguments, ref index, out suffix, out error)) return Fail(out parsed);
                    break;
                case "-q":
                case "--quality":
                    if (!TryTakeValue(arguments, ref index, out var qualityText, out error) ||
                        !int.TryParse(qualityText, out quality) || quality is < 0 or > 100)
                    {
                        error = "--quality 必须是 0 到 100 的整数。";
                        return Fail(out parsed);
                    }
                    break;
                case "--overwrite":
                    policy = ExistingFilePolicy.Overwrite;
                    break;
                case "--auto-rename":
                    policy = ExistingFilePolicy.AutoRename;
                    break;
                case "--dry-run":
                    dryRun = true;
                    break;
                case "--json":
                    json = true;
                    break;
                case "--no-history":
                    noHistory = true;
                    break;
                case "--tool-dir":
                    if (!TryTakeValue(arguments, ref index, out toolDirectory, out error)) return Fail(out parsed);
                    break;
                case var _ when argument.StartsWith("-", StringComparison.Ordinal):
                    error = $"未知选项：{argument}";
                    return Fail(out parsed);
                default:
                    inputs.Add(argument);
                    break;
            }
        }

        if (!showHelp && inputs.Count == 0)
        {
            error = "至少提供一个 JXR 文件或文件夹。";
            return Fail(out parsed);
        }

        parsed = new ParsedArguments(
            inputs,
            new ConversionOptions
            {
                Recursive = recursive,
                OutputMode = outputDirectory is null ? OutputLocationMode.AlongsideSource : OutputLocationMode.ChosenFolder,
                OutputDirectory = outputDirectory,
                Suffix = suffix ?? (outputDirectory is null ? "_HDR10" : string.Empty),
                ExistingFilePolicy = policy,
                Quality = quality,
                ToolDirectory = toolDirectory,
            },
            dryRun,
            json,
            noHistory,
            showHelp);
        return true;

        static bool Fail(out ParsedArguments result)
        {
            result = default!;
            return false;
        }
    }

    private static bool TryTakeValue(string[] arguments, ref int index, out string value, out string error)
    {
        if (index + 1 >= arguments.Length || arguments[index + 1].StartsWith("-", StringComparison.Ordinal))
        {
            value = string.Empty;
            error = $"选项 {arguments[index]} 缺少值。";
            return false;
        }

        value = arguments[++index];
        error = string.Empty;
        return true;
    }

    private static void PrintPlan(IReadOnlyList<ConversionPlanItem> plan)
    {
        Console.WriteLine($"发现 {plan.Count} 个文件：");
        foreach (var item in plan)
        {
            var mark = item.IsSelectedByDefault ? "✓" : "·";
            Console.WriteLine($"{mark} [{item.State}]\n  {item.SourcePath}\n  → {item.OutputPath}\n  {item.StatusMessage}");
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
用法：
  jxrhdr <文件或文件夹> [更多文件或文件夹] [选项]

选项：
  -r, --recursive          扫描输入文件夹的子文件夹
  -o, --output <文件夹>    输出到指定文件夹（默认与源文件同目录）
      --suffix <文本>       同目录输出时附加的文件名后缀（默认 _HDR10）
  -q, --quality <0-100>    HEVC 质量（默认 95）
      --overwrite           覆盖已有输出
      --auto-rename         重名时自动添加 (2)、(3)…
      --dry-run             只显示 PowerRename 风格的输出预览，不转换
      --json                将预览或结果输出为 JSON
      --no-history          不保存本次任务到最近记录
      --tool-dir <文件夹>   显式指定工具目录（默认自动使用 tools\\x64）
  -h, --help               显示帮助

示例：
  jxrhdr "C:\\Pictures\\HDR" -r --dry-run
  jxrhdr "C:\\Pictures\\HDR" -r -o "D:\\HEIC" --auto-rename
""");
    }

    private sealed record ParsedArguments(
        IReadOnlyList<string> InputPaths,
        ConversionOptions Options,
        bool DryRun,
        bool Json,
        bool NoHistory,
        bool ShowHelp);
}
