using NewLife.Vision.Barcode.Internal;
using NewLife.Vision.Internal;
using NewLife.Vision.Measure;

namespace NewLife.Vision.Barcode;

/// <summary>纯托管条码读取器</summary>
/// <remarks>
/// 内置 Code128、Code39、Code93、EAN-13、EAN-8、UPC-A 与 QR 码的完整解码实现，不依赖任何第三方条码库。
/// 一维码按扫描线解码，QR 码按定位图案与模块网格解码，像素数据统一转灰度后用 Otsu 二值化。
/// </remarks>
public sealed class ManagedBarcodeReader : IBarcodeReader
{
    #region 属性
    /// <summary>引擎名称</summary>
    public String ProviderName => "NewLife.Vision";
    #endregion

    #region 方法
    /// <summary>读取图像中的条码</summary>
    /// <param name="image">待解码图像</param>
    /// <param name="options">解码选项，为空时解码全部内置码制</param>
    /// <returns>解码结果列表，未找到时返回空列表</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<BarcodeResult> Read(VisionImage image, BarcodeOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var gray = GrayFrame.FromImage(image);
        var results = new List<BarcodeResult>();
        if (options != null && options.LocateFirst)
        {
            // 定位优先：先找出像条码的连通块，逐区解码；一块都没命中时退回整图
            foreach (var region in Locate(gray, options)) DecodeRegion(gray, region, results, options);
            if (results.Count == 0) DecodeRegion(gray, null, results, options);
        }
        else
        {
            DecodeRegion(gray, null, results, options);
        }

