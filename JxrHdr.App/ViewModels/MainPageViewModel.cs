using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using JxrHdr.Core;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage;
using Windows.System;

namespace JxrHdr_App.ViewModels;

public partial class MainPageViewModel : ObservableObject
{
    private readonly List<string> _inputRoots = [];
    private readonly List<string> _sourceFiles = [];
    private readonly HistoryStore _historyStore = new();
    private CancellationTokenSource? _conversionCancellation;
    private OutputStrategySnapshot? _lastPreviewOutputStrategy;

    public MainPageViewModel()
    {
        Rows.CollectionChanged += RowsOnCollectionChanged;
    }

    public ObservableCollection<ConversionRowViewModel> Rows { get; } = [];

    public ObservableCollection<HistoryEntryViewModel> HistoryItems { get; } = [];

    [ObservableProperty]
    public partial bool IncludeSubfolders { get; set; } = true;

    [ObservableProperty]
    public partial int OutputModeIndex { get; set; }

    [ObservableProperty]
    public partial string OutputDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Suffix { get; set; } = "_HDR10";

    [ObservableProperty]
    public partial int ExistingFilePolicyIndex { get; set; }

    [ObservableProperty]
    public partial double QualityValue { get; set; } = 95;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool IsInfoBarOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity InfoBarSeverity { get; set; } = InfoBarSeverity.Informational;

    [ObservableProperty]
    public partial string InfoBarTitle { get; set; } = "准备就绪";

    [ObservableProperty]
    public partial string InfoBarMessage { get; set; } = "拖入 JXR 文件或文件夹，先检查输出预览后再转换。";

    [ObservableProperty]
    public partial double ProgressValue { get; set; }

    [ObservableProperty]
    public partial string CurrentActivity { get; set; } = "等待文件";

    public bool HasRows => Rows.Count > 0;

    public bool HasHistory => HistoryItems.Count > 0;

    public bool CanStartConversion => !IsBusy && Rows.Any(row => row.IsSelected && row.State == PlanItemState.Ready);

    public bool CanCancel => IsBusy;

    public string ConvertButtonText => IsBusy
        ? "正在转换…"
        : $"转换 {Rows.Count(row => row.IsSelected && row.State == PlanItemState.Ready)} 个文件";

    public OutputLocationMode OutputMode => OutputModeIndex == 0
        ? OutputLocationMode.AlongsideSource
        : OutputLocationMode.ChosenFolder;

    public ExistingFilePolicy ExistingFilePolicy => ExistingFilePolicyIndex switch
    {
        1 => ExistingFilePolicy.AutoRename,
        2 => ExistingFilePolicy.Overwrite,
        _ => ExistingFilePolicy.Skip,
    };

    public int Quality => Math.Clamp((int)Math.Round(QualityValue, MidpointRounding.AwayFromZero), 0, 100);

    public async Task InitializeAsync()
    {
        try
        {
            await LoadHistoryAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowInfo(InfoBarSeverity.Warning, "无法读取最近任务", exception.Message);
        }
    }

