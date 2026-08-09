namespace JxrHdr.Core;

public sealed record ToolBundle(string DirectoryPath, string TexconvPath, string HeifEncoderPath, string HeifInfoPath)
{
    public static ToolBundle Resolve(string? explicitDirectory = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitDirectory))
        {
            candidates.Add(explicitDirectory);
        }

        var baseDirectory = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDirectory, "tools", "x64"));
        candidates.Add(baseDirectory);
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "tools", "x64"));

        var current = new DirectoryInfo(baseDirectory);
        for (var depth = 0; current is not null && depth < 10; depth++, current = current.Parent)
        {
            candidates.Add(Path.Combine(current.FullName, "tools", "x64"));
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (TryCreate(candidate, out var bundle))
            {
                return bundle;
            }
        }

        throw new FileNotFoundException(
            "未找到转换工具。需要 tools\\x64\\texconv.exe、heif-enc.exe 和 heif-info.exe。\n" +
            $"已检查：{string.Join("；", candidates.Distinct(StringComparer.OrdinalIgnoreCase))}");
    }

    private static bool TryCreate(string candidate, out ToolBundle bundle)
    {
        bundle = default!;
        try
        {
            var directory = Path.GetFullPath(candidate);
            var texconv = Path.Combine(directory, "texconv.exe");
            var encoder = Path.Combine(directory, "heif-enc.exe");
            var info = Path.Combine(directory, "heif-info.exe");
            if (!File.Exists(texconv) || !File.Exists(encoder) || !File.Exists(info))
            {
                return false;
            }

            bundle = new ToolBundle(directory, texconv, encoder, info);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
