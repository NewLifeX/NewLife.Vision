using System.Diagnostics;
using NewLife.Imaging.Drawing;
using NewLife.Vision.Internal;

namespace NewLife.Vision.Ocr;

/// <summary>模板匹配文字识别器（纯托管，无模型文件）</summary>
/// <remarks>
/// 面向工业标签、单据等印刷体：先按投影切分行与字符，再把字形归一化到 16×16，
/// 与字形来源提供的模板做相关度匹配。默认使用 NewLife.Imaging 的内置点阵字体，
/// 也可传入与现场字体一致的 <see cref="IGlyphSource"/> 提升准确率。
/// 不支持任意字体、手写体和复杂版面；需要通用能力时应替换为自研推理引擎。
/// </remarks>
public sealed class TemplateOcrRecognizer : ITextRecognizer
{
    #region 常量
    private const Int32 GridSize = 16;
    private const String DefaultCharset = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz.,:;!?()[]<>+-=*/#_%";
    #endregion

    #region 属性
    private readonly IGlyphSource _glyphs;
    private readonly Dictionary<String, AlphabetCache> _caches = new(StringComparer.OrdinalIgnoreCase);
    private readonly Object _sync = new();
    private String _charset = DefaultCharset;

    /// <summary>引擎名称</summary>
    public String ProviderName => "NewLife.Vision.Template";

    /// <summary>参与匹配的字符集，默认数字、字母与常用标点</summary>
    /// <remarks>语言路由命中某个 <see cref="Alphabets"/> 时，以字符表里的字符集为准。</remarks>
    public String Charset
    {
        get => _charset;
        set
        {
            lock (_sync)
            {
                _charset = value ?? DefaultCharset;
                _caches.Clear();
            }
        }
    }

    /// <summary>按语言标签注册的字符表，键支持 BCP-47 语言标记或自定义名称</summary>
    /// <remarks>识别时用 <see cref="OcrOptions.Language"/> 匹配：先精确匹配，再按语言前缀（如 zh-CN → zh）匹配，未命中用默认字符集。</remarks>
    public IDictionary<String, OcrAlphabet> Alphabets { get; } = new Dictionary<String, OcrAlphabet>(StringComparer.OrdinalIgnoreCase);

    /// <summary>最低匹配分数，低于该值的字形视为噪声，默认 0.45</summary>
    public Double MinMatchScore { get; set; } = 0.45;
    #endregion

    #region 构造
    /// <summary>以指定字形来源创建识别器</summary>
    /// <param name="glyphs">字形来源，为空时使用 NewLife.Imaging 内置点阵字体</param>
    public TemplateOcrRecognizer(IGlyphSource glyphs = null) => _glyphs = glyphs ?? BitmapFont.GlyphSource;
    #endregion

