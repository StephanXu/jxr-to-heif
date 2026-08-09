using CommunityToolkit.Mvvm.ComponentModel;
using JxrHdr.Core;

namespace JxrHdr_App.ViewModels;

public partial class ConversionRowViewModel : ObservableObject
{
    public ConversionRowViewModel(ConversionPlanItem item)
    {
        SourcePath = item.SourcePath;
        SourceFileName = Path.GetFileName(item.SourcePath);
        SourceDirectory = Path.GetDirectoryName(item.SourcePath) ?? string.Empty;
        UpdateFromPlan(item);
    }

    public string SourcePath { get; }

    public string SourceFileName { get; }

    public string SourceDirectory { get; }

    [ObservableProperty]
    public partial string OutputFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string OutputDirectory { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial PlanItemState State { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    public bool IsSelectable => State == PlanItemState.Ready;

    public bool CanOpenOutput => State == PlanItemState.Converted;

    public string OutputPath => string.IsNullOrEmpty(OutputDirectory)
        ? OutputFileName
        : Path.Combine(OutputDirectory, OutputFileName);

    public void UpdateFromPlan(ConversionPlanItem item)
    {
        OutputFileName = string.IsNullOrWhiteSpace(item.OutputPath) ? string.Empty : Path.GetFileName(item.OutputPath);
        OutputDirectory = string.IsNullOrWhiteSpace(item.OutputPath) ? string.Empty : Path.GetDirectoryName(item.OutputPath) ?? string.Empty;
        IsSelected = item.IsSelectedByDefault;
        State = item.State;
        Status = item.StatusMessage;
        OnPropertyChanged(nameof(IsSelectable));
        OnPropertyChanged(nameof(OutputPath));
    }

    public void SetResult(ConversionResult result)
    {
        OutputDirectory = Path.GetDirectoryName(result.OutputPath) ?? OutputDirectory;
        OutputFileName = Path.GetFileName(result.OutputPath);
        State = result.State;
        Status = result.Message;
        IsSelected = false;
        OnPropertyChanged(nameof(IsSelectable));
        OnPropertyChanged(nameof(OutputPath));
    }

    partial void OnOutputFileNameChanged(string value) => OnPropertyChanged(nameof(OutputPath));

    partial void OnOutputDirectoryChanged(string value) => OnPropertyChanged(nameof(OutputPath));

    partial void OnStateChanged(PlanItemState value)
    {
        OnPropertyChanged(nameof(IsSelectable));
        OnPropertyChanged(nameof(CanOpenOutput));
    }
}
