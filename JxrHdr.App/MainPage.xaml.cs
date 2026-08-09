using JxrHdr_App.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.Windows.Storage.Pickers;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace JxrHdr_App;

/// <summary>The single-purpose conversion workbench.</summary>
public sealed partial class MainPage : Page
{
    public MainPageViewModel ViewModel { get; } = new();

    public MainPage()
    {
        InitializeComponent();
    }

    public static Visibility BoolToVisibility(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility InvertBoolToVisibility(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility AlongsideOutputVisibility(int outputModeIndex) =>
        outputModeIndex == 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ChosenOutputVisibility(int outputModeIndex) =>
        outputModeIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

    public static bool Not(bool value) => !value;

    private async void Page_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Page_Loaded;
        await ViewModel.InitializeAsync();
    }

    private async void AddFiles_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(App.WindowId)
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        picker.FileTypeFilter.Add(".jxr");
        picker.FileTypeFilter.Add(".wdp");
        picker.FileTypeFilter.Add(".hdp");
        var files = await picker.PickMultipleFilesAsync();
        if (files.Count > 0)
        {
            await ViewModel.AddPathsAsync(files.Select(file => file.Path));
        }
    }

    private async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            await ViewModel.AddPathsAsync([folder.Path]);
        }
    }

    private async void ChooseOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = await PickFolderAsync();
        if (folder is not null)
        {
            ViewModel.OutputDirectory = folder.Path;
            ViewModel.RefreshOutputStrategy();
        }
    }

    private async Task<PickFolderResult?> PickFolderAsync()
    {
        var picker = new FolderPicker(App.WindowId)
        {
            SuggestedStartLocation = PickerLocationId.PicturesLibrary,
        };
        return await picker.PickSingleFolderAsync();
    }

    private void DropSurface_DragEnter(object sender, DragEventArgs e)
    {
        UpdateDragPresentation(e);
    }

    private void DropSurface_DragOver(object sender, DragEventArgs e)
    {
        UpdateDragPresentation(e);
    }

    private static void UpdateDragPresentation(DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = "添加并扫描 JXR 文件";
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsGlyphVisible = true;
        }
    }

    private async void DropSurface_Drop(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        await ViewModel.AddPathsAsync(items.Select(item => item.Path));
    }

    private async void IncludeSubfolders_Toggled(object sender, RoutedEventArgs e)
    {
        await ViewModel.RescanAsync();
    }

    private void OutputMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.RefreshOutputStrategy();
    }

    private void ExistingPolicy_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ViewModel.RebuildPreview();
    }

    private void Suffix_LostFocus(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshOutputStrategy();
    }

    private void OutputDirectory_LostFocus(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshOutputStrategy();
    }

    private void SelectAll_Click(object sender, RoutedEventArgs e)
    {
        var selectable = ViewModel.Rows.Where(row => row.IsSelectable).ToArray();
        var select = selectable.Any(row => !row.IsSelected);
        foreach (var row in selectable)
        {
            row.IsSelected = select;
        }
    }

    private async void HistoryEntry_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is HistoryEntryViewModel history)
        {
            HistoryFlyout.Hide();
            await ViewModel.ReuseHistoryAsync(history);
        }
    }

    private async void StartConversion_Click(object sender, RoutedEventArgs e)
    {
        await ViewModel.StartConversionAsync();
    }

    private void CancelConversion_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.CancelConversion();
    }

    private async void OpenOutputFile_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ConversionRowViewModel row)
        {
            await ViewModel.OpenOutputFileAsync(row);
        }
    }

    private async void OpenOutputFolder_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ConversionRowViewModel row)
        {
            await ViewModel.OpenOutputFolderAsync(row);
        }
    }
}
