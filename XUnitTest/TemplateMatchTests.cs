using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Match;
using Xunit;

namespace XUnitTest;

/// <summary>模板匹配测试：同一模板在原位、缩放与旋转后仍能定位</summary>
public class TemplateMatchTests
{
    private static VisionImage CreateCanvas(Int32 width, Int32 height, Byte background = 255)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(background);
        return image;
    }

    /// <summary>画一个不对称图案，便于区分旋转与镜像</summary>
    private static void DrawMark(VisionImage image, Int32 left, Int32 top, Int32 size)
    {
        var half = size / 2;
        for (var y = 0; y < size; y++)
        {
            var row = image.GetRowSpan(top + y);
            for (var x = 0; x < size; x++)
            {
                var inBlock = x < half && y < half;
                var inBar = y >= half && x >= half / 2 && x < half + half / 2;
                var onEdge = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                if (inBlock || inBar || onEdge) row[left + x] = 0;
            }
        }
    }

    private static VisionImage Crop(VisionImage image, Int32 left, Int32 top, Int32 width, Int32 height)
    {
        var crop = VisionImage.Create(width, height, image.Format);
        for (var y = 0; y < height; y++)
        {
            var source = image.GetRowSpan(top + y);
            var target = crop.GetRowSpan(y);
            for (var x = 0; x < width; x++) target[x] = source[left + x];
        }

        return crop;
    }

    [Fact(DisplayName = "同尺寸模板在原位命中且分数接近 1")]
    public void FindsTemplateAtOriginalPosition()
    {
        var image = CreateCanvas(120, 80);
        DrawMark(image, 40, 25, 20);
        var template = Crop(image, 40, 25, 20, 20);

        var results = new CrossCorrelationMatcher().Match(image, template);

        var best = Assert.Single(results);
        Assert.Equal(40, best.X);
        Assert.Equal(25, best.Y);
        Assert.Equal(20, best.Width);
        Assert.True(best.Score > 0.99, $"分数 {best.Score:F3}");
        Assert.Equal(50, best.CenterX, 3);
        Assert.Equal(35, best.CenterY, 3);
    }

    [Fact(DisplayName = "源图中没有模板时返回空结果")]
    public void ReturnsEmptyWhenMissing()
    {
        var image = CreateCanvas(120, 80);
        var template = CreateCanvas(20, 20);
        DrawMark(template, 0, 0, 20);

        var results = new CrossCorrelationMatcher().Match(image, template, new MatchOptions { MinScore = 0.8 });

        Assert.Empty(results);
    }

    [Fact(DisplayName = "多处出现同名模板时可返回多个不重叠结果")]
    public void FindsMultipleInstances()
    {
        var image = CreateCanvas(160, 60);
        DrawMark(image, 10, 10, 20);
        DrawMark(image, 120, 20, 20);
        var template = Crop(image, 10, 10, 20, 20);

        var results = new CrossCorrelationMatcher().Match(image, template, new MatchOptions { MaxResults = 2 });

        Assert.Equal(2, results.Count);
        Assert.Equal(10, results[0].X);
        Assert.Equal(120, results[1].X);
    }

    [Fact(DisplayName = "模板被放大 1.5 倍后仍能按尺度搜索命中")]
    public void FindsScaledTemplate()
    {
        var source = CreateCanvas(40, 40);
        DrawMark(source, 5, 5, 20);
        var big = ImageProcessor.Resize(source.ToImageFrame(), 60, 60, ImageResizeMode.Bilinear).ToVisionImage();

        var image = CreateCanvas(200, 120);
        for (var y = 0; y < big.Height; y++)
        {
            var row = big.GetRowSpan(y);
            var target = image.GetRowSpan(60 + y);
            for (var x = 0; x < big.Width; x++) target[70 + x] = row[x];
        }
        var template = Crop(source, 5, 5, 20, 20);

        var results = new CrossCorrelationMatcher().Match(image, template, new MatchOptions { Scales = [1, 1.5], MaxResults = 1 });

        var best = Assert.Single(results);
        Assert.Equal(1.5, best.Scale, 3);
        Assert.InRange(best.CenterX, 90, 96);
        Assert.InRange(best.CenterY, 80, 86);
    }

    [Fact(DisplayName = "模板旋转后能按角度搜索命中")]
    public void FindsRotatedTemplate()
    {
        var source = CreateCanvas(40, 40);
        DrawMark(source, 10, 10, 20);
        var rotated = ImageProcessor.Rotate(source.ToImageFrame(), 30, ImageColor.White).ToVisionImage();

        var image = CreateCanvas(160, 160);
        var offsetX = 60;
        var offsetY = 60;
        for (var y = 0; y < rotated.Height; y++)
        {
            var row = rotated.GetRowSpan(y);
            var target = image.GetRowSpan(offsetY + y);
            for (var x = 0; x < rotated.Width; x++) target[offsetX + x] = row[x];
        }
        var template = Crop(source, 10, 10, 20, 20);

        var straight = new CrossCorrelationMatcher().Match(image, template, new MatchOptions { MinScore = 0.9 });
        Assert.Empty(straight);

        var results = new CrossCorrelationMatcher().Match(image, template, new MatchOptions { Angles = [0, 30], MinScore = 0.8 });
        var best = Assert.Single(results);
        Assert.Equal(30, best.Angle, 3);
        Assert.InRange(best.CenterX, 70, 90);
        Assert.InRange(best.CenterY, 70, 90);
    }

    [Fact(DisplayName = "模板大于源图或为纯色时给出参数错误")]
    public void RejectsInvalidInput()
    {
        var matcher = new CrossCorrelationMatcher();
        var image = CreateCanvas(40, 30);
        var big = CreateCanvas(60, 60);

        Assert.Throws<ArgumentNullException>(() => matcher.Match(null, image));
        Assert.Throws<ArgumentNullException>(() => matcher.Match(image, null));
        Assert.Throws<ArgumentException>(() => matcher.Match(image, big));

        var solid = CreateCanvas(10, 10);
        Assert.Throws<ArgumentException>(() => matcher.Match(image, solid));
    }
}
