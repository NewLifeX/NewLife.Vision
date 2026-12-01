using NewLife.Imaging.Codecs;
using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Ocr;
using NewLife.Vision.Prep;
using Xunit;

namespace XUnitTest;

/// <summary>预处理与几何矫正测试：灰度/二值/对比度/缩放/裁剪，倾斜与透视矫正后文字应可识别</summary>
public class PreprocessTests
{
    #region 辅助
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

    /// <summary>把图像按梯形逐行横向缩放，模拟透视拍摄</summary>
    private static VisionImage MakeTrapezoid(VisionImage source, Int32 width, Int32 height, Double topLeft, Double topRight, Double bottomLeft, Double bottomRight)
    {
        var target = VisionImage.Create(width, height, source.Format);
        for (var y = 0; y < height; y++) target.GetRowSpan(y).Fill(255);

        var bytesPerPixel = source.BytesPerPixel;
        for (var y = 0; y < height; y++)
        {
            var ratio = height <= 1 ? 0.0 : (Double)y / (height - 1);
            var left = topLeft + (bottomLeft - topLeft) * ratio;
            var right = topRight + (bottomRight - topRight) * ratio;
            var span = right - left;
            if (span <= 0) continue;

            var sourceY = Math.Min(source.Height - 1, (Int32)((Double)y / height * source.Height));
            var sourceRow = source.GetRowSpan(sourceY);
            var targetRow = target.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var position = (x - left) / span;
                if (position < 0 || position >= 1) continue;

                var sourceX = Math.Min(source.Width - 1, (Int32)(position * source.Width));
                for (var i = 0; i < bytesPerPixel; i++) targetRow[x * bytesPerPixel + i] = sourceRow[sourceX * bytesPerPixel + i];
            }
        }

