using NewLife.Imaging.Drawing;
using NewLife.Vision;
using NewLife.Vision.Face;
using Xunit;

namespace XUnitTest;

/// <summary>人脸比对测试：无模型网格比对与模型特征比对</summary>
public class FaceMatcherTests
{
    private sealed class FeatureSession : IModelSession
    {
        public FeatureSession(Int32 width, Int32 height, Boolean empty = false)
        {
            InputWidth = width;
            InputHeight = height;
            Empty = empty;
        }

        public Int32 InputWidth { get; }
        public Int32 InputHeight { get; }
        public Boolean Empty { get; }

        /// <summary>特征取三通道均值，模拟一个极简的特征提取器</summary>
        public IList<Single[]> Run(Single[] input)
        {
            if (Empty) return [];

            Assert.Equal(3 * InputWidth * InputHeight, input.Length);
            var count = InputWidth * InputHeight;
            var feature = new Single[3];
            for (var c = 0; c < 3; c++)
            {
                var sum = 0.0d;
                for (var i = 0; i < count; i++) sum += input[c * count + i];
                feature[c] = (Single)(sum / count);
            }

            return [feature];
        }
    }

    private static VisionImage Fill(Int32 width, Int32 height, Byte r, Byte g, Byte b)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Rgb24);
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                row[x * 3] = r;
                row[x * 3 + 1] = g;
                row[x * 3 + 2] = b;
            }
        }
        return image;
    }

    private static VisionImage VerticalBars(Int32 width, Int32 height, Boolean inverted)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var dark = x < width / 2;
                row[x] = dark != inverted ? (Byte)20 : (Byte)235;
            }
        }
        return image;
    }

    private static VisionImage Circle(Int32 width, Int32 height)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        var radius = Math.Min(width, height) / 3d;
        var cx = width / 2d;
        var cy = height / 2d;
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var dx = x - cx;
                var dy = y - cy;
                row[x] = dx * dx + dy * dy <= radius * radius ? (Byte)30 : (Byte)220;
            }
        }
        return image;
    }

    [Fact(DisplayName = "网格比对对同一张图给出完全相似")]
    public void GridSameImageIsIdentical()
    {
        var matcher = new GridFaceMatcher();
        var image = Circle(64, 64);

        Assert.Equal(1d, matcher.Compare(image, image), 6);
    }

    [Fact(DisplayName = "网格比对比亮度变化不敏感")]
    public void GridIgnoresBrightness()
    {
        var matcher = new GridFaceMatcher();
        var first = VerticalBars(48, 48, false);
        var second = VerticalBars(48, 48, false);

        // 整体提亮相当于改变曝光，零均值相关应仍然接近满分
        for (var y = 0; y < second.Height; y++)
        {
            var row = second.GetRowSpan(y);
            for (var x = 0; x < row.Length; x++) row[x] = (Byte)Math.Min(255, row[x] + 20);
        }

        Assert.True(matcher.Compare(first, second) > 0.95, "提亮后仍应判为高度相似");
        Assert.True(matcher.Compare(first, VerticalBars(48, 48, true)) < 0.1, "明暗反转应判为不相似");
    }

    [Fact(DisplayName = "网格比对能区分结构不同的图")]
    public void GridRejectsDifferentStructure()
    {
        var matcher = new GridFaceMatcher();

        var score = matcher.Compare(VerticalBars(64, 64, false), Circle(64, 64));

        Assert.True(score < 0.6, $"结构不同不应判为相似，实际 {score:F3}");
    }

    [Fact(DisplayName = "纯色图与任意图的相关性为零")]
    public void GridFlatImageScoresZero()
    {
        var matcher = new GridFaceMatcher();

        Assert.Equal(0d, matcher.Compare(Fill(32, 32, 90, 90, 90), Circle(32, 32)), 6);
    }

    [Fact(DisplayName = "网格比对拒绝空图像")]
    public void GridRejectsNull()
    {
        var matcher = new GridFaceMatcher();
        var image = Circle(16, 16);

        Assert.Throws<ArgumentNullException>(() => matcher.Compare(null, image));
        Assert.Throws<ArgumentNullException>(() => matcher.Compare(image, null));
    }

    [Fact(DisplayName = "模型比对对相近特征给出高相似度")]
    public void ModelSimilarFeaturesScoreHigh()
    {
        var matcher = new ModelFaceMatcher(new FeatureSession(8, 8));
        var first = Fill(8, 8, 200, 180, 170);
        var second = Fill(8, 8, 190, 175, 168);

        Assert.True(matcher.Compare(first, second) > 0.99);
    }

    [Fact(DisplayName = "模型比对能区分特征差异明显的图")]
    public void ModelDifferentFeaturesScoreLow()
    {
        var matcher = new ModelFaceMatcher(new FeatureSession(8, 8));

        var score = matcher.Compare(Fill(8, 8, 200, 200, 200), Fill(8, 8, 0, 0, 200));

        Assert.True(score < 0.7, $"特征差异明显时不应判为相似，实际 {score:F3}");
    }

    [Fact(DisplayName = "模型没有输出时给出明确异常")]
    public void ModelWithoutOutputThrows()
    {
        var matcher = new ModelFaceMatcher(new FeatureSession(8, 8, true));

        Assert.Throws<InvalidOperationException>(() => matcher.Compare(Fill(8, 8, 1, 2, 3), Fill(8, 8, 3, 2, 1)));
    }

    [Fact(DisplayName = "模型比对要求会话非空")]
    public void ModelRequiresSession()
    {
        Assert.Throws<ArgumentNullException>(() => new ModelFaceMatcher(null));
    }
}
