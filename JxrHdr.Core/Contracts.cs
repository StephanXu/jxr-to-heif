namespace JxrHdr.Core;

/// <summary>Determines where converted HEIC files are written.</summary>
public enum OutputLocationMode
{
    AlongsideSource,
    ChosenFolder,
}

/// <summary>Determines how an existing destination file is handled.</summary>
public enum ExistingFilePolicy
{
    Skip,
    AutoRename,
    Overwrite,
}

/// <summary>State shown in the conversion preview.</summary>
public enum PlanItemState
{
    Ready,
    ExistingFile,
    Conflict,
    Invalid,
    Converted,
    Skipped,
    Failed,
}

public sealed record ConversionOptions
{
    public bool Recursive { get; init; } = true;

    public OutputLocationMode OutputMode { get; init; } = OutputLocationMode.AlongsideSource;

    public string? OutputDirectory { get; init; }

    public string Suffix { get; init; } = "_HDR10";

    public ExistingFilePolicy ExistingFilePolicy { get; init; } = ExistingFilePolicy.Skip;

    public int Quality { get; init; } = 95;

    /// <summary>Optional explicit directory that contains texconv/heif tools.</summary>
    public string? ToolDirectory { get; init; }
}

public sealed record ScanIssue(string Path, string Message);

public sealed record ScanResult(IReadOnlyList<string> Files, IReadOnlyList<ScanIssue> Issues)
{
    public int Count => Files.Count;
}

public sealed record ConversionPlanItem(
    Guid Id,
    string SourcePath,
    string OutputPath,
    bool IsSelectedByDefault,
    PlanItemState State,
    string StatusMessage)
{
    public string SourceFileName => Path.GetFileName(SourcePath);

    public string OutputFileName => Path.GetFileName(OutputPath);
}

public sealed record ConversionProgress(
    string SourcePath,
    string Stage,
    double Fraction);

public sealed record HdrMetadata(int Width, int Height, int MaxCllNits, int MaxFallNits);

public sealed record ConversionResult(
    string SourcePath,
    string OutputPath,
    PlanItemState State,
    string Message,
    TimeSpan Duration,
    HdrMetadata? Metadata = null)
{
    public bool Succeeded => State == PlanItemState.Converted;
}

public sealed record JobHistoryEntry(
    Guid Id,
    DateTimeOffset CompletedAt,
    IReadOnlyList<string> InputPaths,
    bool Recursive,
    OutputLocationMode OutputMode,
    string? OutputDirectory,
    string Suffix,
    ExistingFilePolicy ExistingFilePolicy,
    int Quality,
    int PlannedCount,
    int SucceededCount,
    int FailedCount);
