using GPU_T.Services;
using Xunit;

namespace GPU_T.Tests.Services.Probes;

public class GpuProbeFactoryTests
{
    // Vendor IDs as sysfs prints them ("0x10de\n") and as GetVendorId returns them (trimmed, uppercased).
    [Theory]
    [InlineData("0x10de", "NVIDIA")]
    [InlineData("0X10DE", "NVIDIA")]
    [InlineData("0x10de\n", "NVIDIA")]
    [InlineData("0x1002", "AMD")]
    [InlineData("0x1022", "AMD")]
    [InlineData("0x8086", "Intel")]
    [InlineData("0x1414", "Unknown")] // Microsoft Hyper-V: lspci names it "Microsoft Corporation ...", which contains "ATI"
    [InlineData("0x1af4", "Unknown")] // Red Hat virtio
    [InlineData("", "Unknown")]
    public void GetVendorName_MapsPciVendorIds(string vendorId, string expected)
    {
        Assert.Equal(expected, GpuProbeFactory.GetVendorName(vendorId));
    }
}
