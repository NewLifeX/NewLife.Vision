using NewLife.Vision;
using NewLife.Vision.Detection;
using Xunit;

namespace XUnitTest;

/// <summary>分割与姿态后处理测试：用合成张量验证掩码取样与关键点反算</summary>
public class SegPoseTests
{
    [Fact(DisplayName = "分割解码按系数与原型生成包围盒内的掩码")]
    public void DecodesSegmentationMask()
    {
        // 原型 1 通道 4x4：左上 2x2 为正、其余为负
        var prototypes = new Single[16];
        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++) prototypes[y * 4 + x] = x < 2 && y < 2 ? 4 : -4;
        }

        // 一个锚点：[cx, cy, w, h, score, coeff]
        const Int32 anchorCount = 1;
        var predictions = new Single[] { 2, 2, 4, 4, 0.9f, 1f };

        var options = new YoloSegOptions
        {
            ClassCount = 1,
            MaskCount = 1,
            MaskWidth = 4,
            MaskHeight = 4,
            InputWidth = 4,
            InputHeight = 4,
            MinScore = 0.2,
        };

        var results = YoloSegPostprocessor.Decode([predictions, prototypes], anchorCount, options);

        var hit = Assert.Single(results);
        Assert.Equal(0, hit.X);
        Assert.Equal(0, hit.Y);
        Assert.Equal(4, hit.Width);
        Assert.Equal(4, hit.Height);
        Assert.Equal(4, hit.MaskArea);
        for (var y = 0; y < 2; y++)
        {
            for (var x = 0; x < 2; x++) Assert.Equal(255, hit.Mask[y * 4 + x]);
        }
        Assert.Equal(0, hit.Mask[3 * 4 + 3]);
    }

    [Fact(DisplayName = "分割解码跳过低分目标并要求两路输出")]
    public void RejectsLowScoreAndMissingPrototypes()
    {
        var prototypes = new Single[16];
        var predictions = new Single[] { 2, 2, 4, 4, 0.1f, 1f };
        var options = new YoloSegOptions { ClassCount = 1, MaskCount = 1, MaskWidth = 4, MaskHeight = 4, MinScore = 0.5 };

        Assert.Empty(YoloSegPostprocessor.Decode([predictions, prototypes], 1, options));
        Assert.Throws<ArgumentException>(() => YoloSegPostprocessor.Decode([predictions], 1, options));
        Assert.Throws<ArgumentNullException>(() => YoloSegPostprocessor.Decode(null, 1, options));
    }

    [Fact(DisplayName = "姿态解码还原关键点坐标与置信度")]
    public void DecodesPoseKeypoints()
    {
        // 一个锚点、1 个类别、2 个关键点：[cx,cy,w,h,score, k1x,k1y,k1s, k2x,k2y,k2s]
        const Int32 anchorCount = 1;
        var output = new Single[] { 50, 60, 40, 80, 0.9f, 40, 30, 0.95f, 60, 90, 0.4f };
        var options = new YoloPoseOptions { ClassCount = 1, KeypointCount = 2, MinScore = 0.2 };

        var results = YoloPosePostprocessor.Decode(output, anchorCount, options);

        var hit = Assert.Single(results);
        Assert.Equal(30, hit.X);
        Assert.Equal(20, hit.Y);
        Assert.Equal(40, hit.Width);
        Assert.Equal(80, hit.Height);
        Assert.Equal(2, hit.Keypoints.Count);
        Assert.Equal(40, hit.Keypoints[0].X, 1);
        Assert.Equal(30, hit.Keypoints[0].Y, 1);
        Assert.Equal(0.95, hit.Keypoints[0].Score, 3);
        Assert.Equal(0.4, hit.Keypoints[1].Score, 3);
    }

    [Fact(DisplayName = "姿态解码按 letterbox 反算关键点坐标")]
    public void DecodesPoseWithLetterbox()
    {
        const Int32 anchorCount = 1;
        var output = new Single[] { 50, 50, 20, 20, 0.8f, 50, 50, 0.9f };
        var options = new YoloPoseOptions
        {
            ClassCount = 1,
            KeypointCount = 1,
            MinScore = 0.2,
            LetterboxScale = 2,
            PadX = 10,
            PadY = 10,
        };

        var results = YoloPosePostprocessor.Decode(output, anchorCount, options);

        var hit = Assert.Single(results);
        Assert.Equal(20, hit.Keypoints[0].X, 1);
        Assert.Equal(20, hit.Keypoints[0].Y, 1);
        Assert.Equal(15, hit.X);
        Assert.Equal(15, hit.Y);
    }

    [Fact(DisplayName = "姿态输出长度不足时给出明确异常")]
    public void RejectsShortPoseOutput()
    {
        var options = new YoloPoseOptions { ClassCount = 1, KeypointCount = 17 };

        Assert.Throws<ArgumentException>(() => YoloPosePostprocessor.Decode(new Single[10], 1, options));
        Assert.Throws<ArgumentNullException>(() => YoloPosePostprocessor.Decode(null, 1, options));
    }
}
