using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace GPU_T.Services;

/// <summary>
/// The outcome of an external process started by <see cref="ShellHelper.RunProcess"/>.
/// </summary>
/// <param name="Completed">True if the process started, exited within the time limit and its output was read in full.</param>
/// <param name="ExitCode">The exit code of the process, or -1 if it did not complete.</param>
/// <param name="Output">Trimmed standard output, or an empty string if the process did not complete.</param>
internal readonly record struct ProcessResult(bool Completed, int ExitCode, string Output);

/// <summary>
/// Helper utilities for executing shell commands and opening URLs on the host system.
/// </summary>
public static class ShellHelper
{
    /// <summary>
    /// Default time limit for an external command. It is generous on purpose: tools such as
    /// nvidia-smi can take a few seconds when they have to wake up a runtime-suspended GPU.
    /// </summary>
    public const int DefaultTimeoutMs = 10_000;

    // How long to wait for the rest of stdout once the process has exited. The pipe only stays
    // open after that if a background child of the process inherited it.
    private const int OutputDrainTimeoutMs = 1_000;

    /// <summary>
    /// Executes an external command with the provided arguments and returns trimmed standard output.
    /// The output is returned whatever the exit code is, because some callers parse error messages
    /// that the tool prints to stdout (for example the nvidia-smi field detection).
    /// </summary>
    /// <param name="command">The command or executable to run.</param>
    /// <param name="arguments">The arguments to pass to the command.</param>
    /// <param name="timeoutMs">How long to wait before the command is killed.</param>
    /// <returns>Trimmed standard output, or an empty string if the command could not run or timed out.</returns>
    public static string RunCommand(string command, string arguments, int timeoutMs = DefaultTimeoutMs)
    {
        return RunProcess(command, arguments, timeoutMs).Output;
    }

    /// <summary>
    /// Runs an external process with a hard time limit. A process that is still running when the
    /// limit expires is killed together with its children. Never throws.
    /// </summary>
    /// <param name="fileName">The executable to run.</param>
    /// <param name="arguments">The arguments to pass to it.</param>
    /// <param name="timeoutMs">How long to wait before the process is killed.</param>
    /// <param name="passThroughStandardError">
    /// If true, the process writes stderr straight to this app's stderr, so its messages show up when
    /// GPU-T runs from a terminal. If false, stderr is read and discarded.
    /// </param>
    internal static ProcessResult RunProcess(string fileName, string arguments, int timeoutMs, bool passThroughStandardError = false)
    {
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = !passThroughStandardError,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();

            // Start reading before waiting. A process that fills a pipe nobody reads blocks forever,
            // so stderr has to be drained even though its content is not used.
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            if (!passThroughStandardError)
                _ = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { }
                return new ProcessResult(false, -1, string.Empty);
            }

            if (!stdoutTask.Wait(OutputDrainTimeoutMs))
                return new ProcessResult(false, -1, string.Empty);

            return new ProcessResult(true, process.ExitCode, stdoutTask.Result.Trim());
        }
        catch
        {
            return new ProcessResult(false, -1, string.Empty);
        }
    }

    /// <summary>
    /// Opens the specified URL using the platform's default mechanism (xdg-open on Linux).
    /// </summary>
    /// <param name="url">The URL to open.</param>
    public static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "xdg-open",
                Arguments = url,
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch { }
    }
}
