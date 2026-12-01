using NewLife.Imaging.Codecs;
using NewLife.Vision;
using NewLife.Vision.Barcode;

// 纯托管条码示例：PNG 由 NewLife.Imaging 解码，条码由内置 ManagedBarcodeReader 识别，不依赖第三方条码库
var reader = new BarcodePipeline(new ManagedBarcodeReader());

var ok = true;
foreach (var (file, expected) in new[] { ("sample-qr.png", "https://newlifex.com/vision"), ("sample-code128.png", "A2-2026-0001") })
{
    var path = Path.Combine(AppContext.BaseDirectory, file);
    if (!File.Exists(path))
    {
        Console.WriteLine($"缺少示例图片：{path}");
        ok = false;
        continue;
    }

    // ImageCodecs 返回 ImageFrame，直接转成 VisionImage（零拷贝）
    var image = ImageCodecs.Decode(File.ReadAllBytes(path)).ToVisionImage();
    var results = reader.Read(image);
    Console.WriteLine($"{file}：{image.Width}x{image.Height} {image.Format}，识别 {results.Count} 个");

    foreach (var item in results)
    {
        Console.WriteLine($"  {item.Format} {item.Text} @({item.X},{item.Y}) {item.Width}x{item.Height}");
    }

    if (!results.Any(e => e.Text == expected)) ok = false;
}

return ok ? 0 : 1;