    #region 方法
    /// <summary>识别图像中的文字</summary>
    /// <param name="image">待识别图像</param>
    /// <param name="options">识别选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>识别结果，包含整段文本与文字区域</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public Task<OcrResult> RecognizeAsync(VisionImage image, OcrOptions options = null, CancellationToken cancellationToken = default)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        return Task.Run(() => Recognize(image, options, cancellationToken), cancellationToken);
    }

    private OcrResult Recognize(VisionImage image, OcrOptions options, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var alphabet = Resolve(options);
        var gray = Prepare(image, options, out var scale);
        var regions = new List<TextRegion>();
        var lines = new List<String>();

        foreach (var line in SegmentLines(gray))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var text = new System.Text.StringBuilder();
            var previousRight = -1;
            var lineLeft = -1;
            var lineRight = -1;
            var totalScore = 0.0;
            var count = 0;
            foreach (var segment in SegmentGlyphs(gray, line.Top, line.Bottom))
            {
                var coverage = Blur(Normalize(gray, segment.Left, segment.Right, line.Top, line.Bottom));
                var (ch, score) = Match(alphabet, coverage);
                if (score < MinMatchScore) continue;

                var lineHeight = line.Bottom - line.Top + 1;
                if (previousRight >= 0 && segment.Left - previousRight > lineHeight * 0.6) text.Append(' ');
                text.Append(ch);

                if (lineLeft < 0) lineLeft = segment.Left;
                lineRight = segment.Right;
                totalScore += score;
                count++;
                previousRight = segment.Right;
            }

            if (count == 0) continue;

            lines.Add(text.ToString());
            regions.Add(new TextRegion
            {
                Text = text.ToString(),
                Score = totalScore / count,
                X = (Int32)(lineLeft / scale),
                Y = (Int32)(line.Top / scale),
                Width = Math.Max(1, (Int32)((lineRight - lineLeft + 1) / scale)),
                Height = Math.Max(1, (Int32)((line.Bottom - line.Top + 1) / scale)),
            });
        }

        watch.Stop();
        return new OcrResult
        {
            Text = String.Join("\n", lines),
            Regions = regions,
            Elapsed = watch.Elapsed,
            Provider = ProviderName,
        };
    }

    private static GrayFrame Prepare(VisionImage image, OcrOptions options, out Double scale)
    {
        scale = 1;
        var maxSide = options?.MaxSideLength ?? 0;
        var side = Math.Max(image.Width, image.Height);
        if (maxSide <= 0 || side <= maxSide) return GrayFrame.FromImage(image);

        scale = (Double)maxSide / side;
        var width = Math.Max(1, (Int32)(image.Width * scale));
        var height = Math.Max(1, (Int32)(image.Height * scale));
        var source = GrayFrame.FromImage(image);
        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Min(source.Height - 1, (Int32)(y / scale));
            for (var x = 0; x < width; x++)
            {
                var sx = Math.Min(source.Width - 1, (Int32)(x / scale));
                pixels[y * width + x] = source.Pixels[sy * source.Width + sx];
            }
        }

        return GrayFrame.Create(width, height, pixels);
    }

    private static List<(Int32 Top, Int32 Bottom)> SegmentLines(GrayFrame gray)
    {
        var threshold = Math.Max(1, gray.Width / 100);
        var lines = new List<(Int32, Int32)>();
        var start = -1;
        for (var y = 0; y <= gray.Height; y++)
        {
            var ink = 0;
            if (y < gray.Height)
            {
                for (var x = 0; x < gray.Width; x++)
                {
                    if (gray.Pixels[y * gray.Width + x] <= gray.Threshold) ink++;
                }
            }

            if (ink >= threshold)
            {
                if (start < 0) start = y;
            }
            else if (start >= 0)
            {
                if (y - start >= 4) lines.Add((start, y - 1));
                start = -1;
            }
        }

        return lines;
    }

    private static List<(Int32 Left, Int32 Right)> SegmentGlyphs(GrayFrame gray, Int32 top, Int32 bottom)
    {
        var width = gray.Width;
        var projection = new Int32[width];
        for (var x = 0; x < width; x++)
        {
            var count = 0;
            for (var y = top; y <= bottom; y++)
            {
                if (gray.Pixels[y * width + x] <= gray.Threshold) count++;
            }
            projection[x] = count;
        }

        var segments = new List<(Int32 Left, Int32 Right)>();
        var start = -1;
        for (var x = 0; x <= width; x++)
        {
            var ink = x < width && projection[x] > 0;
            if (ink)
            {
                if (start < 0) start = x;
            }
            else if (start >= 0)
            {
                segments.Add((start, x - 1));
                start = -1;
            }
        }

        // 粘连字符：按投影谷值拆分过宽的段
        var median = Median(segments);
        if (median <= 0) return segments;

        var result = new List<(Int32, Int32)>();
        foreach (var segment in segments)
        {
            Split(projection, segment.Left, segment.Right, median, 4, result);
        }
        return result;
    }

    private static void Split(Int32[] projection, Int32 left, Int32 right, Double median, Int32 depth, List<(Int32, Int32)> output)
    {
        var width = right - left + 1;
        if (depth <= 0 || width <= median * 1.6)
        {
            output.Add((left, right));
            return;
        }

        var from = left + (Int32)(width * 0.3);
        var to = right - (Int32)(width * 0.3);
        var best = -1;
        var bestValue = Int32.MaxValue;
        for (var x = from; x <= to; x++)
        {
            if (projection[x] < bestValue)
            {
                bestValue = projection[x];
                best = x;
            }
        }

        if (best <= left || best >= right || bestValue > median)
        {
            output.Add((left, right));
            return;
        }

        Split(projection, left, best - 1, median, depth - 1, output);
        Split(projection, best + 1, right, median, depth - 1, output);
    }

    private static Double Median(List<(Int32 Left, Int32 Right)> segments)
    {
        var widths = new List<Int32>();
        foreach (var segment in segments)
        {
            var width = segment.Right - segment.Left + 1;
            if (width >= 2) widths.Add(width);
        }
        if (widths.Count == 0) return 0;

        widths.Sort();
        return widths[widths.Count / 2];
    }

    /// <summary>把一行文字按“行高 + 墨迹中心”坐标系重采样到固定网格</summary>
    /// <param name="left">字形左边（像素）</param>
    /// <param name="right">字形右边（像素）</param>
    /// <param name="top">行墨迹顶部（像素）</param>
    /// <param name="bottom">行墨迹底部（像素）</param>
    /// <param name="center">字形墨迹中心（像素）</param>
    /// <param name="sample">按像素坐标取墨迹强度，越界返回 0</param>
    private static Single[] BuildGrid(Int32 left, Int32 right, Int32 top, Int32 bottom, Double center, Func<Int32, Int32, Single> sample)
    {
        var lineHeight = bottom - top + 1;
        if (lineHeight <= 0) return null;

        // 统一以行高为标尺，水平按墨迹中心对齐，保持字内笔画比例与纵向位置
        var scale = (Double)GridSize / lineHeight;
        var middle = (GridSize - 1) / 2.0;
        var grid = new Single[GridSize * GridSize];
        for (var y = 0; y < GridSize; y++)
        {
            var sy = top + (Int32)Math.Round(y / scale);
            if (sy > bottom) break;
            for (var x = 0; x < GridSize; x++)
            {
                var sx = (Int32)Math.Round(center + (x - middle) / scale);
                if (sx < left || sx > right) continue;
                grid[y * GridSize + x] = sample(sx, sy);
            }
        }

        return grid;
    }

    private Single[] Normalize(GrayFrame gray, Int32 left, Int32 right, Int32 top, Int32 bottom)
    {
        var center = (left + right + 1) / 2.0;
        return BuildGrid(left, right, top, bottom, center, (x, y) => gray.Pixels[y * gray.Width + x] <= gray.Threshold ? 1 : 0);
    }

    private Single[] NormalizeGlyph(BitmapGlyph glyph, Boolean stretchToInk, Int32 glyphHeight)
    {
        var minX = glyph.Width;
        var maxX = -1;
        var minY = glyph.Height;
        var maxY = -1;
        for (var y = 0; y < glyph.Height; y++)
        {
            for (var x = 0; x < glyph.Width; x++)
            {
                if (glyph.GetCoverage(x, y) < 128) continue;
                if (x < minX) minX = x;
                if (x > maxX) maxX = x;
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
        }
        if (maxX < minX || maxY < minY) return null;

        // stretchToInk：行内没有高字母可参照时（如单字），直接按墨迹包围盒归一化
        var top = stretchToInk ? minY : 0;
        var bottom = stretchToInk ? maxY : Math.Max(minY, (glyphHeight > 0 ? glyphHeight : glyph.Height) - 1);
        var center = (minX + maxX + 1) / 2.0;
        return BuildGrid(0, glyph.Width - 1, top, bottom, center, (x, y) =>
            x >= 0 && x < glyph.Width && y >= 0 && y < glyph.Height ? glyph.GetCoverage(x, y) / 255f : 0);
    }

    private static Single[] Blur(Single[] source)
    {
        var blur = new Single[source.Length];
        for (var y = 0; y < GridSize; y++)
        {
            for (var x = 0; x < GridSize; x++)
            {
                var sum = 0f;
                var count = 0;
                for (var dy = -1; dy <= 1; dy++)
                {
                    var sy = y + dy;
                    if (sy < 0 || sy >= GridSize) continue;
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        var sx = x + dx;
                        if (sx < 0 || sx >= GridSize) continue;
                        sum += source[sy * GridSize + sx];
                        count++;
                    }
                }
                blur[y * GridSize + x] = sum / count;
            }
        }
        return blur;
    }

    private (Char Char, Double Score) Match(AlphabetCache alphabet, Single[] coverage)
    {
        if (coverage == null) return ('\0', 0);

        var best = '\0';
        var bestScore = 0.0;
        foreach (var ch in alphabet.Charset)
        {
            var templates = GetTemplates(alphabet, ch);
            if (templates == null) continue;

            var score = 0.0;
            foreach (var template in templates)
            {
                var value = Similarity(coverage, template);
                if (value > score) score = value;
            }

            if (score > bestScore)
            {
                bestScore = score;
                best = ch;
            }
        }

        return (best, bestScore);
    }

    private Single[][] GetTemplates(AlphabetCache alphabet, Char ch)
    {
        lock (_sync)
        {
            if (alphabet.Templates.TryGetValue(ch, out var cached)) return cached;

            Single[][] templates = null;
            if (alphabet.GlyphHeight <= 0) alphabet.GlyphHeight = MeasureGlyphHeight(alphabet);
            if (alphabet.Glyphs.TryGetGlyph(ch, out var glyph))
            {
                var cell = NormalizeGlyph(glyph, false, alphabet.GlyphHeight);
                var ink = NormalizeGlyph(glyph, true, alphabet.GlyphHeight);
                if (cell != null && ink != null) templates = [Blur(cell), Blur(ink)];
                else if (cell != null) templates = [Blur(cell)];
            }

            alphabet.Templates[ch] = templates;
            return templates;
        }
    }

    /// <summary>按语言解析字符表：先精确匹配，再按语言前缀匹配，未命中用默认字符集</summary>
    private AlphabetCache Resolve(OcrOptions options)
    {
        var language = options?.Language;
        OcrAlphabet alphabet = null;
        if (!String.IsNullOrEmpty(language) && !Alphabets.TryGetValue(language, out alphabet))
        {
            var dash = language.IndexOf('-');
            if (dash > 0) Alphabets.TryGetValue(language.Substring(0, dash), out alphabet);
        }

        var key = alphabet == null ? "*" : language;
        lock (_sync)
        {
            if (_caches.TryGetValue(key, out var cache) && cache.Charset == (alphabet?.Charset ?? _charset) && ReferenceEquals(cache.Glyphs, alphabet?.Glyphs ?? _glyphs)) return cache;

            cache = new AlphabetCache
            {
                Charset = alphabet?.Charset ?? _charset,
                Glyphs = alphabet?.Glyphs ?? _glyphs,
            };
            _caches[key] = cache;
            return cache;
        }
    }

    private sealed class AlphabetCache
    {
        public String Charset;
        public IGlyphSource Glyphs;
        public Int32 GlyphHeight;
        public Dictionary<Char, Single[][]> Templates = [];
    }

    /// <summary>统计字符集中最高的字形墨迹高度，作为模板的“行高”口径</summary>
    private static Int32 MeasureGlyphHeight(AlphabetCache alphabet)
    {
        var height = 0;
        foreach (var ch in alphabet.Charset)
        {
            if (!alphabet.Glyphs.TryGetGlyph(ch, out var glyph)) continue;

            var minY = glyph.Height;
            var maxY = -1;
            for (var y = 0; y < glyph.Height; y++)
            {
                for (var x = 0; x < glyph.Width; x++)
                {
                    if (glyph.GetCoverage(x, y) < 128) continue;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
            if (maxY >= minY) height = Math.Max(height, maxY - minY + 1);
        }

        return height;
    }

    private static Double Similarity(Single[] a, Single[] b)
    {
        // 零均值相关 + ±1 位移搜索：既避免密集字形在任意输入上虚高，也容忍一个网格的错位
        var best = -1.0;
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var score = Correlate(a, b, dx, dy);
                if (score > best) best = score;
            }
        }

        return best;
    }

    private static Double Correlate(Single[] a, Single[] b, Int32 dx, Int32 dy)
    {
        var count = 0;
        var sumA = 0.0;
        var sumB = 0.0;
        for (var y = 0; y < GridSize; y++)
        {
            var by = y + dy;
            if (by < 0 || by >= GridSize) continue;

            for (var x = 0; x < GridSize; x++)
            {
                var bx = x + dx;
                if (bx < 0 || bx >= GridSize) continue;

                sumA += a[y * GridSize + x];
                sumB += b[by * GridSize + bx];
                count++;
            }
        }
        if (count == 0) return 0;

        var meanA = sumA / count;
        var meanB = sumB / count;
        var cov = 0.0;
        var varA = 0.0;
        var varB = 0.0;
        for (var y = 0; y < GridSize; y++)
        {
            var by = y + dy;
            if (by < 0 || by >= GridSize) continue;

            for (var x = 0; x < GridSize; x++)
            {
                var bx = x + dx;
                if (bx < 0 || bx >= GridSize) continue;

                var da = a[y * GridSize + x] - meanA;
                var db = b[by * GridSize + bx] - meanB;
                cov += da * db;
                varA += da * da;
                varB += db * db;
            }
        }
        if (varA <= 0 || varB <= 0) return 0;

        return cov / Math.Sqrt(varA * varB);
    }
    #endregion
}
