using System.Diagnostics;
using System.Text;

namespace JxrHdr.Core;

internal sealed record ProcessResult(int ExitCode, string StandardOutput, string StandardError)
{
    public string CombinedOutput => string.Concat(StandardOutput, Environment.NewLine, StandardError).Trim();
}

internal sealed class ExternalToolException : Exception
{
    public ExternalToolException(string toolName, int exitCode, string output)
        : base($"{toolName} 退出代码为 {exitCode}。{FormatOutput(output)}")
    {
        ToolName = toolName;
        ExitCode = exitCode;
        Output = output;
    }

    public string ToolName { get; }

    public int ExitCode { get; }

    public string Output { get; }

    private static string FormatOutput(string output) =>
        string.IsNullOrWhiteSpace(output) ? string.Empty : $"\n{output.Trim()}";
}

internal static class ProcessRunner
{
    public static async Task<ProcessResult> RunAsync(
        string executablePath,
        IEnumerable<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            throw new InvalidOperationException($"无法启动 {Path.GetFileName(executablePath)}。\n");
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            throw;
        }

        var output = await stdoutTask.ConfigureAwait(false);
        var error = await stderrTask.ConfigureAwait(false);
        var result = new ProcessResult(process.ExitCode, output, error);
        if (result.ExitCode != 0)
        {
            throw new ExternalToolException(Path.GetFileName(executablePath), result.ExitCode, result.CombinedOutput);
        }

        return result;
    }

    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The process completed while cancellation was being handled.
        }
    }
}
