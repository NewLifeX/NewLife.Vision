using NewLife.Vision.Internal;

namespace NewLife.Vision.Measure;

/// <summary>霍夫圆检测</summary>
/// <remarks>
/// 用梯度方向投票：边缘点的梯度方向直指圆心，沿正负梯度各自前进候选半径得到两个圆心候选，
/// 逐半径累加后取峰值。相比经典的三维累加器，内存只与图像尺寸有关，与半径范围无关。
/// 结果附带圆周命中率，便于按质量筛选。
/// </remarks>
public sealed class HoughCircleDetector
{
    /// <summary>检测图像中的圆</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项，为空时使用默认选项</param>
    /// <returns>按票数从高到低排列的圆</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<DetectedCircle> Detect(VisionImage image, CircleDetectionOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        options ??= new CircleDetectionOptions();
        var gray = GrayFrame.FromImage(image);
        if (options.Smooth) gray = EdgeMap.Blur(gray);

        var (gx, gy) = EdgeMap.Compute(gray);
        var edges = EdgeMap.StrongEdges(gx, gy, options.EdgeThreshold);
        if (edges.Count == 0) return [];

        var width = gray.Width;
        var height = gray.Height;
        var factor = Math.Max(1, options.Downsample);
        var mapWidth = (width + factor - 1) / factor;
        var mapHeight = (height + factor - 1) / factor;

        var minRadius = Math.Max(1, options.MinRadius);
        var maxRadius = Math.Max(minRadius, options.MaxRadius);
        var radiusStep = Math.Max(1, options.RadiusStep);

        var accumulator = new Int32[mapWidth * mapHeight];
        var candidates = new List<DetectedCircle>();
        for (var radius = minRadius; radius <= maxRadius; radius += radiusStep)
        {
            Array.Clear(accumulator, 0, accumulator.Length);

            foreach (var index in edges)
            {
                var x = index % width;
                var y = index / width;
                var magnitude = Math.Sqrt(gx[index] * gx[index] + gy[index] * gy[index]);
                if (magnitude < 1e-6) continue;

                var ux = gx[index] / magnitude;
                var uy = gy[index] / magnitude;
                Vote(accumulator, mapWidth, mapHeight, factor, x - radius * ux, y - radius * uy);
                Vote(accumulator, mapWidth, mapHeight, factor, x + radius * ux, y + radius * uy);
            }

            // 每个半径只取最强的几个候选，避免同心峰的重复输出
            var best = new List<(Int32 Index, Int32 Votes)>();
            for (var i = 0; i < accumulator.Length; i++)
            {
                var votes = accumulator[i];
                if (votes < options.Votes) continue;

                best.Add((i, votes));
            }
            if (best.Count == 0) continue;

            best.Sort((a, b) => b.Votes.CompareTo(a.Votes));
            var limit = Math.Min(8, best.Count);
            for (var i = 0; i < limit; i++)
            {
                var item = best[i];
                var cx = (item.Index % mapWidth) * factor;
                var cy = (item.Index / mapWidth) * factor;
                candidates.Add(new DetectedCircle { CenterX = cx, CenterY = cy, Radius = radius, Votes = item.Votes });
            }
        }

        if (candidates.Count == 0) return [];

        // 按票数从高到低合并：圆心接近且半径相近的视为同一个圆
        candidates.Sort((a, b) => b.Votes.CompareTo(a.Votes));
        var results = new List<DetectedCircle>();
        foreach (var candidate in candidates)
        {
            // 同一圆心的多个半径峰（圆环内外边缘）只保留一次，半径按边缘距离直方图细化
            var duplicate = false;
            foreach (var item in results)
            {
                var dx = item.CenterX - candidate.CenterX;
                var dy = item.CenterY - candidate.CenterY;
                if (dx * dx + dy * dy < options.MinDistance * options.MinDistance) { duplicate = true; break; }
            }
            if (duplicate) continue;

            candidate.Radius = RefineRadius(edges, width, candidate.CenterX, candidate.CenterY, minRadius, maxRadius, (Int32)candidate.Radius);
            candidate.Support = MeasureSupport(gx, gy, width, edges, candidate);
            if (candidate.Support < options.MinSupport) continue;

            results.Add(candidate);

            if (options.MaxCircles > 0 && results.Count >= options.MaxCircles) break;
        }

        return results;
    }

    /// <summary>按边缘点到圆心的距离直方图细化半径，取最厚的那个环</summary>
    private static Double RefineRadius(List<Int32> edges, Int32 width, Double cx, Double cy, Int32 minRadius, Int32 maxRadius, Int32 fallback)
    {
        var limit = maxRadius + 2;
        var bins = new Int32[limit + 1];
        foreach (var index in edges)
        {
            var dx = index % width - cx;
            var dy = index / width - cy;
            var distance = (Int32)Math.Round(Math.Sqrt(dx * dx + dy * dy));
            if (distance < 0 || distance > limit) continue;

            bins[distance]++;
        }

        var best = fallback;
        var bestCount = 0;
        for (var radius = Math.Max(1, minRadius); radius <= maxRadius; radius++)
        {
            // 相邻三格求和，避免厚度为 2 的圆环被拆成两个峰
            var count = bins[radius];
            if (radius > 0) count += bins[radius - 1];
            if (radius < limit) count += bins[radius + 1];
            if (count <= bestCount) continue;

            bestCount = count;
            best = radius;
        }

        return best;
    }

    private static void Vote(Int32[] accumulator, Int32 mapWidth, Int32 mapHeight, Int32 factor, Double x, Double y)
    {
        var cx = (Int32)Math.Round(x / factor);
        var cy = (Int32)Math.Round(y / factor);

        // 栅格边缘的梯度方向有 ±5° 抖动，候选圆心按 3x3 平摊，峰值更稳
        for (var dy = -1; dy <= 1; dy++)
        {
            var sy = cy + dy;
            if (sy < 0 || sy >= mapHeight) continue;

            for (var dx = -1; dx <= 1; dx++)
            {
                var sx = cx + dx;
                if (sx < 0 || sx >= mapWidth) continue;

                accumulator[sy * mapWidth + sx]++;
            }
        }
    }

    /// <summary>统计圆周上的采样点在边缘集里的比例</summary>
    private static Double MeasureSupport(Single[] gx, Single[] gy, Int32 width, List<Int32> edges, DetectedCircle circle)
    {
        var isEdge = new HashSet<Int32>(edges);
        var steps = Math.Max(36, (Int32)(2 * Math.PI * circle.Radius / 2));
        var hit = 0;
        for (var i = 0; i < steps; i++)
        {
            var angle = 2 * Math.PI * i / steps;
            var x = (Int32)Math.Round(circle.CenterX + circle.Radius * Math.Cos(angle));
            var y = (Int32)Math.Round(circle.CenterY + circle.Radius * Math.Sin(angle));
            if (x < 0 || x >= width || y < 0 || y >= gx.Length / width) continue;

            // 允许 ±1 像素偏差，边缘未必恰好落在整数格点上
            var found = false;
            for (var dy = -1; dy <= 1 && !found; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var sx = x + dx;
                    var sy = y + dy;
                    if (sx < 0 || sx >= width || sy < 0 || sy >= gx.Length / width) continue;
                    if (!isEdge.Contains(sy * width + sx)) continue;

                    found = true;
                    break;
                }
            }

            if (found) hit++;
        }

        return (Double)hit / steps;
    }
}
