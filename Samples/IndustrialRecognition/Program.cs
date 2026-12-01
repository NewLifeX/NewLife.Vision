using System.Collections.Concurrent;
using System.Diagnostics;
using NewLife.Imaging.Codecs;
using NewLife.Video;
using NewLife.Video.Streaming;
using NewLife.Vision;
using NewLife.Vision.Barcode;
using NewLife.Vision.Ocr;

// 工业 A2 闭环示例：合成一帧或接入 RTSP 摄像头 → 转视觉图像 → 条码与 OCR 并行识别 → 聚合输出
Console.WriteLine("===== 工业识别示例：VideoFrame → VisionImage → 条码/OCR =====");

var url = args.Length > 0 ? args[0] : null;
if (!String.IsNullOrEmpty(url) && (url.StartsWith("rtsp", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http", StringComparison.OrdinalIgnoreCase)))
{
    return await RunCameraAsync(url);
}

const Int32 width = 320;
const Int32 height = 240;
var frame = VideoFrame.Create(width, height, VideoTypes.BGRA32);
for (var i = 0; i < frame.Data.Length; i++)
{
    frame.Data[i] = 255;
}

// 用 NewLife.Imaging 解码随示例分发的二维码图片，再画到视频帧左上角，模拟工业相机拍到的工件标签
var qrPath = Path.Combine(AppContext.BaseDirectory, "sample-qr.png");
var qrFrame = ImageCodecs.Decode(File.ReadAllBytes(qrPath));
var qr = qrFrame.ToVisionImage();
for (var y = 0; y < qr.Height; y++)
{
    var source = qr.GetRowSpan(y);
    var target = frame.Data;
    for (var x = 0; x < qr.Width; x++)
    {
        var value = source[x * qr.BytesPerPixel];
        var index = ((20 + y) * width + (20 + x)) * 4;
        target[index] = value;
        target[index + 1] = value;
        target[index + 2] = value;
        target[index + 3] = 255;
    }
}

var image = ToVisionImage(frame);

// 在工件标签下方打印一行文字，验证纯托管 OCR 的端到端链路
DrawText(frame.Data, width, height, 20, 160, "A2-2026", 2);

image = ToVisionImage(frame);
Console.WriteLine($"图像：{image.Width}x{image.Height} {image.Format} stride={image.Stride}");

var sw = Stopwatch.StartNew();
var barcodes = new BarcodePipeline(new ManagedBarcodeReader()).Read(image);
Console.WriteLine($"条码：{barcodes.Count} 个");
foreach (var item in barcodes)
{
    Console.WriteLine($"  {item.Format} {item.Text} @({item.X},{item.Y}) {item.Width}x{item.Height}");
}

IList<TextRegion> regions = [];
var text = "";
var provider = "NewLife.Vision";
var recognizer = new TemplateOcrRecognizer();
var ocr = await new OcrPipeline(recognizer).RecognizeAsync(image);
regions = ocr.Regions;
text = ocr.Text;
provider += " + " + ocr.Provider;
Console.WriteLine($"OCR 区域：{regions.Count}");
sw.Stop();

var result = new VisionResult
{
    Text = text,
    Regions = regions,
    Barcodes = barcodes,
    Elapsed = sw.Elapsed,
    Provider = provider,
};

Console.WriteLine("===== 聚合结果 =====");
Console.WriteLine($"引擎：{result.Provider}");
Console.WriteLine($"耗时：{result.Elapsed.TotalMilliseconds:F0} ms");
Console.WriteLine($"条码数：{result.Barcodes.Count}，文字区域：{result.Regions.Count}");
Console.WriteLine($"文本：{result.Text}");

// 用内置点阵字体把文字画进 BGRA 帧，模拟工件上打印的编号
static void DrawText(Byte[] target, Int32 width, Int32 height, Int32 left, Int32 top, String text, Int32 scale)
{
    var glyphs = NewLife.Imaging.Drawing.BitmapFont.GlyphSource;
    var charWidth = NewLife.Imaging.Drawing.BitmapFont.CharWidth * scale;
    for (var i = 0; i < text.Length; i++)
    {
        if (!glyphs.TryGetGlyph(text[i], out var glyph)) continue;

        var originX = left + i * (charWidth + scale);
        for (var gy = 0; gy < glyph.Height; gy++)
        {
            for (var gx = 0; gx < glyph.Width; gx++)
            {
                if (glyph.GetCoverage(gx, gy) < 128) continue;
                for (var sy = 0; sy < scale; sy++)
                {
                    var y = top + gy * scale + sy;
                    if (y < 0 || y >= height) continue;
                    for (var sx = 0; sx < scale; sx++)
                    {
                        var x = originX + gx * scale + sx;
                        if (x < 0 || x >= width) continue;
                        var index = (y * width + x) * 4;
                        target[index] = 0;
                        target[index + 1] = 0;
                        target[index + 2] = 0;
                        target[index + 3] = 255;
                    }
                }
            }
        }
    }
}

// Vision 只认像素缓冲区，不依赖 NewLife.Video；视频帧转换放在应用侧，并复制数据避免上游复用缓冲区
static VisionImage ToVisionImage(VideoFrame frame)
{
    var format = frame.PixelFormat switch
    {
        VideoTypes.BGRA32 => VisionPixelFormat.Bgra32,
        VideoTypes.RGBA32 => VisionPixelFormat.Rgba32,
        VideoTypes.BGR24 => VisionPixelFormat.Bgr24,
        VideoTypes.RGB24 => VisionPixelFormat.Rgb24,
        VideoTypes.GRAY8 => VisionPixelFormat.Gray8,
        _ => throw new NotSupportedException($"不支持的视频像素格式 {frame.PixelFormat}，请先使用 ColorSpaceConverter 转换为 RGB24/BGRA32"),
    };

    var bytesPerPixel = format.GetBytesPerPixel();
    var size = frame.Width * bytesPerPixel * frame.Height;
    var data = new Byte[size];
    Buffer.BlockCopy(frame.Data, 0, data, 0, size);
    return new VisionImage(data, 0, frame.Width, frame.Height, frame.Width * bytesPerPixel, format);
}

static async Task<Int32> RunCameraAsync(String url)
{
    Console.WriteLine($"摄像头源：{url}");
    var recognizer = new TemplateOcrRecognizer();

    using var player = new FfmpegPlayer("-rtsp_transport tcp");
    var queue = new ConcurrentQueue<VideoFrame>();
    player.FrameDecoded += (s, f) =>
    {
        if (queue.Count < 4) queue.Enqueue(f);
    };

    try
    {
        player.Open(url);
        player.Play();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"启动摄像头失败：{ex.Message}");
        Console.WriteLine("请确认已安装 FFmpeg（可用 NewLife.Video 的 FFmpegSetup 自动下载）。");
        return 2;
    }

    var deadline = DateTime.UtcNow.AddSeconds(30);
    var processed = 0;
    var success = 0;
    while (DateTime.UtcNow < deadline && processed < 10)
    {
        if (!queue.TryDequeue(out var frame))
        {
            Thread.Sleep(50);
            continue;
        }

        var image = ToVisionImage(frame);
        var sw = Stopwatch.StartNew();
        var barcodes = new BarcodePipeline(new ManagedBarcodeReader()).Read(image);
        IList<TextRegion> regions = [];
        var text = "";
        var ocr = await new OcrPipeline(recognizer).RecognizeAsync(image);
        regions = ocr.Regions;
        text = ocr.Text;
        sw.Stop();

        processed++;
        if (barcodes.Count > 0 || regions.Count > 0) success++;
        Console.WriteLine($"#{processed} {image.Width}x{image.Height} 条码={barcodes.Count} 区域={regions.Count} 耗时={sw.Elapsed.TotalMilliseconds:F0}ms");
        foreach (var item in barcodes)
        {
            Console.WriteLine($"  {item.Format} {item.Text}");
        }
        if (!String.IsNullOrEmpty(text)) Console.WriteLine($"  文本：{text}");
    }

    player.Stop();
    Console.WriteLine($"处理 {processed} 帧，命中 {success} 帧");
    return processed > 0 ? 0 : 2;
}

return result.Barcodes.Count > 0 ? 0 : 1;
