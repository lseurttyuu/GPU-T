using System.Diagnostics;
using GPU_T.Services;
using Xunit;

namespace GPU_T.Tests.Services.Utilities;

public class ShellHelperTests
{
    [Fact]
    public void RunProcess_ReturnsExitCodeAndTrimmedOutput()
    {
        ProcessResult result = ShellHelper.RunProcess("sh", "-c \"echo '  hello  '; exit 3\"", 5000);

        Assert.True(result.Completed);
        Assert.Equal(3, result.ExitCode);
        Assert.Equal("hello", result.Output);
    }

    [Fact]
    public void RunProcess_KillsProcessThatExceedsTimeout()
    {
        var stopwatch = Stopwatch.StartNew();
        ProcessResult result = ShellHelper.RunProcess("sleep", "30", 300);
        stopwatch.Stop();

        Assert.False(result.Completed);
        Assert.Equal(string.Empty, result.Output);
        Assert.True(stopwatch.ElapsedMilliseconds < 5000, $"RunProcess returned after {stopwatch.ElapsedMilliseconds} ms");
    }

    // The process writes more to stderr than a Linux pipe holds (64 KiB). If stderr were redirected
    // but never read, the process would block on that write and never exit.
    [Fact]
    public void RunProcess_DrainsStandardError()
    {
        ProcessResult result = ShellHelper.RunProcess("sh", "-c \"head -c 262144 /dev/zero >&2; echo done\"", 5000);

        Assert.True(result.Completed);
        Assert.Equal("done", result.Output);
    }

    [Fact]
    public void RunProcess_ReportsMissingExecutable()
    {
        ProcessResult result = ShellHelper.RunProcess("gpu-t-no-such-command", "", 1000);

        Assert.False(result.Completed);
        Assert.Equal(-1, result.ExitCode);
        Assert.Equal(string.Empty, result.Output);
    }

    // nvidia-smi prints 'Field "x" is not a valid field' to stdout and exits with a non-zero code.
    // The unsupported-field detection in the NVIDIA probe needs that text.
    [Fact]
    public void RunCommand_ReturnsOutputOfFailingCommand()
    {
        string output = ShellHelper.RunCommand("sh", "-c \"echo not a valid field; exit 2\"");

        Assert.Equal("not a valid field", output);
    }
}
