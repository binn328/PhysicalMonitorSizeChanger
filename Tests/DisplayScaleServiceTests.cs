using PhysicalMonitorSizeChanger;
using Xunit.Abstractions;

namespace Tests;

public class DisplayScaleServiceTests(ITestOutputHelper output)
{
    [Fact]
    public void CalculateTargetRelativeScale_PreservesAbsoluteScaleWhenRecommendedChanges()
    {
        // 원래 13" (권장 150% -> min=-2), 현재 150% (cur=0) => 절대 인덱스 2
        var before = new DisplayScaleInfo(MinScaleRel: -2, CurScaleRel: 0, MaxScaleRel: 4);
        Assert.Equal(2, before.AbsoluteIndex);
        Assert.Equal(150, before.ScalePercent);

        // 8"로 변경 후 권장 배율이 225% (min=-5, max=2)로 튄 경우
        // 150%(인덱스 2)를 유지하려면 상대 단계 -3이 되어야 함
        int targetRel = DisplayScaleService.CalculateTargetRelativeScale(
            before.AbsoluteIndex,
            newMinScaleRel: -5,
            newMaxScaleRel: 2);
        Assert.Equal(-3, targetRel);

        var after = new DisplayScaleInfo(MinScaleRel: -5, CurScaleRel: targetRel, MaxScaleRel: 2);
        Assert.Equal(150, after.ScalePercent);
    }

    [Fact]
    public void CalculateTargetRelativeScale_ClampsToAllowedRange()
    {
        Assert.Equal(-2, DisplayScaleService.CalculateTargetRelativeScale(-1, -2, 3));
        Assert.Equal(3, DisplayScaleService.CalculateTargetRelativeScale(20, -2, 3));
    }

    [Fact]
    [Trait("Category", "Hardware")]
    public void TryGetScaleInfo_ReadsCurrentActiveMonitorScale()
    {
        var ids = DisplayService.GetDisplayInstanceIds();
        Assert.NotEmpty(ids);

        bool ok = DisplayScaleService.TryGetScaleInfo(ids[0], out var scaleInfo);
        Assert.True(ok);
        Assert.True(scaleInfo.MinScaleRel <= 0);
        Assert.InRange(scaleInfo.CurScaleRel, scaleInfo.MinScaleRel, scaleInfo.MaxScaleRel);
        Assert.InRange(scaleInfo.ScalePercent, 100, 500);

        output.WriteLine($"Monitor={ids[0]}, Scale={scaleInfo.ScalePercent}% (min={scaleInfo.MinScaleRel}, cur={scaleInfo.CurScaleRel}, max={scaleInfo.MaxScaleRel})");
    }
}
