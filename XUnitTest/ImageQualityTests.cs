using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Quality;
using Xunit;

namespace XUnitTest;

/// <summary>图像质量评估测试：清晰度、亮度、对比度、曝光比例与可识别判定</summary>
public class ImageQualityTests
{
    private static VisionImage RenderText(String text, Int32 scale = 4, Int32 spacing = 4)
    {
        var charWidth = BitmapFont.CharWidth * scale;
        var charHeight = BitmapFont.CharHeight * scale;
        var width = text.Length * (charWidth + spacing) + spacing * 2;
        var height = charHeight + spacing * 2;
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(255);

        var glyphs = BitmapFont.GlyphSource;
        for (var i = 0; i < text.Length; i++)
        {
            if (!glyphs.TryGetGlyph(text[i], out var glyph)) continue;

            var originX = spacing + i * (charWidth + spacing);
            for (var gy = 0; gy < glyph.Height; gy++)
            {
                for (var gx = 0; gx < glyph.Width; gx++)
                {
                    if (glyph.GetCoverage(gx, gy) < 128) continue;
                    for (var sy = 0; sy < scale; sy++)
                    {
                        var row = image.GetRowSpan(spacing + gy * scale + sy);
                        for (var sx = 0; sx < scale; sx++) row[originX + gx * scale + sx] = 0;
                    }
                }
            }
        }

        return image;
    }

    private static VisionImage Fill(Int32 width, Int32 height, Byte value)
    {
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++) image.GetRowSpan(y).Fill(value);
        return image;
    }

    [Fact(DisplayName = "清晰图像的指标与判定可通过")]
    public void AcceptsSharpImage()
    {
        var image = RenderText("A2-2026");

        var verdict = new ImageQualityAssessor().Assess(image);

        Assert.True(verdict.IsAcceptable, $"命中问题：{verdict.Issues}");
        Assert.Equal(QualityIssues.None, verdict.Issues);
        Assert.True(verdict.Quality.Sharpness > 100, $"清晰度 {verdict.Quality.Sharpness:F0}");
        Assert.InRange(verdict.Quality.Brightness, 180, 255);
    }

    [Fact(DisplayName = "模糊图像的清晰度显著低于原图")]
    public void DetectsBlur()
    {
        var sharp = RenderText("A2-2026");
        var blurred = ImageProcessor.GaussianBlur(sharp.ToImageFrame(), 3).ToVisionImage();

        var assessor = new ImageQualityAssessor();
        var sharpQuality = assessor.Measure(sharp);
        var blurredQuality = assessor.Measure(blurred);

        Assert.True(blurredQuality.Sharpness < sharpQuality.Sharpness / 4, $"模糊 {blurredQuality.Sharpness:F0} 原图 {sharpQuality.Sharpness:F0}");
    }

    [Fact(DisplayName = "全黑图像判定为偏暗且欠曝")]
    public void DetectsDarkImage()
    {
        var image = Fill(40, 20, 0);

        var verdict = new ImageQualityAssessor { MaxUnderexposedRatio = 0.6 }.Assess(image);

        Assert.False(verdict.IsAcceptable);
        Assert.True(verdict.Issues.HasFlag(QualityIssues.TooDark));
        Assert.True(verdict.Issues.HasFlag(QualityIssues.Underexposed));
        Assert.Equal(0, verdict.Quality.Brightness);
    }

    [Fact(DisplayName = "全白图像判定为偏亮且过曝")]
    public void DetectsBrightImage()
    {
        var image = Fill(40, 20, 255);

        var verdict = new ImageQualityAssessor { MaxOverexposedRatio = 0.4 }.Assess(image);

        Assert.False(verdict.IsAcceptable);
        Assert.True(verdict.Issues.HasFlag(QualityIssues.TooBright));
        Assert.True(verdict.Issues.HasFlag(QualityIssues.Overexposed));
        Assert.Equal(1, verdict.Quality.OverexposedRatio, 3);
    }

    [Fact(DisplayName = "白底标签大面积是白，不因曝光比例被误判")]
    public void KeepsWhiteBackgroundDocument()
    {
        var image = RenderText("A2-2026");

        var verdict = new ImageQualityAssessor().Assess(image);

        Assert.True(verdict.Quality.OverexposedRatio > 0.5, $"过曝比例 {verdict.Quality.OverexposedRatio:F2}");
        Assert.False(verdict.Issues.HasFlag(QualityIssues.Overexposed));
        Assert.True(verdict.IsAcceptable, $"命中问题：{verdict.Issues}");
    }

    [Fact(DisplayName = "纯色图像对比度为零并判为对比度不足")]
    public void DetectsLowContrast()
    {
        var image = Fill(30, 30, 128);

        var verdict = new ImageQualityAssessor().Assess(image);

        Assert.Equal(0, verdict.Quality.Contrast, 3);
        Assert.True(verdict.Issues.HasFlag(QualityIssues.LowContrast));
    }

    [Fact(DisplayName = "阈值可调，放宽后同一张图可通过")]
    public void HonorsThresholds()
    {
        var image = Fill(30, 30, 128);

        var verdict = new ImageQualityAssessor { MinSharpness = 0, MinContrast = 0 }.Assess(image);

        Assert.True(verdict.IsAcceptable, $"命中问题：{verdict.Issues}");
    }

    [Fact(DisplayName = "空图像抛出参数异常")]
    public void RejectsNullImage()
    {
        var assessor = new ImageQualityAssessor();

        Assert.Throws<ArgumentNullException>(() => assessor.Measure(null));
        Assert.Throws<ArgumentNullException>(() => assessor.Assess(null));
    }
}
