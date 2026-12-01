using System.Buffers;
using System.Numerics;
using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision.Internal;

namespace NewLife.Vision.Match;

/// <summary>归一化互相关模板匹配</summary>
/// <remarks>
/// 先把源图缩到最长边 <see cref="MatchOptions.CoarseMaxSide"/> 做粗搜，粗搜逐点计算归一化相关系数并按分数去重，
/// 再把候选点映射回原图在小区间内精搜，兼顾速度与定位精度。
/// 归一化相关系数对整体亮度与对比度变化不敏感，适合现场光照波动的工业场景。
/// 每个位置的窗口和与平方和由积分图常数时间给出，互相关项用 <see cref="Vector{T}"/> 点积，避免逐像素重复统计。
/// </remarks>
public sealed class CrossCorrelationMatcher : ITemplateMatcher
{
    /// <summary>在源图中查找模板</summary>
    /// <param name="image">源图</param>
    /// <param name="template">模板图</param>
    /// <param name="options">匹配选项，为空时使用默认选项</param>
    /// <returns>匹配结果，按分数从高到低排列；无命中时返回空列表</returns>
    /// <exception cref="ArgumentNullException">源图或模板为空时抛出</exception>
    /// <exception cref="ArgumentException">模板比源图大，或模板是纯色时抛出</exception>
    public IList<MatchResult> Match(VisionImage image, VisionImage template, MatchOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (template == null) throw new ArgumentNullException(nameof(template));

        options ??= new MatchOptions();
        if (template.Width > image.Width || template.Height > image.Height) throw new ArgumentException("模板尺寸不能大于源图", nameof(template));

        var results = new List<MatchResult>();
        var scales = options.Scales != null && options.Scales.Length > 0 ? options.Scales : [1.0];
        var angles = options.Angles != null && options.Angles.Length > 0 ? options.Angles : [0.0];

        foreach (var scale in scales)
        {
            if (scale <= 0) continue;

            var scaled = ScaleTemplate(template, scale);
            if (scaled == null) continue;

            foreach (var angle in angles)
            {
                var rotated = Math.Abs(angle) < 1e-6 ? scaled : RotateTemplate(scaled, angle);
                if (rotated == null || rotated.Width > image.Width || rotated.Height > image.Height) continue;

                foreach (var item in Search(image, rotated, options))
                {
                    item.Scale = scale;
                    item.Angle = angle;
                    results.Add(item);
                }
            }
        }

        results.Sort((a, b) => b.Score.CompareTo(a.Score));

        var list = new List<MatchResult>();
        var radius = options.SuppressionRadius > 0 ? options.SuppressionRadius : Math.Min(template.Width, template.Height) / 2.0;
        foreach (var item in results)
        {
            var duplicated = false;
            foreach (var exist in list)
            {
                var dx = exist.CenterX - item.CenterX;
                var dy = exist.CenterY - item.CenterY;
                if (dx * dx + dy * dy < radius * radius)
                {
                    duplicated = true;
                    break;
                }
            }
            if (duplicated) continue;

            list.Add(item);
            if (options.MaxResults > 0 && list.Count >= options.MaxResults) break;
        }

        return list;
    }

    private static VisionImage ScaleTemplate(VisionImage template, Double scale)
    {
        var width = (Int32)Math.Round(template.Width * scale);
        var height = (Int32)Math.Round(template.Height * scale);
        if (width < 3 || height < 3) return null;
        if (width == template.Width && height == template.Height) return template;

        return ImageProcessor.Resize(template.ToImageFrame(), width, height, ImageResizeMode.Bilinear).ToVisionImage();
    }

    private static VisionImage RotateTemplate(VisionImage template, Double angle)
    {
        var color = ImageColor.White;
        return ImageProcessor.Rotate(template.ToImageFrame(), angle, color).ToVisionImage();
    }

