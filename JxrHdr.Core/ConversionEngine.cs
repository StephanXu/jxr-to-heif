using System.Diagnostics;
using System.Text.RegularExpressions;

namespace JxrHdr.Core;

/// <summary>
/// Executes the verified Windows-native chain:
/// JXR (FP16 scRGB) → PQ R16 DDS → TIFF → HEVC Main10 HEIC.
/// </summary>
public sealed class ConversionEngine
{
    private static readonly Regex ImageSizePattern = new(@"image:\s*(?<width>\d+)x(?<height>\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private readonly ToolBundle _tools;

    public ConversionEngine(string? toolDirectory = null)
        : this(ToolBundle.Resolve(toolDirectory))
    {
    }

    public ConversionEngine(ToolBundle tools)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
    }

    public async Task<ConversionResult> ConvertAsync(
        ConversionPlanItem item,
        ConversionOptions options,
        IProgress<ConversionProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        var stopwatch = Stopwatch.StartNew();

        if (!File.Exists(item.SourcePath))
        {
            return new ConversionResult(item.SourcePath, item.OutputPath, PlanItemState.Failed, "源文件不存在。", stopwatch.Elapsed);
        }

        if (item.State is PlanItemState.Invalid or PlanItemState.Conflict)
        {
            return new ConversionResult(item.SourcePath, item.OutputPath, PlanItemState.Failed, item.StatusMessage, stopwatch.Elapsed);
        }

        if (!ConversionPlanBuilder.TryValidateOutputFileName(Path.GetFileName(item.OutputPath), out var nameError))
        {
            return new ConversionResult(item.SourcePath, item.OutputPath, PlanItemState.Failed, nameError, stopwatch.Elapsed);
        }

        var outputPath = Path.GetFullPath(item.OutputPath);
        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (string.IsNullOrEmpty(outputDirectory))
        {
            return new ConversionResult(item.SourcePath, item.OutputPath, PlanItemState.Failed, "输出目录无效。", stopwatch.Elapsed);
        }

        if (File.Exists(outputPath))
        {
            if (options.ExistingFilePolicy == ExistingFilePolicy.Skip)
            {
                return new ConversionResult(item.SourcePath, outputPath, PlanItemState.Skipped, "目标文件已存在，已跳过。", stopwatch.Elapsed);
            }

            if (options.ExistingFilePolicy == ExistingFilePolicy.AutoRename)
            {
                outputPath = FindAvailableOutputPath(outputPath);
            }
        }

        Directory.CreateDirectory(outputDirectory);
        var workDirectory = Path.Combine(outputDirectory, $".jxrhdr-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDirectory);
        TryHideDirectory(workDirectory);

        try
        {
            progress?.Report(new ConversionProgress(item.SourcePath, "正在从 JXR 生成无损 PQ 中间文件…", 0.05));
            await ProcessRunner.RunAsync(
                _tools.TexconvPath,
                new[]
                {
                    "-nologo", "-y",
                    "--rotate-color", "709toHDR10",
                    "-nits", "80",
                    "-m", "1",
                    "-f", "R16G16B16A16_UNORM",
                    "-ft", "dds",
                    "-o", workDirectory,
                    "--",
                    item.SourcePath,
                },
                workDirectory,
                cancellationToken).ConfigureAwait(false);

            var intermediateBaseName = Path.GetFileNameWithoutExtension(item.SourcePath);
            var ddsPath = Path.Combine(workDirectory, $"{intermediateBaseName}.dds");
            if (!File.Exists(ddsPath))
            {
                throw new InvalidDataException("texconv 未生成预期的 DDS 中间文件。\n");
            }

            progress?.Report(new ConversionProgress(item.SourcePath, "正在计算此图的 HDR 亮度标记…", 0.28));
            var metadata = await DdsHdrAnalyzer.AnalyzeAsync(ddsPath, cancellationToken).ConfigureAwait(false);

            progress?.Report(new ConversionProgress(item.SourcePath, "正在准备 16 位编码输入…", 0.42));
            await ProcessRunner.RunAsync(
                _tools.TexconvPath,
                new[]
                {
                    "-nologo", "-y",
                    "-f", "R16G16B16A16_UNORM",
                    "-ft", "tif",
                    "-o", workDirectory,
                    "--",
                    ddsPath,
                },
                workDirectory,
                cancellationToken).ConfigureAwait(false);

            var tiffPath = Path.Combine(workDirectory, $"{intermediateBaseName}.tif");
            if (!File.Exists(tiffPath))
            {
                throw new InvalidDataException("texconv 未生成预期的 TIFF 编码输入。\n");
            }

            var encodedPath = Path.Combine(workDirectory, "encoded.heic");
            progress?.Report(new ConversionProgress(item.SourcePath, "正在以 HEVC Main10 编码 HDR HEIC…", 0.55));
            await ProcessRunner.RunAsync(
                _tools.HeifEncoderPath,
                new[]
                {
                    "-q", options.Quality.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "-b", "10",
                    "-C", "average",
                    "--no-alpha",
                    "--matrix_coefficients", "9",
                    "--colour_primaries", "9",
                    "--transfer_characteristic", "16",
                    "--full_range_flag", "0",
                    "--clli", $"{metadata.MaxCllNits},{metadata.MaxFallNits}",
                    "-o", encodedPath,
                    tiffPath,
                },
                workDirectory,
                cancellationToken).ConfigureAwait(false);

            if (!File.Exists(encodedPath))
            {
                throw new InvalidDataException("heif-enc 未生成输出文件。\n");
            }

            progress?.Report(new ConversionProgress(item.SourcePath, "正在回读校验 HDR 标记…", 0.88));
            await VerifyOutputAsync(encodedPath, metadata, workDirectory, cancellationToken).ConfigureAwait(false);

            progress?.Report(new ConversionProgress(item.SourcePath, "正在完成写入…", 0.96));
            File.Move(encodedPath, outputPath, overwrite: options.ExistingFilePolicy == ExistingFilePolicy.Overwrite);

            progress?.Report(new ConversionProgress(item.SourcePath, "已完成", 1));
            return new ConversionResult(item.SourcePath, outputPath, PlanItemState.Converted, "已转换并回读校验 HDR 标记。", stopwatch.Elapsed, metadata);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ExternalToolException)
        {
            return new ConversionResult(item.SourcePath, outputPath, PlanItemState.Failed, exception.Message.Trim(), stopwatch.Elapsed);
        }
        finally
        {
            TryDeleteWorkDirectory(workDirectory, outputDirectory);
        }
    }

    private async Task VerifyOutputAsync(string encodedPath, HdrMetadata expected, string workingDirectory, CancellationToken cancellationToken)
    {
        var result = await ProcessRunner.RunAsync(
            _tools.HeifInfoPath,
            new[] { encodedPath },
            workingDirectory,
            cancellationToken).ConfigureAwait(false);
        var info = result.CombinedOutput;
        var sizeMatch = ImageSizePattern.Match(info);
        if (!sizeMatch.Success ||
            !int.TryParse(sizeMatch.Groups["width"].Value, out var width) ||
            !int.TryParse(sizeMatch.Groups["height"].Value, out var height) ||
            width != expected.Width ||
            height != expected.Height ||
            !info.Contains("bit depth: 10", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains("colour primaries: 9", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains("transfer characteristics: 16", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains("matrix coefficients: 9", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains("full range flag: 0", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains($"MaxCLL={expected.MaxCllNits}", StringComparison.OrdinalIgnoreCase) ||
            !info.Contains($"MaxFALL={expected.MaxFallNits}", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"输出回读校验未通过。\n{info}");
        }
    }

    private static string FindAvailableOutputPath(string candidate)
    {
        var directory = Path.GetDirectoryName(candidate)!;
        var name = Path.GetFileNameWithoutExtension(candidate);
        var extension = Path.GetExtension(candidate);
        for (var index = 2; ; index++)
        {
            var renamed = Path.Combine(directory, $"{name} ({index}){extension}");
            if (!File.Exists(renamed))
            {
                return renamed;
            }
        }
    }

    private static void TryHideDirectory(string directory)
    {
        try
        {
            File.SetAttributes(directory, File.GetAttributes(directory) | FileAttributes.Hidden);
        }
        catch (IOException)
        {
            // Hiding is cosmetic; conversion must still be able to proceed.
        }
        catch (UnauthorizedAccessException)
        {
            // Hiding is cosmetic; conversion must still be able to proceed.
        }
    }

    private static void TryDeleteWorkDirectory(string workDirectory, string outputDirectory)
    {
        try
        {
            var fullOutputDirectory = Path.GetFullPath(outputDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var fullWorkDirectory = Path.GetFullPath(workDirectory);
            if (fullWorkDirectory.StartsWith(fullOutputDirectory, StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(fullWorkDirectory).StartsWith(".jxrhdr-", StringComparison.OrdinalIgnoreCase) &&
                Directory.Exists(fullWorkDirectory))
            {
                File.SetAttributes(fullWorkDirectory, FileAttributes.Normal);
                Directory.Delete(fullWorkDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Preserve a failed temporary directory for manual diagnosis rather than hiding a problem.
        }
        catch (UnauthorizedAccessException)
        {
            // Preserve a failed temporary directory for manual diagnosis rather than hiding a problem.
        }
    }
}
