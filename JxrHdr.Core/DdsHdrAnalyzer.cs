using System.Buffers.Binary;

namespace JxrHdr.Core;

/// <summary>
/// Reads the lossless R16G16B16A16_UNORM DDS emitted by DirectXTex and derives
/// per-image HDR10 Content Light Level metadata from the PQ values.
/// </summary>
public static class DdsHdrAnalyzer
{
    private const uint Dx10FourCc = 0x30315844; // "DX10"
    private const uint LegacyA16B16G16R16 = 36;
    private const uint R16G16B16A16Unorm = 11;
    private const double RedLuma = 0.2627;
    private const double GreenLuma = 0.6780;
    private const double BlueLuma = 0.0593;

    private static readonly Lazy<double[]> PqNits = new(BuildPqNitsLookup, LazyThreadSafetyMode.ExecutionAndPublication);

    public static Task<HdrMetadata> AnalyzeAsync(string ddsPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ddsPath);
        return Task.Run(() => Analyze(ddsPath, cancellationToken), cancellationToken);
    }

    public static HdrMetadata Analyze(string ddsPath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ddsPath);

        using var stream = new FileStream(
            ddsPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 1024,
            FileOptions.SequentialScan);

        Span<byte> header = stackalloc byte[128];
        stream.ReadExactly(header);

        if (!header[..4].SequenceEqual("DDS "u8))
        {
            throw new InvalidDataException("中间文件不是 DDS。\n");
        }

        if (ReadUInt32(header, 4) != 124)
        {
            throw new InvalidDataException("DDS 头部大小不受支持。\n");
        }

        var height = checked((int)ReadUInt32(header, 12));
        var width = checked((int)ReadUInt32(header, 16));
        var rowPitch = checked((int)ReadUInt32(header, 20));
        if (width <= 0 || height <= 0)
        {
            throw new InvalidDataException("DDS 图像尺寸无效。\n");
        }

        var fourCc = ReadUInt32(header, 84);
        if (fourCc == Dx10FourCc)
        {
            Span<byte> dx10Header = stackalloc byte[20];
            stream.ReadExactly(dx10Header);
            if (ReadUInt32(dx10Header, 0) != R16G16B16A16Unorm)
            {
                throw new InvalidDataException("DDS 中间文件不是 R16G16B16A16_UNORM。\n");
            }
        }
        else if (fourCc != LegacyA16B16G16R16)
        {
            throw new InvalidDataException("DDS 中间文件不是 16 位 RGBA 格式。\n");
        }

        var bytesPerRow = checked(width * 8);
        if (rowPitch == 0)
        {
            rowPitch = bytesPerRow;
        }

        if (rowPitch < bytesPerRow)
        {
            throw new InvalidDataException("DDS 行跨度小于像素数据大小。\n");
        }

        var row = GC.AllocateUninitializedArray<byte>(rowPitch);
        var nits = PqNits.Value;
        var maxLuminance = 0d;
        var luminanceSum = 0d;
        var pixelCount = checked((long)width * height);

        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            stream.ReadExactly(row);

            for (var x = 0; x < bytesPerRow; x += 8)
            {
                var red = nits[BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(x, 2))];
                var green = nits[BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(x + 2, 2))];
                var blue = nits[BinaryPrimitives.ReadUInt16LittleEndian(row.AsSpan(x + 4, 2))];
                var luminance = (red * RedLuma) + (green * GreenLuma) + (blue * BlueLuma);
                maxLuminance = Math.Max(maxLuminance, luminance);
                luminanceSum += luminance;
            }
        }

        return new HdrMetadata(
            width,
            height,
            ClampToClli(maxLuminance, useCeiling: false),
            ClampToClli(luminanceSum / pixelCount, useCeiling: false));
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(offset, sizeof(uint)));

    private static int ClampToClli(double value, bool useCeiling)
    {
        var rounded = useCeiling ? Math.Ceiling(value) : Math.Round(value, MidpointRounding.AwayFromZero);
        return (int)Math.Clamp(rounded, 1, ushort.MaxValue);
    }

    private static double[] BuildPqNitsLookup()
    {
        const double m1 = 2610d / 16384d;
        const double m2 = 2523d / 32d;
        const double c1 = 3424d / 4096d;
        const double c2 = 2413d / 128d;
        const double c3 = 2392d / 128d;

        var result = new double[ushort.MaxValue + 1];
        for (var value = 0; value <= ushort.MaxValue; value++)
        {
            var code = value / (double)ushort.MaxValue;
            var power = Math.Pow(code, 1d / m2);
            var numerator = Math.Max(power - c1, 0d);
            var denominator = c2 - (c3 * power);
            result[value] = denominator <= 0d
                ? 10_000d
                : 10_000d * Math.Pow(numerator / denominator, 1d / m1);
        }

        return result;
    }
}
