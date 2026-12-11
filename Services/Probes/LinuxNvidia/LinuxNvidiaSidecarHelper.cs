using System;
using System.IO;

namespace GPU_T.Services.Probes.LinuxNvidia;

/// <summary>
/// A centralized helper for executing and formatting arguments for the GPU-T.Nvapi sidecar.
/// </summary>
public static class LinuxNvidiaSidecarHelper
{
    /// <summary>
    /// Default time limit for one sidecar run. It is generous on purpose: the first NVAPI, NVML or CUDA
    /// call can take seconds, for example when the GPU has to wake up from runtime suspend.
    /// </summary>
    public const int DefaultTimeoutMs = 10_000;

    /// <summary>
    /// Executes the sidecar with the given arguments and returns its standard output, or an empty
    /// string if it could not run, timed out or exited with a non-zero code.
    /// </summary>
    public static string Run(string arguments, int timeoutMs = DefaultTimeoutMs)
    {
        return TryRun(arguments, out string output, timeoutMs) ? output : "";
    }

    /// <summary>
    /// Executes the sidecar and reports whether it exited with code 0 within the time limit.
    /// Use it when the output can legitimately be empty, as with <c>--check</c>.
    /// </summary>
    public static bool TryRun(string arguments, out string output, int timeoutMs = DefaultTimeoutMs)
    {
        output = "";

        string sidecarPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GPU-T.Nvapi");
        string fileName;
        string fullArguments;

        // Handle running either the compiled binary or the cross-platform DLL via dotnet
        if (File.Exists(sidecarPath))
        {
            fileName = sidecarPath;
            fullArguments = arguments;
        }
        else if (File.Exists(sidecarPath + ".dll"))
        {
            fileName = "dotnet";
            fullArguments = $"\"{sidecarPath}.dll\" {arguments}";
        }
        else
        {
            // The sidecar was not built, e.g. GPU-T.csproj alone in Release.
            return false;
        }

        // The sidecar's stderr stays attached to ours, so native library messages remain visible
        // when GPU-T runs from a terminal.
        ProcessResult result = ShellHelper.RunProcess(fileName, fullArguments, timeoutMs, passThroughStandardError: true);
        if (!result.Completed || result.ExitCode != 0)
            return false;

        output = result.Output;
        return true;
    }

    /// <summary>
    /// Parses the Linux PCI string into the hex bus ID needed by NVAPI,
    /// and returns the fully formatted telemetry argument string.
    /// </summary>
    public static string BuildTelemetryArgs(string actionArg, string busId)
    {
        string busArg = "";
        if (!string.IsNullOrEmpty(busId) && busId != "Unknown")
        {
            var parts = busId.Split(':');
            if (parts.Length >= 2)
            {
                // Parse the Hex string ("0A") into an integer (10) for NVAPI
                if (uint.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out uint busInt))
                {
                    busArg = $" --bus {busInt}";
                }
            }
        }

        string pciArg = !string.IsNullOrEmpty(busId) && busId != "Unknown" ? $" --pci {busId}" : "";

        // Returns e.g., "--read --bus 10 --pci 0000:0A:00.0"
        return $"{actionArg}{busArg}{pciArg}";
    }
}