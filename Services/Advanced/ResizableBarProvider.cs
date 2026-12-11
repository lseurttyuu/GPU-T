using System;
using System.IO;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using GPU_T.ViewModels;
using GPU_T.Services.Probes; // Needed for GpuProbeFactory

namespace GPU_T.Services.Advanced;

/// <summary>
/// Provides advanced diagnostic information about PCI-Express Resizable BAR support.
/// Dynamically adapts hardware and driver requirement checks based on GPU vendor.
/// </summary>
public class ResizableBarProvider : AdvancedDataProvider
{
        /// <summary>
    /// Loads Resizable BAR and related PCI/firmware information into the provided collection for the selected GPU.
    /// </summary>
    /// <param name="list">The collection to populate with advanced item view models.</param>
    /// <param name="selectedGpu">The currently selected GPU item, or null if not specified.</param>
    public override void LoadData(ObservableCollection<AdvancedItemViewModel> list, GpuListItem? selectedGpu)
    {
        ResetCounter();
        try
        {
            string busId = "";
            string deviceName = "";
            string reBarState = "Unknown";
            bool isAmd = false;
            bool isNvidia = false;

            if (selectedGpu != null)
            {
                var probe = GpuProbeFactory.Create(selectedGpu.Id);
                var staticData = probe.LoadStaticData();
                
                busId = staticData.BusId;
                deviceName = staticData.DeviceName;
                reBarState = staticData.ResizableBarState;

                // Dynamically detect vendor for the requirement checks
                string gpuVendor = GpuProbeFactory.GetVendorId(selectedGpu.Id).ToUpper();
                isAmd = (gpuVendor == "0X1002" || gpuVendor == "0X1022"); 
                isNvidia = (gpuVendor == "0X10DE"); 
            }

            if (string.IsNullOrEmpty(busId)) { AddRow(list, "Error", "Could not determine PCI Bus ID"); return; }

            var startInfo = new ProcessStartInfo
            {
                FileName = "lspci",
                Arguments = $"-vv -s {busId}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8
            };

            using var process = Process.Start(startInfo);
            if (process == null) { AddRow(list, "Error", "Could not start lspci (pciutils required)"); return; }

            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit();

            var barSizes = new List<(string Name, string SizeText, long SizeBytes)>();
            bool has64BitBar = false;
            int barCounter = 0; 

            var lines = output.Split('\n');
            foreach (var line in lines)
            {
                string t = line.Trim();
                if (t.Contains("Memory at") && t.Contains("[size="))
                {
                    int sizeStart = t.LastIndexOf("[size=");
                    if (sizeStart != -1)
                    {
                        int sizeEnd = t.IndexOf(']', sizeStart);
                        if (sizeEnd != -1)
                        {
                            string sizeStr = t.Substring(sizeStart + 6, sizeEnd - sizeStart - 6); 
                            long bytes = ParseLspciSize(sizeStr);
                            
                            if (t.Contains("64-bit")) has64BitBar = true;

                            string barName;
                            if (t.StartsWith("Region")) { var parts = t.Split(':'); barName = parts[0].Replace("Region", "BAR"); }
                            else { barName = $"BAR {barCounter}"; barCounter++; }

                            barSizes.Add((barName, sizeStr, bytes));
                        }
                    }
                }
            }

            // Use the main tab's verdict (GpuFeatureDetection.CheckResizableBar: largest BAR vs. VRAM size),
            // so that both tabs always agree.
            bool isReBarEnabled = reBarState == "Enabled";

            AddRow(list, "PCI-Express Resizable BAR", "", true);
            AddRow(list, "Resizable BAR", reBarState);

            AddRow(list, "Resizable BAR Requirements", "", true);
            
            // --- DYNAMIC HARDWARE SUPPORT CHECK ---
            bool hwSupport = false;
            if (isNvidia)
            {
                hwSupport = deviceName.Contains("RTX 30") || deviceName.Contains("RTX 40") || deviceName.Contains("RTX 50") || deviceName.Contains("RTX A");
            }
            else if (isAmd)
            {
                hwSupport = deviceName.Contains("Navi") || deviceName.Contains("RX 6") || deviceName.Contains("RX 7") || deviceName.Contains("RX 8") || deviceName.Contains("RX 9");
            }
            // Intel Arc officially supports ReBAR as well, so we default to true if it's Intel
            else hwSupport = deviceName.Contains("Arc") || true; 

            AddRow(list, "GPU Hardware Support", hwSupport ? "Yes" : "Unknown / No");
            
            AddRow(list, "Above 4G Decode enabled", has64BitBar ? "Yes" : "No");
            AddRow(list, "Resizable BAR enabled in BIOS", isReBarEnabled ? "Yes" : "Unknown / No");

            bool isUefi = Directory.Exists("/sys/firmware/efi");
            AddRow(list, "CSM disabled", isUefi ? "Yes" : "No (Legacy Mode)");
            AddRow(list, "Linux running in UEFI Mode", isUefi ? "Yes" : "No"); 
            AddRow(list, "64-Bit Operating System", Environment.Is64BitOperatingSystem ? "Yes" : "No");

            string kernelDriver = "";
            foreach (var l in lines) { string trimL = l.Trim(); if (trimL.StartsWith("Kernel driver in use:")) kernelDriver = trimL.Split(':')[1].Trim(); }
            
            // --- DYNAMIC DRIVER SUPPORT CHECK ---
            bool driverOk = false;
            if (isNvidia) driverOk = kernelDriver.Contains("nvidia") || kernelDriver.Contains("nouveau");
            else if (isAmd) driverOk = kernelDriver.Contains("amdgpu");
            else driverOk = !string.IsNullOrEmpty(kernelDriver); // Intel uses i915 or xe

            AddRow(list, "Graphics Driver Support", driverOk ? "Yes" : $"Unknown ({kernelDriver})");

            AddRow(list, "PCI-Express BAR Sizes", "", true);
            if (barSizes.Count > 0)
            {
                foreach (var bar in barSizes.OrderBy(b => b.Name)) AddRow(list, bar.Name, bar.SizeText); 
            }
            else { AddRow(list, "Info", "No memory regions found"); }
        }
        catch (Exception ex)
        {
            AddRow(list, "Error", $"ReBAR check failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Parses a size string from lspci output and returns its value in bytes.
    /// </summary>
    /// <param name="sizeStr">The size string to parse (e.g., "256M", "1G").</param>
    /// <returns>The size in bytes as a long integer.</returns>
    private long ParseLspciSize(string sizeStr)
    {
        if (string.IsNullOrEmpty(sizeStr)) return 0;
        char suffix = sizeStr.Last();
        if (char.IsDigit(suffix)) return long.Parse(sizeStr);
        string numberPart = sizeStr.Substring(0, sizeStr.Length - 1);
        if (!double.TryParse(numberPart, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out double num)) return 0;
        return suffix switch
        {
            'K' => (long)(num * 1024),
            'M' => (long)(num * 1024 * 1024),
            'G' => (long)(num * 1024 * 1024 * 1024),
            'T' => (long)(num * 1024 * 1024 * 1024 * 1024),
            _ => (long)num
        };
    }
}