        return target;
    }
    #endregion

    [Fact(DisplayName = "灰度化把彩色图转成单通道灰度")]
    public void ConvertsToGrayscale()
    {
        var image = VisionImage.Create(2, 1, VisionPixelFormat.Bgr24);
        var row = image.GetRowSpan(0);
        row[0] = 0;
        row[1] = 0;
        row[2] = 255;
        row[3] = 255;
        row[4] = 0;
        row[5] = 0;

        var result = new GrayscalePreprocessor().Process(image, new PreprocessContext());

        Assert.Equal(VisionPixelFormat.Gray8, result.Format);
        Assert.Equal(2, result.Width);
        // Imaging 按 BT.601 亮度公式：0.299R + 0.587G + 0.114B
        Assert.Equal(76, result.GetRowSpan(0)[0]);
        Assert.Equal(29, result.GetRowSpan(0)[1]);
    }

    [Fact(DisplayName = "灰度图再次灰度化时不做拷贝")]
    public void SkipsGrayscaleForGrayInput()
    {
        var image = Fill(4, 4, 128);
        var result = new GrayscalePreprocessor().Process(image, new PreprocessContext());

        Assert.Same(image, result);
    }

    [Fact(DisplayName = "Otsu 二值化把双峰图分成黑白并回写阈值")]
    public void BinarizesWithOtsu()
    {
        var image = Fill(10, 10, 10);
        for (var x = 5; x < 10; x++)
        {
            for (var y = 0; y < 10; y++) image.GetRowSpan(y)[x] = 240;
        }

        var context = new PreprocessContext();
        var result = new BinarizePreprocessor().Process(image, context);

        Assert.InRange(context.Threshold, 10, 240);
        Assert.Equal(0, result.GetRowSpan(0)[0]);
        Assert.Equal(255, result.GetRowSpan(0)[9]);
    }

    [Fact(DisplayName = "对比度拉伸把偏暗图像拉到全区间")]
    public void StretchesContrast()
    {
        var image = Fill(8, 8, 90);
        for (var x = 4; x < 8; x++)
        {
            for (var y = 0; y < 8; y++) image.GetRowSpan(y)[x] = 150;
        }

        var result = new ContrastPreprocessor().Process(image, new PreprocessContext());

        Assert.Equal(0, result.GetRowSpan(0)[0]);
        Assert.Equal(255, result.GetRowSpan(0)[7]);
    }

    [Fact(DisplayName = "缩放按最长边等比缩小并累计比例")]
    public void ResizesByMaxSide()
    {
        var image = Fill(400, 200, 128);
        var context = new PreprocessContext();
        var result = new ResizePreprocessor { MaxSide = 100 }.Process(image, context);

        Assert.Equal(100, result.Width);
        Assert.Equal(50, result.Height);
        Assert.InRange(context.Scale, 0.249, 0.251);
    }

    [Fact(DisplayName = "缩放不放大且未超限时原样返回")]
    public void KeepsSmallImageOnResize()
    {
        var image = Fill(80, 40, 128);
        var result = new ResizePreprocessor { MaxSide = 100 }.Process(image, new PreprocessContext());

        Assert.Same(image, result);
    }

    [Fact(DisplayName = "ROI 裁剪取出指定区域并对越界区域报错")]
    public void CropsRegion()
    {
        var image = Fill(20, 10, 255);
        for (var y = 2; y < 5; y++)
        {
            for (var x = 3; x < 8; x++) image.GetRowSpan(y)[x] = 0;
        }

        var cropped = new CropPreprocessor { X = 3, Y = 2, Width = 5, Height = 3 }.Process(image, new PreprocessContext());
        Assert.Equal(5, cropped.Width);
        Assert.Equal(3, cropped.Height);
        Assert.Equal(0, cropped.GetRowSpan(0)[0]);

        var step = new CropPreprocessor { X = 100, Y = 100, Width = 5, Height = 5 };
        Assert.Throws<ArgumentOutOfRangeException>(() => step.Process(image, new PreprocessContext()));
    }

    [Fact(DisplayName = "倾斜矫正估回旋转角并让文字可识别")]
    public async Task DeskewsRotatedText()
    {
        var text = RenderText("A2-2026");
        var rotated = ImageProcessor.Rotate(text.ToImageFrame(), 8, ImageColor.White).ToVisionImage();

        var recognizer = new TemplateOcrRecognizer();
        var raw = await recognizer.RecognizeAsync(rotated);
        Assert.NotEqual("A2-2026", raw.Text);

        var result = new PreprocessPipeline().Add(new DeskewPreprocessor()).Process(rotated);
        Assert.InRange(result.Angle, 7.0, 9.0);

        var fixedText = await recognizer.RecognizeAsync(result.Image);
        Assert.Equal("A2-2026", fixedText.Text);
    }

    [Fact(DisplayName = "水平文字不会被误旋转")]
    public void KeepsLevelTextStraight()
    {
        var image = RenderText("X7");
        var step = new DeskewPreprocessor();

        var angle = step.Estimate(image);

        Assert.InRange(angle, -0.5, 0.5);
        Assert.Same(image, step.Process(image, new PreprocessContext()));
    }

    [Fact(DisplayName = "透视矫正把梯形文字拉正后可识别")]
    public async Task CorrectsPerspective()
    {
        var source = RenderText("A2-2026");
        const Int32 width = 300;
        var height = source.Height;
        const Double topLeft = 20;
        const Double topRight = 280;
        const Double bottomLeft = 60;
        const Double bottomRight = 240;
        var skewed = MakeTrapezoid(source, width, height, topLeft, topRight, bottomLeft, bottomRight);

        VisionPoint[] corners =
        [
            new VisionPoint(topLeft, 0),
            new VisionPoint(topRight, 0),
            new VisionPoint(bottomRight, height - 1),
            new VisionPoint(bottomLeft, height - 1),
        ];
        // 透视矫正的输出比例是一种选择，调用方按原始纸面比例指定宽高最稳妥
        var step = new PerspectivePreprocessor { Corners = corners, Width = source.Width, Height = source.Height };

        var recognizer = new TemplateOcrRecognizer();
        var raw = await recognizer.RecognizeAsync(skewed);
        Assert.NotEqual("A2-2026", raw.Text);

        var context = new PreprocessContext();
        var corrected = step.Process(skewed, context);
        Assert.Equal(source.Width, corrected.Width);
        Assert.Equal(source.Height, corrected.Height);

        var fixedText = await recognizer.RecognizeAsync(corrected);
        Assert.Equal("A2-2026", fixedText.Text);
    }

    [Fact(DisplayName = "透视矫正未指定尺寸时按四边形边长估算输出")]
    public void DerivesPerspectiveSize()
    {
        const Int32 width = 300;
        const Int32 height = 40;
        const Double topLeft = 20;
        const Double topRight = 280;
        const Double bottomLeft = 60;
        const Double bottomRight = 240;
        var image = Fill(width, height, 255);

        VisionPoint[] corners =
        [
            new VisionPoint(topLeft, 0),
            new VisionPoint(topRight, 0),
            new VisionPoint(bottomRight, height - 1),
            new VisionPoint(bottomLeft, height - 1),
        ];

        var result = new PerspectivePreprocessor { Corners = corners }.Process(image, new PreprocessContext());

        // 宽度取上下边平均：(260 + 180) / 2 = 220；高度取倾斜边长度：sqrt(40² + 39²) ≈ 56
        Assert.InRange(result.Width, 219, 221);
        Assert.InRange(result.Height, 55, 57);
    }

    [Fact(DisplayName = "透视矫正缺少四个角点时给出参数错误")]
    public void RejectsIncompleteCorners()
    {
        var image = Fill(10, 10, 255);
        var step = new PerspectivePreprocessor { Corners = [new VisionPoint(0, 0)] };

        Assert.Throws<ArgumentException>(() => step.Process(image, new PreprocessContext()));
    }

    [Fact(DisplayName = "OCR 预设链走灰度与缩放并记录步骤")]
    public void RunsOcrPreset()
    {
        var image = VisionImage.Create(2400, 1200, VisionPixelFormat.Bgr24);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(200);

        var result = PreprocessPipeline.CreateOcr().Process(image);

        Assert.Equal(VisionPixelFormat.Gray8, result.Image.Format);
        Assert.Equal(2000, result.Image.Width);
        Assert.Equal(1000, result.Image.Height);
        Assert.Equal(["Grayscale", "Contrast", "Resize"], result.Steps);
        Assert.InRange(result.Scale, 0.833, 0.834);
    }

    [Fact(DisplayName = "条码预设链只做灰度与缩放")]
    public void RunsBarcodePreset()
    {
        var image = VisionImage.Create(320, 240, VisionPixelFormat.Rgb24);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

        var result = PreprocessPipeline.CreateBarcode().Process(image);

        Assert.Equal(["Grayscale", "Resize"], result.Steps);
        Assert.Equal(320, result.Image.Width);
    }

    [Fact(DisplayName = "管线与步骤收到空图像时抛出参数异常")]
    public void RejectsNullImage()
    {
        Assert.Throws<ArgumentNullException>(() => new PreprocessPipeline().Process(null));
        Assert.Throws<ArgumentNullException>(() => new GrayscalePreprocessor().Process(null, new PreprocessContext()));
        Assert.Throws<ArgumentNullException>(() => new PreprocessPipeline().Add(null));
    }
}