    /// <summary>粗搜加精搜，返回命中结果</summary>
    private List<MatchResult> Search(VisionImage image, VisionImage template, MatchOptions options)
    {
        var gray = GrayFrame.FromImage(image);
        var target = GrayFrame.FromImage(template);
        if (target.Width > gray.Width || target.Height > gray.Height) return [];

        if (Stats.Of(target).Variance < 1e-9) throw new ArgumentException("模板是纯色图，无法做相关匹配", nameof(template));

        // 粗搜：源图缩到最大边以内，模板按同一比例缩小
        var work = gray.Scale(options.CoarseMaxSide);
        var factor = (Double)work.Width / gray.Width;
        var small = target.ResizeTo(Math.Max(1, (Int32)Math.Round(target.Width * factor)), Math.Max(1, (Int32)Math.Round(target.Height * factor)));
        if (small.Width > work.Width || small.Height > work.Height || Stats.Of(small).Variance < 1e-9)
        {
            work = gray;
            small = target;
            factor = 1;
        }

        var want = options.MaxResults > 0 ? Math.Max(1, options.MaxResults) : 8;
        using var coarse = new Correlation(work, small);
        var candidates = Scan(coarse, options.MinScore, Math.Max(want * 2, 4));
        if (candidates.Count == 0) return [];

        using var fine = new Correlation(gray, target);
        var list = new List<MatchResult>();
        var radius = (Int32)Math.Ceiling(1 / Math.Max(0.01, factor)) + 1;
        foreach (var candidate in candidates)
        {
            // 粗搜坐标映射回原图后，在窗口内做一次精搜
            var centerX = (Int32)Math.Round((candidate.X + small.Width / 2.0) / factor);
            var centerY = (Int32)Math.Round((candidate.Y + small.Height / 2.0) / factor);
            var left = Math.Max(0, centerX - target.Width / 2 - radius);
            var top = Math.Max(0, centerY - target.Height / 2 - radius);
            var right = Math.Min(gray.Width - target.Width, centerX - target.Width / 2 + radius);
            var bottom = Math.Min(gray.Height - target.Height, centerY - target.Height / 2 + radius);
            if (right < left || bottom < top) continue;

            var best = new ScanResult { X = left, Y = top, Score = 0 };
            for (var y = top; y <= bottom; y++)
            {
                for (var x = left; x <= right; x++)
                {
                    var score = fine.Score(x, y);
                    if (score <= best.Score) continue;

                    best = new ScanResult { X = x, Y = y, Score = score };
                }
            }
            if (best.Score < options.MinScore) continue;

            list.Add(new MatchResult
            {
                X = best.X,
                Y = best.Y,
                Width = target.Width,
                Height = target.Height,
                CenterX = best.X + target.Width / 2.0,
                CenterY = best.Y + target.Height / 2.0,
                Score = best.Score,
            });
        }

        return list;
    }

    /// <summary>在源图上逐点扫描，返回按分数去重后的候选</summary>
    private static List<ScanResult> Scan(Correlation correlation, Double minScore, Int32 maxCount)
    {
        var maxX = correlation.Width - correlation.TemplateWidth;
        var maxY = correlation.Height - correlation.TemplateHeight;
        if (maxX < 0 || maxY < 0) return [];

        var all = new List<ScanResult>();
        for (var y = 0; y <= maxY; y++)
        {
            for (var x = 0; x <= maxX; x++)
            {
                var score = correlation.Score(x, y);
                if (score < minScore) continue;

                all.Add(new ScanResult { X = x, Y = y, Score = score });
            }
        }
        if (all.Count == 0) return all;

        all.Sort((a, b) => b.Score.CompareTo(a.Score));

        // 粗搜阶段按模板尺寸的一半去重，避免同一个目标产出大量近邻候选
        var picked = new List<ScanResult>();
        var radius = Math.Max(1, Math.Min(correlation.TemplateWidth, correlation.TemplateHeight) / 2);
        foreach (var item in all)
        {
            var duplicated = false;
            foreach (var exist in picked)
            {
                var dx = exist.X - item.X;
                var dy = exist.Y - item.Y;
                if (dx * dx + dy * dy < radius * radius)
                {
                    duplicated = true;
                    break;
                }
            }
            if (duplicated) continue;

            picked.Add(item);
            if (picked.Count >= maxCount) break;
        }

        return picked;
    }

    private struct ScanResult
    {
        public Int32 X;
        public Int32 Y;
        public Double Score;
    }

    private struct Stats
    {
        public Double Sum;
        public Double Variance;

        public static Stats Of(GrayFrame frame)
        {
            var sum = 0.0;
            var sum2 = 0.0;
            foreach (var item in frame.Pixels)
            {
                sum += item;
                sum2 += (Double)item * item;
            }

            var count = frame.Pixels.Length;
            return new Stats { Sum = sum, Variance = sum2 - sum * sum / count };
        }
    }

