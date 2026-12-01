using NewLife.Imaging.Drawing;
using NewLife.Vision;
using NewLife.Vision.Ocr;
using Xunit;

namespace XUnitTest;

/// <summary>模板匹配文字识别测试：用内置点阵字体渲染文字，再走自研识别器还原</summary>
public class TemplateOcrRecognizerTests
{
    private static VisionImage RenderText(String text, Int32 scale = 4, Int32 spacing = 3)
    {
        var charWidth = BitmapFont.CharWidth * scale;
        var charHeight = BitmapFont.CharHeight * scale;
        var width = text.Length * (charWidth + spacing) + spacing * 2;
        var height = charHeight + spacing * 2;
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++) row[x] = 255;
        }

        var glyphs = BitmapFont.GlyphSource;
        for (var i = 0; i < text.Length; i++)
        {
            if (!glyphs.TryGetGlyph(text[i], out var glyph)) continue;

            var originX = spacing + i * (charWidth + spacing);
            for (var y = 0; y < glyph.Height; y++)
            {
                for (var x = 0; x < glyph.Width; x++)
                {
                    if (glyph.GetCoverage(x, y) < 128) continue;
                    for (var sy = 0; sy < scale; sy++)
                    {
                        var row = image.GetRowSpan(spacing + y * scale + sy);
                        for (var sx = 0; sx < scale; sx++) row[originX + x * scale + sx] = 0;
                    }
                }
            }
        }

        return image;
    }

    [Fact(DisplayName = "识别单行印刷体数字与字母")]
    public async Task RecognizesSingleLine()
    {
        const String text = "A2-2026";
        var result = await new TemplateOcrRecognizer().RecognizeAsync(RenderText(text));

        Assert.Equal(text, result.Text);
        Assert.Single(result.Regions);
        Assert.True(result.Regions[0].Score > 0.6);
    }

    [Fact(DisplayName = "识别多行文字并按行拼接")]
    public async Task RecognizesMultipleLines()
    {
        var first = RenderText("AB12");
        var second = RenderText("CD34");
        var width = Math.Max(first.Width, second.Width);
        var height = first.Height + second.Height;
        var image = VisionImage.Create(width, height, VisionPixelFormat.Gray8);
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < width; x++) row[x] = 255;
        }
        Copy(first, image, 0);
        Copy(second, image, first.Height);

        var result = await new TemplateOcrRecognizer().RecognizeAsync(image);

        Assert.Equal("AB12\nCD34", result.Text);
    }

    [Fact(DisplayName = "空白图像返回空文本")]
    public async Task HandlesBlankImage()
    {
        var image = VisionImage.Create(80, 40, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 0; x < image.Width; x++) row[x] = 255;
        }

        var result = await new TemplateOcrRecognizer().RecognizeAsync(image);

        Assert.Equal("", result.Text);
        Assert.Empty(result.Regions);
    }

    [Fact(DisplayName = "OCR 管线在识别器之上完成过滤与合并")]
    public async Task WorksWithPipeline()
    {
        var image = RenderText("X7");
        var result = await new OcrPipeline(new TemplateOcrRecognizer()).RecognizeAsync(image, new OcrOptions { MinScore = 0.5 });

        Assert.Equal("X7", result.Text);
        Assert.Equal("NewLife.Vision.Template", result.Provider);
    }

    [Fact(DisplayName = "限定字符集后数字与字母互不干扰")]
    public async Task HonorsCharset()
    {
        var image = RenderText("10");
        var recognizer = new TemplateOcrRecognizer { Charset = "0123456789" };
        var result = await recognizer.RecognizeAsync(image);

        Assert.Equal("10", result.Text);
    }

    [Fact(DisplayName = "限定最长边后仍能识别且坐标映射回原图")]
    public async Task HonorsMaxSideLength()
    {
        var image = RenderText("A2-2026");
        var result = await new TemplateOcrRecognizer().RecognizeAsync(image, new OcrOptions { MaxSideLength = 130 });

        Assert.Equal("A2-2026", result.Text);
        var region = Assert.Single(result.Regions);
        Assert.InRange(region.X, 0, image.Width);
        Assert.InRange(region.Y, 0, image.Height);
        Assert.True(region.Width <= image.Width && region.Height <= image.Height, $"区域 {region.Width}x{region.Height} 超出原图");
    }

    [Fact(DisplayName = "识别不到时返回空结果与分数，不抛异常")]
    public async Task ReturnsEmptyForUnreadableContent()
    {
        var image = VisionImage.Create(60, 30, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(128);
        for (var y = 5; y < 25; y++)
        {
            var row = image.GetRowSpan(y);
            for (var x = 5; x < 55; x += 3) row[x] = (Byte)(y % 2 == 0 ? 130 : 126);
        }

        var result = await new TemplateOcrRecognizer().RecognizeAsync(image);

        Assert.Empty(result.Regions);
        Assert.Equal("NewLife.Vision.Template", result.Provider);
    }

    [Fact(DisplayName = "按语言选择字符表，未注册的语言回退默认字符集")]
    public async Task RoutesByLanguage()
    {
        var image = RenderText("10");
        var recognizer = new TemplateOcrRecognizer();
        recognizer.Alphabets["digits"] = new OcrAlphabet("0123456789");

        var digits = await recognizer.RecognizeAsync(image, new OcrOptions { Language = "digits" });
        Assert.Equal("10", digits.Text);

        var fallback = await recognizer.RecognizeAsync(image, new OcrOptions { Language = "xx-YY" });
        Assert.Equal("10", fallback.Text);
    }

    [Fact(DisplayName = "语言按主标记前缀匹配到字符表")]
    public async Task RoutesByLanguagePrefix()
    {
        var image = RenderText("AB12");
        var recognizer = new TemplateOcrRecognizer();
        recognizer.Alphabets["zh"] = new OcrAlphabet("0123456789");

        var withAlphabet = await recognizer.RecognizeAsync(image, new OcrOptions { Language = "zh-CN" });
        var withoutAlphabet = await recognizer.RecognizeAsync(image);

        // 限定数字字符表后输出只剩数字，字母不会被当成字母返回
        Assert.All(withAlphabet.Text, ch => Assert.InRange(ch, '0', '9'));
        Assert.Equal(withoutAlphabet.Text.Length, withAlphabet.Text.Length);
        Assert.Equal("AB12", withoutAlphabet.Text);
    }

    [Fact(DisplayName = "字符表可带自己的字形来源")]
    public async Task UsesAlphabetGlyphSource()
    {
        var image = RenderSquareFont("5");
        var recognizer = new TemplateOcrRecognizer();
        recognizer.Alphabets["square"] = new OcrAlphabet("0123456789", new SquareGlyphSource());

        var result = await recognizer.RecognizeAsync(image, new OcrOptions { Language = "square" });

        Assert.Equal("5", result.Text);
    }

    /// <summary>用正方形笔画字体渲染文字，用于验证字形来源路由</summary>
    private static VisionImage RenderSquareFont(String text, Int32 scale = 4, Int32 spacing = 4)
    {
        var glyphs = new SquareGlyphSource();
        var charWidth = 8 * scale;
        var image = VisionImage.Create(text.Length * (charWidth + spacing) + spacing * 2, 8 * scale + spacing * 2, VisionPixelFormat.Gray8);
        for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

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

    /// <summary>正方形笔画字体：数字 0~9 用不同的方块布局表示，与内置点阵字体完全不同</summary>
    private sealed class SquareGlyphSource : IGlyphSource
    {
        public Int32 LineHeight => 8;

        public Boolean TryGetGlyph(Char ch, out BitmapGlyph glyph)
        {
            glyph = default;
            if (ch < '0' || ch > '9') return false;

            var coverage = new Byte[8 * 8];
            var digit = ch - '0';

            // 左、上两条边框作为公共基准，再用四个 2x2 方块按数字二进制编码区分
            for (var i = 0; i < 8; i++)
            {
                coverage[1 * 8 + i] = 255;
                coverage[i * 8 + 1] = 255;
            }

            Int32[] xs = [3, 5, 3, 5];
            Int32[] ys = [3, 3, 5, 5];
            for (var bit = 0; bit < 4; bit++)
            {
                if ((digit >> bit & 1) == 0) continue;

                for (var dy = 0; dy < 2; dy++)
                {
                    for (var dx = 0; dx < 2; dx++) coverage[(ys[bit] + dy) * 8 + xs[bit] + dx] = 255;
                }
            }

            glyph = new BitmapGlyph(8, 8, 8, coverage);
            return true;
        }
    }

    [Fact(DisplayName = "图像为空时抛出参数异常")]
    public async Task HandlesNullImage() => await Assert.ThrowsAsync<ArgumentNullException>(() => new TemplateOcrRecognizer().RecognizeAsync(null));

    private static void Copy(VisionImage source, VisionImage target, Int32 offsetY)
    {
        for (var y = 0; y < source.Height; y++)
        {
            var from = source.GetRowSpan(y);
            var to = target.GetRowSpan(offsetY + y);
            for (var x = 0; x < source.Width; x++) to[x] = from[x];
        }
    }
}
