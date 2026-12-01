using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Match;
using Xunit;

namespace XUnitTest;

/// <summary>特征点配准测试：同图、旋转、缩放的模板都应被配准回原位</summary>
public class FeatureRegistrationTests
{
    /// <summary>画一张带丰富角点的随机方块图案</summary>
    private static VisionImage CreatePattern(Int32 width, Int32 height)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        var random = new Random(20261201);
        const Int32 block = 6;
        for (var by = 0; by * block < height; by++)
        {
            for (var bx = 0; bx * block < width; bx++)
            {
                var value = (Byte)random.Next(0, 256);
                for (var y = 0; y < block && by * block + y < height; y++)
                {
                    var row = image.GetRowSpan(by * block + y);
                    for (var x = 0; x < block && bx * block + x < width; x++) row[bx * block + x] = value;
                }
            }
        }

        return image;
    }

    private static VisionImage Paste(VisionImage source, Int32 canvasWidth, Int32 canvasHeight, Int32 offsetX, Int32 offsetY)
    {
        var canvas = VisionImage.Create(canvasWidth, canvasHeight, VisionPixelFormat.Gray8);
        for (var y = 0; y < canvasHeight; y++) canvas.GetRowSpan(y).Fill(128);

        for (var y = 0; y < source.Height && offsetY + y < canvasHeight; y++)
        {
            var row = source.GetRowSpan(y);
            var target = canvas.GetRowSpan(offsetY + y);
            for (var x = 0; x < source.Width && offsetX + x < canvasWidth; x++) target[offsetX + x] = row[x];
        }

        return canvas;
    }

    [Fact(DisplayName = "原样贴到画布上的模板能被精确配准")]
    public void RegistersSameSizeTemplate()
    {
        var template = CreatePattern(60, 60);
        var canvas = Paste(template, 200, 160, 70, 50);

        var result = new FeatureRegistrar().Register(canvas, template);

        Assert.True(result.Success, $"内点 {result.Inliers}/{result.Matches}");
        Assert.True(result.Inliers >= 8);
        Assert.InRange(result.Quad[0].X, 68, 72);
        Assert.InRange(result.Quad[0].Y, 48, 52);
        Assert.InRange(result.Quad[2].X, 127, 132);
        Assert.InRange(result.Quad[2].Y, 107, 112);
        // 小模板四角外推会放大噪声，容差放到 5 度
        Assert.InRange(Math.Abs(result.Angle), 0, 5);
    }

    [Fact(DisplayName = "旋转 25 度的模板能被配准并估出角度")]
    public void RegistersRotatedTemplate()
    {
        var template = CreatePattern(70, 70);
        var rotated = ImageProcessor.Rotate(template.ToImageFrame(), 25, ImageColor.FromRgb(128, 128, 128)).ToVisionImage();
        var canvas = Paste(rotated, 220, 200, 60, 60);

        var result = new FeatureRegistrar().Register(canvas, template);

        Assert.True(result.Success, $"内点 {result.Inliers}/{result.Matches}");
        Assert.InRange(Math.Abs(result.Angle), 20, 30);
    }

    [Fact(DisplayName = "放大 1.4 倍的模板能被配准且四边形边长变大")]
    public void RegistersScaledTemplate()
    {
        var template = CreatePattern(50, 50);
        var scaled = ImageProcessor.Resize(template.ToImageFrame(), 70, 70, ImageResizeMode.Bilinear).ToVisionImage();
        var canvas = Paste(scaled, 220, 200, 50, 40);

        var result = new FeatureRegistrar { Scales = [0.9, 1, 1.25, 1.4, 1.6] }.Register(canvas, template);

        Assert.True(result.Success, $"内点 {result.Inliers}/{result.Matches}");
        var width = Math.Sqrt(Math.Pow(result.Quad[1].X - result.Quad[0].X, 2) + Math.Pow(result.Quad[1].Y - result.Quad[0].Y, 2));
        Assert.InRange(width, 65, 76);
    }

    [Fact(DisplayName = "目标图里没有模板时配准失败而不是抛异常")]
    public void FailsWhenTemplateMissing()
    {
        var template = CreatePattern(50, 50);
        var canvas = VisionImage.Create(160, 120, VisionPixelFormat.Gray8);
        for (var y = 0; y < canvas.Height; y++) canvas.GetRowSpan(y).Fill(200);

        var result = new FeatureRegistrar().Register(canvas, template);

        Assert.False(result.Success);
        Assert.Null(result.Homography);
    }

    [Fact(DisplayName = "契约接口返回四边形外接矩形")]
    public void WorksAsTemplateMatcher()
    {
        var template = CreatePattern(60, 60);
        var canvas = Paste(template, 200, 160, 70, 50);

        var results = new FeatureRegistrar().Match(canvas, template);

        var hit = Assert.Single(results);
        Assert.InRange(hit.X, 66, 74);
        Assert.InRange(hit.Y, 46, 54);
        Assert.InRange(hit.Width, 56, 64);
        Assert.True(hit.Score > 0.5, $"内点比例 {hit.Score:F2}");
    }

    [Fact(DisplayName = "空图像抛出参数异常")]
    public void RejectsNullImages()
    {
        var registrar = new FeatureRegistrar();
        var image = CreatePattern(40, 40);

        Assert.Throws<ArgumentNullException>(() => registrar.Register(null, image));
        Assert.Throws<ArgumentNullException>(() => registrar.Register(image, null));
    }
}
