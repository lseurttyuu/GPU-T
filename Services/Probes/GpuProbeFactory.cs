using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using GPU_T.Services.Probes.LinuxAmd;
using GPU_T.Services.Probes.LinuxIntel;
using GPU_T.Services.Probes.LinuxNvidia;
using GPU_T.Services.Probes.LinuxGeneric;

namespace GPU_T.Services;

/// <summary>
/// Factory for creating GPU probe instances and enumerating available GPU cards.
/// </summary>
public static class GpuProbeFactory
{
    /// <summary>
    /// Retrieves a combined list of available GPU cards by scanning /sys/class/drm.
    /// </summary>
    /// <returns>A sorted list of GPU card identifiers.</returns>
    public static List<string> GetAvailableCards()
    {
        var cards = new List<string>();
        try
        {
            var drmDir = "/sys/class/drm/";
            if (Directory.Exists(drmDir))
            {
                var dirs = Directory.GetDirectories(drmDir, "card*");
                foreach (var dir in dirs)
                {
                    var name = Path.GetFileName(dir);
                    if (Regex.IsMatch(name, @"^card\d+$"))
                    {
                        cards.Add(name);
                    }
                }
            }
        }
        catch { }
        cards.Sort();
        return cards;
    }

    /// <summary>
    /// Creates a GPU probe instance for the specified GPU ID and optional memory type.
    /// </summary>
    /// <param name="gpuId">The GPU identifier (e.g., "card0").</param>
    /// <param name="memoryType">Optional memory type string for provider initialization.</param>
    /// <returns>An <see cref="IGpuProbe"/> instance for the detected vendor.</returns>
    public static IGpuProbe Create(string gpuId, string memoryType = "")
    {

        string vendorName = GetVendorName(GetVendorId(gpuId));

        // For development and testing purposes, we can enable experimental support for Intel.
        if (AppConfig.EnableExperimentalGpuSupport && vendorName == "Intel")
        {
            return new LinuxIntelGpuProbe(gpuId);
        }

        if (vendorName == "NVIDIA")
        {
            return new LinuxNvidiaGpuProbe(gpuId, memoryType);
        }

        if (vendorName == "AMD")
        {
            return new LinuxAmdGpuProbe(gpuId, memoryType);
        }

        // Default to a Generic/unknown provider;
        return new LinuxGenericGpuProbe(gpuId);
    }

    /// <summary>
    /// Maps a PCI vendor ID to the vendor name used by the probe selection and the vendor-specific UI.
    /// </summary>
    /// <param name="vendorId">The PCI vendor ID as read from sysfs, e.g. "0x10de" (case-insensitive).</param>
    /// <returns>"NVIDIA", "AMD", "Intel" or "Unknown".</returns>
    public static string GetVendorName(string vendorId)
    {
        return vendorId.Trim().ToUpperInvariant() switch
        {
            "0X10DE" => "NVIDIA",
            "0X1002" or "0X1022" => "AMD",
            "0X8086" => "Intel",
            _ => "Unknown"
        };
    }

    /// <summary>
    /// Reads the Vendor ID from the sysfs device directory for the specified GPU.
    /// </summary>
    /// <param name="gpuId">The GPU identifier.</param>
    /// <returns>The Vendor ID string, or empty if unavailable.</returns>
    public static string GetVendorId(string gpuId)
    {
        try
        {
            string basePath = $"/sys/class/drm/{gpuId}/device";
            string vendorPath = Path.Combine(basePath, "vendor");

            // 1. Standard fast-path (works for 99% of modern drivers)
            if (File.Exists(vendorPath))
            {
                return File.ReadAllText(vendorPath).Trim().ToUpper();
            }

            // 2. Smart path-resolving fallback for simple-framebuffer or legacy drivers
            DirectoryInfo currentDir = new DirectoryInfo($"/sys/class/drm/{gpuId}");
            if (currentDir.Exists)
            {
                // Resolve the symlink to the physical PCI hierarchy
                FileSystemInfo? resolvedTarget = currentDir.ResolveLinkTarget(true);
                DirectoryInfo? searchDir = resolvedTarget as DirectoryInfo ?? currentDir;

                // Walk up the directory tree, look for the "vendor" file in parent directories
                while (searchDir != null)
                {
                    vendorPath = Path.Combine(searchDir.FullName, "vendor");
                    if (File.Exists(vendorPath))
                    {
                        return File.ReadAllText(vendorPath).Trim().ToUpper();
                    }
                    
                    searchDir = searchDir.Parent;
                }
            }
        }
        catch 
        { }
        
        return "";
    }
}
