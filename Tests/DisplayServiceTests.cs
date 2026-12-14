using Microsoft.Win32;
using PhysicalMonitorSizeChanger;
using Xunit.Abstractions;

namespace Tests;

public class DisplayServiceTests(ITestOutputHelper output)
{
    private const string EnumDisplayRoot = @"SYSTEM\CurrentControlSet\Enum\DISPLAY";
    [Fact]
    [Trait("Category", "Hardware")]
    public void GetDisplayRegistryTest()
    {
        var registryList = DisplayService.GetDisplayInstanceIds();
        Assert.NotEmpty(registryList);
        output.WriteLine($"DISPLAY: {registryList[0]}");

        using var displayKey = Registry.LocalMachine.OpenSubKey(@$"{EnumDisplayRoot}\{registryList[0]}");
        Assert.NotNull(displayKey);

        string friendlyName = displayKey.GetValue("FriendlyName")?.ToString() ?? "";
        string[] nameParts = friendlyName.Split(";");
        output.WriteLine(string.Join(" | ", nameParts));

        /* 이름이 있으면 3개, 아니면 2개임
         * 있으면 [2] 취해서 () 없애기
         * 없으면 [1] 취하기 */
        //"Generic Monitor (%1)"
        //"(Desktop)"
    }

    [Fact]
    [Trait("Category", "Hardware")]
    public void GetDisplayInfoTest()
    {
        var registryList = DisplayService.GetDisplayInstanceIds();
        Assert.NotEmpty(registryList);

        var displayInfo = DisplayService.GetDisplayInfo(registryList[0]);

        Assert.NotNull(displayInfo);

        output.WriteLine(displayInfo.ToString());
    }

    [Fact]
    public void GetRatioStringTest()
    {
        int width = 1920;
        int height = 1080;
        string result1 = DisplayService.GetRatioString(width, height);

        Assert.Equal("16:9 (1.78:1)", result1);
        output.WriteLine(result1);

        width = 1440;
        height = 1080;
        string result2 = DisplayService.GetRatioString(width, height);

        Assert.Equal("4:3 (1.33:1)", result2);
        output.WriteLine(result2);
    }
}
