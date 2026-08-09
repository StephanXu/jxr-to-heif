using System.Buffers.Binary;
using System.Text;
using JxrHdr.Core;

namespace JxrHdr.Tests;

public sealed class FileScannerTests
{
    [Fact]
    public void Scan_RespectsRecursiveSettingAndSupportedExtensions()
    {
        using var temporary = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(temporary.Path, "first.jxr"), string.Empty);
        File.WriteAllText(Path.Combine(temporary.Path, "ignored.txt"), string.Empty);
        var nested = Directory.CreateDirectory(Path.Combine(temporary.Path, "nested"));
        File.WriteAllText(Path.Combine(nested.FullName, "second.wdp"), string.Empty);

        var flat = FileScanner.Scan([temporary.Path], recursive: false);
        var recursive = FileScanner.Scan([temporary.Path], recursive: true);

        Assert.Single(flat.Files);
        Assert.Equal(2, recursive.Files.Count);
    }
}

public sealed class ConversionPlanBuilderTests
{
    [Fact]
    public void Build_UsesSuffixBesideEachSourceFile()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "source.jxr");

        var plan = ConversionPlanBuilder.Build([source], new ConversionOptions());

        var item = Assert.Single(plan);
        Assert.Equal(Path.Combine(temporary.Path, "source_HDR10.heic"), item.OutputPath);
        Assert.True(item.IsSelectedByDefault);
        Assert.Equal(PlanItemState.Ready, item.State);
    }

    [Fact]
    public void Build_FlagsSameNamesInChosenFolderAsConflict()
    {
        using var temporary = new TemporaryDirectory();
        var first = Path.Combine(temporary.Path, "one", "same.jxr");
        var second = Path.Combine(temporary.Path, "two", "same.jxr");
        var output = Path.Combine(temporary.Path, "output");

        var plan = ConversionPlanBuilder.Build(
            [first, second],
            new ConversionOptions { OutputMode = OutputLocationMode.ChosenFolder, OutputDirectory = output });

        Assert.All(plan, item =>
        {
            Assert.Equal(PlanItemState.Conflict, item.State);
            Assert.False(item.IsSelectedByDefault);
        });
    }

    [Fact]
    public void Build_SkipsExistingOutputByDefault()
    {
        using var temporary = new TemporaryDirectory();
        var source = Path.Combine(temporary.Path, "source.jxr");
        File.WriteAllText(Path.Combine(temporary.Path, "source_HDR10.heic"), string.Empty);

        var item = Assert.Single(ConversionPlanBuilder.Build([source], new ConversionOptions()));

        Assert.Equal(PlanItemState.ExistingFile, item.State);
        Assert.False(item.IsSelectedByDefault);
    }
}

public sealed class DdsHdrAnalyzerTests
{
    [Fact]
    public void Analyze_ReadsLegacyDirectXTexRgba16Dds()
    {
        using var temporary = new TemporaryDirectory();
        var path = Path.Combine(temporary.Path, "pixel.dds");
        var data = new byte[136];
        Encoding.ASCII.GetBytes("DDS ").CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 124);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(76), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(80), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(84), 36);
        for (var offset = 128; offset < 136; offset += 2)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset), ushort.MaxValue);
        }
        File.WriteAllBytes(path, data);

        var metadata = DdsHdrAnalyzer.Analyze(path);

        Assert.Equal(1, metadata.Width);
        Assert.Equal(1, metadata.Height);
        Assert.Equal(10_000, metadata.MaxCllNits);
        Assert.Equal(10_000, metadata.MaxFallNits);
    }
}

public sealed class HistoryStoreTests
{
    [Fact]
    public async Task AddAsync_PersistsMostRecentEntry()
    {
        using var temporary = new TemporaryDirectory();
        var store = new HistoryStore(Path.Combine(temporary.Path, "history.json"));
        var entry = new JobHistoryEntry(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            ["C:\\input"],
            true,
            OutputLocationMode.AlongsideSource,
            null,
            "_HDR10",
            ExistingFilePolicy.Skip,
            95,
            1,
            1,
            0);

        await store.AddAsync(entry);
        var entries = await store.LoadAsync();

        Assert.Equal(entry.Id, Assert.Single(entries).Id);
    }
}

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "JxrHdr.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}
