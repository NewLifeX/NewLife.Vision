using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision;
using NewLife.Vision.Ocr;
using NewLife.Vision.Prep;

Console.WriteLine("===== NewLife.Vision OCR 示例 =====");

var recognizer = new TemplateOcrRecognizer();
Console.WriteLine($"引擎：{recognizer.ProviderName}");

// 用内置点阵字体合成一张标签图；真实场景替换为相机采集的图像即可
var image = RenderLabel("A2-2026");
var pipeline = new OcrPipeline(recognizer);
var result = await pipeline.RecognizeAsync(image, new OcrOptions { MinScore = 0.3 });
Console.WriteLine($"耗时：{result.Elapsed.TotalMilliseconds:F0} ms");
Console.WriteLine($"区域：{result.Regions.Count}");
Console.WriteLine($"文本：{result.Text}");
foreach (var region in result.Regions)
{
    Console.WriteLine($"  [{region.X},{region.Y} {region.Width}x{region.Height}] {region.Text} ({region.Score:F2})");
}

// 倾斜 10° 的标签直接识别会失败，经倾斜矫正后恢复
var tilted = ImageProcessor.Rotate(image.ToImageFrame(), 10, ImageColor.White).ToVisionImage();
var preprocess = new PreprocessPipeline().Add(new DeskewPreprocessor()).Process(tilted);
var fixedResult = await pipeline.RecognizeAsync(preprocess.Image);
Console.WriteLine();
Console.WriteLine($"倾斜矫正：{preprocess.Angle:+0.0;-0.0}°  文本：{fixedResult.Text}");

// 透视拍摄的标签：给定标注到的四个角点即可拉正
VisionPoint[] corners =
[
    new VisionPoint(0, 0),
    new VisionPoint(tilted.Width - 1, 0),
    new VisionPoint(tilted.Width - 1, tilted.Height - 1),
    new VisionPoint(0, tilted.Height - 1),
];
var warp = new PerspectivePreprocessor { Corners = corners, Width = tilted.Width, Height = tilted.Height };
var warped = warp.Process(tilted, new PreprocessContext());
Console.WriteLine($"透视矫正：{warped.Width}x{warped.Height}");

return 0;

static VisionImage RenderLabel(String text, Int32 scale = 4, Int32 spacing = 4)
{
    var charWidth = BitmapFont.CharWidth * scale;
    var charHeight = BitmapFont.CharHeight * scale;
    var image = VisionImage.Create(text.Length * (charWidth + spacing) + spacing * 2, charHeight + spacing * 2, VisionPixelFormat.Gray8);
    for (var y = 0; y < image.Height; y++) image.GetRowSpan(y).Fill(255);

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
