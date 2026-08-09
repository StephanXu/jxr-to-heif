using JxrHdr.Core;

namespace JxrHdr_App.ViewModels;

public sealed class HistoryEntryViewModel
{
    public HistoryEntryViewModel(JobHistoryEntry entry)
    {
        Entry = entry;
    }

    public JobHistoryEntry Entry { get; }

    public string Title => Entry.InputPaths.Count switch
    {
        0 => "已完成的转换任务",
        1 => Path.GetFileName(Entry.InputPaths[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
        _ => $"{Path.GetFileName(Entry.InputPaths[0].TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))} 等 {Entry.InputPaths.Count} 项",
    };

    public string Summary => $"{Entry.CompletedAt.LocalDateTime:g} · {Entry.PlannedCount} 个文件 · {OutputLabel}";

    public string OutputLabel => Entry.OutputMode == OutputLocationMode.AlongsideSource
        ? $"原目录 · {Entry.Suffix}"
        : $"{Entry.OutputDirectory}";
}