    public async Task AddPathsAsync(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            try
            {
                var fullPath = Path.GetFullPath(path);
                if (!_inputRoots.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
                {
                    _inputRoots.Add(fullPath);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                ShowInfo(InfoBarSeverity.Warning, "忽略无效路径", path);
            }
        }

        await RescanAsync();
    }

    public async Task RescanAsync()
    {
        if (IsBusy || _inputRoots.Count == 0)
        {
            return;
        }

        IsBusy = true;
        CurrentActivity = "正在扫描 JPEG XR 文件…";
        try
        {
            var scan = await FileScanner.ScanAsync(_inputRoots, IncludeSubfolders);
            _sourceFiles.Clear();
            _sourceFiles.AddRange(scan.Files);
            RebuildPreview();

            if (scan.Issues.Count > 0)
            {
                ShowInfo(InfoBarSeverity.Warning, $"找到 {_sourceFiles.Count} 个文件", $"另有 {scan.Issues.Count} 个路径无法处理；可在重新拖入后再试。 ");
            }
            else
            {
                ShowInfo(InfoBarSeverity.Success, $"找到 {_sourceFiles.Count} 个 JPEG XR 文件", "请检查输出名称和冲突状态，然后开始转换。");
            }
        }
        catch (OperationCanceledException)
        {
            ShowInfo(InfoBarSeverity.Informational, "扫描已取消", "未修改当前清单。");
        }
        finally
        {
            IsBusy = false;
            CurrentActivity = "等待转换";
        }
    }

    public void RebuildPreview()
    {
        var outputStrategy = CaptureOutputStrategy();
        if (_sourceFiles.Count == 0)
        {
            Rows.Clear();
            CaptureOutputStrategySnapshot(outputStrategy);
            return;
        }

        // Keep deliberate checks on already-ready rows, but always derive output names
        // from the output controls rather than accepting per-row overrides.
        var selections = Rows
            .Where(row => row.State == PlanItemState.Ready)
            .ToDictionary(row => row.SourcePath, row => row.IsSelected, StringComparer.OrdinalIgnoreCase);
        var plan = ConversionPlanBuilder.Build(_sourceFiles, BuildOptions(), selectionOverrides: selections);

        Rows.Clear();
        foreach (var item in plan)
        {
            var row = new ConversionRowViewModel(item);
            row.PropertyChanged += RowOnPropertyChanged;
            Rows.Add(row);
        }

        CaptureOutputStrategySnapshot(outputStrategy);
        NotifyPreviewProperties();
    }

    /// <summary>Rebuilds the plan only when its effective output strategy changed.</summary>
    public void RefreshOutputStrategy()
    {
        var outputStrategy = CaptureOutputStrategy();
        if (_lastPreviewOutputStrategy is { } lastPreview && lastPreview == outputStrategy)
        {
            return;
        }

        RebuildPreview();
    }

    public void Clear()
    {
        if (IsBusy)
        {
            return;
        }

        _inputRoots.Clear();
        _sourceFiles.Clear();
        _lastPreviewOutputStrategy = null;
        Rows.Clear();
        ProgressValue = 0;
        CurrentActivity = "等待文件";
        ShowInfo(InfoBarSeverity.Informational, "已清空清单", "拖入新的 JXR 文件或文件夹开始新的任务。");
    }

    public async Task ReuseHistoryAsync(HistoryEntryViewModel history)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (IsBusy)
        {
            return;
        }

        var entry = history.Entry;
        IncludeSubfolders = entry.Recursive;
        OutputModeIndex = entry.OutputMode == OutputLocationMode.AlongsideSource ? 0 : 1;
        OutputDirectory = entry.OutputDirectory ?? string.Empty;
        Suffix = entry.Suffix;
        ExistingFilePolicyIndex = entry.ExistingFilePolicy switch
        {
            ExistingFilePolicy.AutoRename => 1,
            ExistingFilePolicy.Overwrite => 2,
            _ => 0,
        };
        QualityValue = entry.Quality;
        _inputRoots.Clear();
        _inputRoots.AddRange(entry.InputPaths);
        await RescanAsync();
    }

    public async Task StartConversionAsync()
    {
        if (!CanStartConversion)
        {
            return;
        }

        RebuildPreview();
        var selectedRows = Rows.Where(row => row.IsSelected && row.State == PlanItemState.Ready).ToArray();
        if (selectedRows.Length == 0)
        {
            return;
        }

        IsBusy = true;
        ProgressValue = 0;
        _conversionCancellation = new CancellationTokenSource();
        var options = BuildOptions();
        var results = new List<ConversionResult>(selectedRows.Length);
        try
        {
            var engine = new ConversionEngine(options.ToolDirectory);
            for (var index = 0; index < selectedRows.Length; index++)
            {
                var row = selectedRows[index];
                var currentIndex = index;
                var item = new ConversionPlanItem(
                    Guid.NewGuid(),
                    row.SourcePath,
                    row.OutputPath,
                    true,
                    row.State,
                    row.Status);
                var progress = new Progress<ConversionProgress>(value =>
                {
                    ProgressValue = ((currentIndex + value.Fraction) / selectedRows.Length) * 100;
                    CurrentActivity = $"{Path.GetFileName(value.SourcePath)} · {value.Stage}";
                });
                var result = await engine.ConvertAsync(item, options, progress, _conversionCancellation.Token);
                results.Add(result);
                row.SetResult(result);
            }

            await SaveHistoryAsync(options, results);
            var succeeded = results.Count(result => result.Succeeded);
            var failed = results.Count(result => result.State == PlanItemState.Failed);
            ShowInfo(
                failed == 0 ? InfoBarSeverity.Success : InfoBarSeverity.Warning,
                $"转换完成：{succeeded} 成功，{failed} 失败",
                failed == 0 ? "所有成功文件均已回读校验为 10-bit BT.2020 PQ HEIC。" : "请查看清单中的失败原因；成功文件已保留。 ");
        }
        catch (OperationCanceledException)
        {
            ShowInfo(InfoBarSeverity.Warning, "转换已取消", "已完成的文件会保留；正在处理的临时文件已清理。 ");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            ShowInfo(InfoBarSeverity.Error, "无法开始转换", exception.Message);
        }
        finally
        {
            _conversionCancellation.Dispose();
            _conversionCancellation = null;
            IsBusy = false;
            ProgressValue = 0;
            CurrentActivity = "等待文件";
            CaptureOutputStrategySnapshot();
            NotifyPreviewProperties();
        }
    }

