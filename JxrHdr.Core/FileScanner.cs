namespace JxrHdr.Core;

/// <summary>Discovers JPEG XR variants without following directory junctions.</summary>
public static class FileScanner
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jxr",
        ".wdp",
        ".hdp",
    };

    public static bool IsSupported(string path) => SupportedExtensions.Contains(Path.GetExtension(path));

    public static Task<ScanResult> ScanAsync(
        IEnumerable<string> inputPaths,
        bool recursive,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);

        return Task.Run(() => Scan(inputPaths, recursive, cancellationToken), cancellationToken);
    }

    public static ScanResult Scan(
        IEnumerable<string> inputPaths,
        bool recursive,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);

        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var issues = new List<ScanIssue>();

        foreach (var rawPath in inputPaths.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            string path;
            try
            {
                path = Path.GetFullPath(rawPath);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                issues.Add(new ScanIssue(rawPath, "路径无效。"));
                continue;
            }

            if (File.Exists(path))
            {
                if (IsSupported(path))
                {
                    files.Add(path);
                }
                else
                {
                    issues.Add(new ScanIssue(path, "不是支持的 JPEG XR 文件（.jxr、.wdp、.hdp）。"));
                }

                continue;
            }

            if (!Directory.Exists(path))
            {
                issues.Add(new ScanIssue(path, "文件或文件夹不存在。"));
                continue;
            }

            ScanDirectory(path, recursive, files, issues, cancellationToken);
        }

        return new ScanResult(
            files.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).ToArray(),
            issues);
    }

    private static void ScanDirectory(
        string root,
        bool recursive,
        ISet<string> files,
        ICollection<ScanIssue> issues,
        CancellationToken cancellationToken)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();

            try
            {
                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (IsSupported(file))
                    {
                        files.Add(Path.GetFullPath(file));
                    }
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PathTooLongException)
            {
                issues.Add(new ScanIssue(directory, $"无法读取文件：{exception.Message}"));
            }

            if (!recursive)
            {
                continue;
            }

            try
            {
                foreach (var subdirectory in Directory.EnumerateDirectories(directory))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var attributes = File.GetAttributes(subdirectory);
                    if ((attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        pending.Push(subdirectory);
                    }
                }
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PathTooLongException)
            {
                issues.Add(new ScanIssue(directory, $"无法读取子文件夹：{exception.Message}"));
            }
        }
    }
}
