using PhysicalMonitorSizeChanger;

namespace Tests;

public class EdidLogicTests
{
    private static byte[] CreateBaseEdid()
    {
        byte[] edid = new byte[128];
        // EDID 1.4 header
        byte[] header = [0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x00];
        Array.Copy(header, edid, header.Length);
        return edid;
    }

    private static void WriteDtd(byte[] edid, int offset, int widthPx, int heightPx, int widthMm, int heightMm)
    {
        // Non-zero pixel clock (e.g. 148.50 MHz -> 14850 = 0x3A02)
        edid[offset] = 0x02;
        edid[offset + 1] = 0x3A;

        edid[offset + 2] = (byte)(widthPx & 0xFF);
        edid[offset + 4] = (byte)(((widthPx >> 8) & 0x0F) << 4);
        edid[offset + 5] = (byte)(heightPx & 0xFF);
        edid[offset + 7] = (byte)(((heightPx >> 8) & 0x0F) << 4);

        edid[offset + 12] = (byte)(widthMm & 0xFF);
        edid[offset + 13] = (byte)(heightMm & 0xFF);
        edid[offset + 14] = (byte)((((widthMm >> 8) & 0x0F) << 4) | ((heightMm >> 8) & 0x0F));
    }

    [Theory]
    [InlineData("@monitor.inf,%oem%;Generic Monitor;(My Display)", "My Display")]
    [InlineData("@monitor.inf,%oem%;Generic Monitor", "Generic Monitor")]
    [InlineData("LG UltraGear 27GP850", "LG UltraGear 27GP850")]
    [InlineData("", "Generic Monitor")]
    [InlineData("   ", "Generic Monitor")]
    public void ParseDisplayName_HandlesAllFormats(string rawName, string expected)
    {
        Assert.Equal(expected, DisplayService.ParseDisplayName(rawName));
    }

    [Fact]
    public void ExtractNativeResolution_FallsBackToDtd2WhenDtd1IsDisplayDescriptor()
    {
        byte[] edid = CreateBaseEdid();
        // DTD1 (offset 54) is a non-timing display descriptor (pixel clock == 0)
        edid[54] = 0x00;
        edid[55] = 0x00;
        edid[57] = 0xFC; // Monitor name tag

        // DTD2 (offset 72) contains 2560x1440
        WriteDtd(edid, 72, 2560, 1440, 597, 336);

        var (w, h) = DisplayService.ExtractNativeResolution(edid);
        Assert.Equal(2560, w);
        Assert.Equal(1440, h);
    }

    [Fact]
    public void ExtractPhysicalSizeCm_IgnoresEdid14AspectRatioByteAndFallsBackToDtdMm()
    {
        byte[] edid = CreateBaseEdid();
        // EDID 1.4 aspect ratio encoding: width byte = 78 (16:9 landscape), height byte = 0
        edid[21] = 78;
        edid[22] = 0;

        // Without DTD mm -> should return (0, 0), NOT (78, 0)
        Assert.Equal((0, 0), DisplayService.ExtractPhysicalSizeCm(edid));

        // With DTD1 mm (294mm x 165mm -> 29cm x 17cm)
        WriteDtd(edid, 54, 1920, 1080, 294, 165);
        Assert.Equal((29, 17), DisplayService.ExtractPhysicalSizeCm(edid));
    }

    [Fact]
    public void PatchEdidBytes_PatchesAllValidDtds_PreservesNonTimingDescriptors_AndFixesChecksum()
    {
        byte[] edid = CreateBaseEdid();
        WriteDtd(edid, 54, 1920, 1080, 527, 296); // DTD1
        WriteDtd(edid, 72, 1920, 1080, 527, 296); // DTD2

        // Slot 3 (offset 90): non-timing descriptor (pixel clock == 0)
        edid[90] = 0x00;
        edid[91] = 0x00;
        edid[90 + 12] = 0xAA;
        edid[90 + 13] = 0xBB;
        edid[90 + 14] = 0xCC;

        // Patch to 30cm x 20cm -> 300mm (0x12C) x 200mm (0x0C8)
        DisplayService.PatchEdidBytes(edid, 30, 20);

        Assert.Equal(30, edid[21]);
        Assert.Equal(20, edid[22]);

        foreach (int offset in new[] { 54, 72 })
        {
            int wMm = edid[offset + 12] | ((edid[offset + 14] >> 4) << 8);
            int hMm = edid[offset + 13] | ((edid[offset + 14] & 0x0F) << 8);
            Assert.Equal(300, wMm);
            Assert.Equal(200, hMm);
        }

        // Slot 3 must remain untouched
        Assert.Equal(0xAA, edid[90 + 12]);
        Assert.Equal(0xBB, edid[90 + 13]);
        Assert.Equal(0xCC, edid[90 + 14]);

        // Verify EDID Block 0 checksum (sum of all 128 bytes mod 256 == 0)
        int total = edid.Sum(b => b);
        Assert.Equal(0, total % 256);
    }

    [Fact]
    public void GetTargetSize_FallsBackTo16By9WhenResolutionUnknown()
    {
        var unknown = DisplayService.GetTargetSize(13.0, 0, 0);
        var fhd = DisplayService.GetTargetSize(13.0, 1920, 1080);

        Assert.Equal(fhd, unknown);
        Assert.True(unknown.WidthCm > unknown.HeightCm);
    }
}