    /// <summary>一次匹配所需的源图预处理结果：浮点副本、积分图与模板统计</summary>
    private sealed class Correlation : IDisposable
    {
        private readonly Single[] _source;
        private readonly Int64[] _integral;
        private readonly Int64[] _integralSquare;
        private readonly Single[] _template;
        private readonly Double _templateSum;
        private readonly Double _templateVariance;
        private readonly Int32 _count;

        public Correlation(GrayFrame image, GrayFrame template)
        {
            Width = image.Width;
            Height = image.Height;
            TemplateWidth = template.Width;
            TemplateHeight = template.Height;
            _count = TemplateWidth * TemplateHeight;

            var total = Width * Height;
            _source = ArrayPool<Single>.Shared.Rent(total);
            for (var i = 0; i < total; i++) _source[i] = image.Pixels[i];

            // 积分图：任意窗口的和与平方和都是四次查表
            var stride = Width + 1;
            var integralLength = stride * (Height + 1);
            _integral = ArrayPool<Int64>.Shared.Rent(integralLength);
            _integralSquare = ArrayPool<Int64>.Shared.Rent(integralLength);
            Array.Clear(_integral, 0, integralLength);
            Array.Clear(_integralSquare, 0, integralLength);
            for (var y = 0; y < Height; y++)
            {
                Int64 sum = 0;
                Int64 sum2 = 0;
                var source = y * Width;
                var current = (y + 1) * stride;
                var previous = y * stride;
                for (var x = 0; x < Width; x++)
                {
                    var value = image.Pixels[source + x];
                    sum += value;
                    sum2 += value * value;
                    _integral[current + x + 1] = _integral[previous + x + 1] + sum;
                    _integralSquare[current + x + 1] = _integralSquare[previous + x + 1] + sum2;
                }
            }

            _template = ArrayPool<Single>.Shared.Rent(template.Pixels.Length);
            var templateSum = 0.0;
            var templateSum2 = 0.0;
            for (var i = 0; i < template.Pixels.Length; i++)
            {
                Single value = template.Pixels[i];
                _template[i] = value;
                templateSum += value;
                templateSum2 += value * value;
            }

            _templateSum = templateSum;
            _templateVariance = templateSum2 - templateSum * templateSum / template.Pixels.Length;
        }

        public void Dispose()
        {
            ArrayPool<Single>.Shared.Return(_source);
            ArrayPool<Int64>.Shared.Return(_integral);
            ArrayPool<Int64>.Shared.Return(_integralSquare);
            ArrayPool<Single>.Shared.Return(_template);
        }

        public Int32 Width { get; }

        public Int32 Height { get; }

        public Int32 TemplateWidth { get; }

        public Int32 TemplateHeight { get; }

        /// <summary>计算指定位置（左上角）的归一化相关系数</summary>
        /// <param name="left">左上角横坐标</param>
        /// <param name="top">左上角纵坐标</param>
        /// <returns>归一化相关系数，取值 -1~1</returns>
        public Double Score(Int32 left, Int32 top)
        {
            var sum = Rectangle(_integral, left, top);
            var sumSquare = Rectangle(_integralSquare, left, top);
            var variance = sumSquare - (Double)sum * sum / _count;
            if (variance < 1e-9) return 0;

            var dot = Dot(left, top);

            return (dot - (Double)sum * _templateSum / _count) / Math.Sqrt(variance * _templateVariance);
        }

        private Int64 Rectangle(Int64[] integral, Int32 left, Int32 top)
        {
            var stride = Width + 1;
            var right = left + TemplateWidth;
            var bottom = top + TemplateHeight;

            return integral[bottom * stride + right] - integral[top * stride + right] - integral[bottom * stride + left] + integral[top * stride + left];
        }

        private Double Dot(Int32 left, Int32 top)
        {
            var width = TemplateWidth;
            var vectorWidth = Vector<Single>.Count;
            var accumulator = Vector<Single>.Zero;
            var tail = 0.0;
            for (var y = 0; y < TemplateHeight; y++)
            {
                var source = (top + y) * Width + left;
                var reference = y * width;
                var x = 0;
                for (; x <= width - vectorWidth; x += vectorWidth)
                {
                    accumulator += new Vector<Single>(_source, source + x) * new Vector<Single>(_template, reference + x);
                }
                for (; x < width; x++) tail += (Double)_source[source + x] * _template[reference + x];
            }

            var sum = 0.0;
            for (var i = 0; i < vectorWidth; i++) sum += accumulator[i];

            return sum + tail;
        }
    }
}