    public void CancelConversion() => _conversionCancellation?.Cancel();

    public async Task OpenOutputFileAsync(ConversionRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!File.Exists(row.OutputPath))
        {
            ShowInfo(InfoBarSeverity.Warning, "输出文件已不可用", $"找不到 {row.OutputPath}");
            return;
        }

        try
        {
            var file = await StorageFile.GetFileFromPathAsync(row.OutputPath);
            if (!await Launcher.LaunchFileAsync(file))
            {
                ShowInfo(InfoBarSeverity.Warning, "无法打开输出文件", "Windows 没有找到可处理此 HEIC 文件的默认应用。");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowInfo(InfoBarSeverity.Error, "无法打开输出文件", exception.Message);
        }
    }

    public async Task OpenOutputFolderAsync(ConversionRowViewModel row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!Directory.Exists(row.OutputDirectory))
        {
            ShowInfo(InfoBarSeverity.Warning, "输出文件夹已不可用", $"找不到 {row.OutputDirectory}");
            return;
        }

        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(row.OutputDirectory);
            if (!await Launcher.LaunchFolderAsync(folder))
            {
                ShowInfo(InfoBarSeverity.Warning, "无法打开输出文件夹", "Windows 未能启动文件资源管理器。");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ShowInfo(InfoBarSeverity.Error, "无法打开输出文件夹", exception.Message);
        }
    }

    private ConversionOptions BuildOptions() => new()
    {
        Recursive = IncludeSubfolders,
        OutputMode = OutputMode,
        OutputDirectory = string.IsNullOrWhiteSpace(OutputDirectory) ? null : OutputDirectory,
        Suffix = Suffix,
        ExistingFilePolicy = ExistingFilePolicy,
        Quality = Quality,
    };

    private async Task SaveHistoryAsync(ConversionOptions options, IReadOnlyList<ConversionResult> results)
    {
        try
        {
            await _historyStore.AddAsync(new JobHistoryEntry(
                Guid.NewGuid(),
                DateTimeOffset.Now,
                _inputRoots.ToArray(),
                options.Recursive,
                options.OutputMode,
                options.OutputDirectory,
                options.Suffix,
                options.ExistingFilePolicy,
                options.Quality,
                Rows.Count,
                results.Count(result => result.Succeeded),
                results.Count(result => result.State == PlanItemState.Failed)));
            await LoadHistoryAsync();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            ShowInfo(InfoBarSeverity.Warning, "转换已完成，但历史未保存", exception.Message);
        }
    }

    private async Task LoadHistoryAsync()
    {
        var entries = await _historyStore.LoadAsync();
        HistoryItems.Clear();
        foreach (var entry in entries)
        {
            HistoryItems.Add(new HistoryEntryViewModel(entry));
        }

        OnPropertyChanged(nameof(HasHistory));
    }

    private void RowsOnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs eventArgs)
    {
        OnPropertyChanged(nameof(HasRows));
        NotifyPreviewProperties();
    }

    private void RowOnPropertyChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (eventArgs.PropertyName is nameof(ConversionRowViewModel.IsSelected) or nameof(ConversionRowViewModel.State))
        {
            NotifyPreviewProperties();
        }
    }

    private void NotifyPreviewProperties()
    {
        OnPropertyChanged(nameof(CanStartConversion));
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(ConvertButtonText));
    }

    private void ShowInfo(InfoBarSeverity severity, string title, string message)
    {
        InfoBarSeverity = severity;
        InfoBarTitle = title;
        InfoBarMessage = message;
        IsInfoBarOpen = true;
    }

    partial void OnIsBusyChanged(bool value) => NotifyPreviewProperties();

    private OutputStrategySnapshot CaptureOutputStrategy() => new(
        OutputMode,
        OutputMode == OutputLocationMode.ChosenFolder ? NormalizeDirectory(OutputDirectory) : string.Empty,
        OutputMode == OutputLocationMode.AlongsideSource ? Suffix : string.Empty);

    private void CaptureOutputStrategySnapshot(OutputStrategySnapshot? outputStrategy = null)
    {
        _lastPreviewOutputStrategy = outputStrategy ?? CaptureOutputStrategy();
    }

    private static string NormalizeDirectory(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
        {
            return string.Empty;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return directory;
        }
    }

    private readonly record struct OutputStrategySnapshot(
        OutputLocationMode Mode,
        string OutputDirectory,
        string Suffix);
}