        return Deduplicate(results, options?.MaxResults ?? 0);
    }

    /// <summary>解码整图或指定区域，结果坐标统一换算回整图</summary>
    private static void DecodeRegion(GrayFrame gray, Bounds? bounds, List<BarcodeResult> results, BarcodeOptions options)
    {
        var frame = bounds == null ? gray : Crop(gray, bounds.Value);
        var offsetX = bounds?.X ?? 0;
        var offsetY = bounds?.Y ?? 0;
        var local = new List<BarcodeResult>();
        var agreement = new Dictionary<String, Int32>();

        var allowEan13 = Allows(options, BarcodeFormat.Ean13) || Allows(options, BarcodeFormat.Upca);
        var allowEan8 = Allows(options, BarcodeFormat.Ean8);
        var allowCode128 = Allows(options, BarcodeFormat.Code128);
        var allowCode39 = Allows(options, BarcodeFormat.Code39);
        var allowCode93 = Allows(options, BarcodeFormat.Code93);
        var allowQr = Allows(options, BarcodeFormat.QrCode);

        if (allowEan13 || allowEan8 || allowCode128 || allowCode39 || allowCode93)
        {
            ScanOneD(frame, local, agreement, false, allowEan13, allowEan8, allowCode128, allowCode39, allowCode93);

            var transposed = frame.Transpose();
            ScanOneD(transposed, local, agreement, true, allowEan13, allowEan8, allowCode128, allowCode39, allowCode93);
        }

        if (allowQr)
        {
            foreach (var qr in QrDecoder.TryDecodeAll(frame))
            {
                local.Add(new BarcodeResult
                {
                    Text = qr.Text,
                    Format = BarcodeFormat.QrCode,
                    Score = qr.Score,
                    X = qr.X,
                    Y = qr.Y,
                    Width = qr.Width,
                    Height = qr.Height,
                });
            }
        }

        foreach (var item in local)
        {
            // 一维码置信度取"多条扫描线复现同一内容"的比例，三条以上一致即视为满分
            if (item.Format != BarcodeFormat.QrCode && agreement.TryGetValue(Key(item), out var count) && count < 3) item.Score = count / 3.0;

            item.X += offsetX;
            item.Y += offsetY;
            results.Add(item);
        }
    }

    private static String Key(BarcodeResult item) => item.Format + "|" + item.Text;

    /// <summary>把黑色像素膨胀成块后做连通域分析，得到像条码的候选区块</summary>
    private static List<Bounds> Locate(GrayFrame gray, BarcodeOptions options)
    {
        var width = gray.Width;
        var height = gray.Height;
        var radius = Math.Max(1, options.DilationRadius);

        // 可分离膨胀：先横向再纵向，避免逐点铺方块的平方级开销
        var horizontal = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var offset = y * width;
            for (var x = 0; x < width; x++)
            {
                if (gray.Pixels[offset + x] > gray.Threshold) continue;

                var from = Math.Max(0, x - radius);
                var to = Math.Min(width - 1, x + radius);
                for (var i = from; i <= to; i++) horizontal[offset + i] = 255;
            }
        }

        var mask = new Byte[width * height];
        for (var x = 0; x < width; x++)
        {
            for (var y = 0; y < height; y++)
            {
                if (horizontal[y * width + x] == 0) continue;

                var from = Math.Max(0, y - radius);
                var to = Math.Min(height - 1, y + radius);
                for (var i = from; i <= to; i++) mask[i * width + x] = 255;
            }
        }

        var analyzer = new ConnectedComponentsAnalyzer
        {
            Threshold = 127,
            DarkForeground = false,
            MinArea = radius * radius * 4,
            ComputeShapes = false,
        };
        var components = analyzer.Analyze(new VisionImage(mask, 0, width, height, width, VisionPixelFormat.Gray8));

        var list = new List<Bounds>();
        foreach (var item in components)
        {
            // 条码块至少要有一定长宽，太细碎的噪声块直接跳过
            if (item.Width < radius * 4 || item.Height < radius * 2) continue;

            var padding = radius * 2 + 2;
            var left = Math.Max(0, item.X - padding);
            var top = Math.Max(0, item.Y - padding);
            var right = Math.Min(width, item.X + item.Width + padding);
            var bottom = Math.Min(height, item.Y + item.Height + padding);
            list.Add(new Bounds(left, top, right - left, bottom - top));
        }

        return list;
    }

    private static GrayFrame Crop(GrayFrame gray, Bounds bounds)
    {
        var pixels = new Byte[bounds.Width * bounds.Height];
        for (var y = 0; y < bounds.Height; y++)
        {
            var source = (bounds.Y + y) * gray.Width + bounds.X;
            var target = y * bounds.Width;
            for (var x = 0; x < bounds.Width; x++) pixels[target + x] = gray.Pixels[source + x];
        }

        return GrayFrame.Create(bounds.Width, bounds.Height, pixels);
    }

    private readonly struct Bounds
    {
        public Bounds(Int32 x, Int32 y, Int32 width, Int32 height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public Int32 X { get; }
        public Int32 Y { get; }
        public Int32 Width { get; }
        public Int32 Height { get; }
    }
    #endregion

    #region 一维码
    private static void ScanOneD(GrayFrame gray, List<BarcodeResult> results, Dictionary<String, Int32> agreement, Boolean transposed, Boolean ean13, Boolean ean8, Boolean code128, Boolean code39, Boolean code93)
    {
        var step = Math.Max(1, gray.Height / 200);
        for (var y = 0; y < gray.Height; y += step)
        {
            var runs = gray.GetRuns(y, out var startBlack);
            DecodeRow(runs, startBlack, false, gray.Width, y, transposed, results, agreement, ean13, ean8, code128, code39, code93);

            var reverse = gray.GetRunsReverse(y, out var reverseBlack);
            DecodeRow(reverse, reverseBlack, true, gray.Width, y, transposed, results, agreement, ean13, ean8, code128, code39, code93);
        }
    }

    private static void DecodeRow(Int32[] runs, Boolean startBlack, Boolean mirrored, Int32 width, Int32 y, Boolean transposed, List<BarcodeResult> results, Dictionary<String, Int32> agreement,
        Boolean ean13, Boolean ean8, Boolean code128, Boolean code39, Boolean code93)
    {
        var prefix = new Int32[runs.Length + 1];
        for (var i = 0; i < runs.Length; i++) prefix[i + 1] = prefix[i] + runs[i];

        if (ean13 || ean8)
        {
            if (OneDDecoder.TryDecodeEan(runs, startBlack, ean13, ean8, out var ean))
                AddResult(results, agreement, ean, prefix, mirrored, width, y, transposed);
        }

        if (code128 && OneDDecoder.TryDecodeCode128(runs, startBlack, out var code128Result))
            AddResult(results, agreement, code128Result, prefix, mirrored, width, y, transposed);

        if (code39 && OneDDecoder.TryDecodeCode39(runs, startBlack, out var code39Result))
            AddResult(results, agreement, code39Result, prefix, mirrored, width, y, transposed);

        if (code93 && OneDDecoder.TryDecodeCode93(runs, startBlack, out var code93Result))
            AddResult(results, agreement, code93Result, prefix, mirrored, width, y, transposed);
    }

    private static void AddResult(List<BarcodeResult> results, Dictionary<String, Int32> agreement, OneDResult symbol, Int32[] prefix, Boolean mirrored, Int32 width, Int32 y, Boolean transposed)
    {
        var start = prefix[symbol.StartRun];
        var end = prefix[symbol.EndRun + 1];
        var x = mirrored ? width - end : start;

        var key = symbol.Format + "|" + symbol.Text;
        foreach (var item in results)
        {
            if (item.Format != symbol.Format || item.Text != symbol.Text) continue;

            // 同一内容被多条扫描线复现，累计一致次数用于折算置信度
            if (agreement != null) agreement[key] = (agreement.TryGetValue(key, out var exist) ? exist : 1) + 1;
            return;
        }
        if (agreement != null) agreement[key] = 1;

        results.Add(new BarcodeResult
        {
            Text = symbol.Text,
            Format = symbol.Format,
            Score = 1,
            X = transposed ? y : x,
            Y = transposed ? x : y,
            Width = transposed ? 1 : end - start,
            Height = transposed ? end - start : 1,
        });
    }

    private static Boolean HasAll(Boolean ean13, Boolean ean8, Boolean code128, Boolean code39, Boolean code93) => ean13 && ean8 && code128 && code39 && code93;
    #endregion

    #region 辅助
    private static Boolean Allows(BarcodeOptions options, BarcodeFormat format)
    {
        var formats = options?.Formats;
        if (formats == null || formats.Length == 0) return true;
        foreach (var item in formats)
        {
            if (item == BarcodeFormat.All || item == format) return true;
        }
        return false;
    }

    private static IList<BarcodeResult> Deduplicate(List<BarcodeResult> results, Int32 maxResults)
    {
        var unique = new List<BarcodeResult>();
        foreach (var item in results)
        {
            var exists = false;
            foreach (var other in unique)
            {
                if (other.Format == item.Format && other.Text == item.Text) { exists = true; break; }
            }
            if (!exists) unique.Add(item);
        }

        if (maxResults > 0 && unique.Count > maxResults) unique = unique.GetRange(0, maxResults);
        return unique;
    }
    #endregion
}