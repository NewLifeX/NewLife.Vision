using NewLife.Vision.Internal;

namespace NewLife.Vision.Measure;

/// <summary>霍夫直线检测</summary>
/// <remarks>
/// 先用 Sobel 取边缘，再按 (rho, theta) 参数空间投票找峰值，最后把落在峰值直线上的边缘点
/// 按投影坐标串成线段，长度与间隙可调。相比只给无穷直线的经典霍夫，这里直接给可用的线段端点。
/// </remarks>
public sealed class HoughLineDetector
{
    /// <summary>检测图像中的直线段</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项，为空时使用默认选项</param>
    /// <returns>按投票数从高到低排列的线段</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<LineSegment> Detect(VisionImage image, LineDetectionOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        options ??= new LineDetectionOptions();
        var gray = GrayFrame.FromImage(image);
        var (gx, gy) = EdgeMap.Compute(gray);
        var edges = EdgeMap.StrongEdges(gx, gy, options.EdgeThreshold);
        if (edges.Count == 0) return [];

        var width = gray.Width;
        var thetaStep = options.ThetaStep > 0 ? options.ThetaStep : 1;
        var thetaCount = Math.Max(1, (Int32)Math.Round(180 / thetaStep));
        var maxRho = (Int32)Math.Ceiling(Math.Sqrt(width * (Double)width + gray.Height * (Double)gray.Height)) + 1;
        var rhoCount = maxRho * 2 + 1;

        var cos = new Double[thetaCount];
        var sin = new Double[thetaCount];
        for (var i = 0; i < thetaCount; i++)
        {
            var theta = i * thetaStep * Math.PI / 180;
            cos[i] = Math.Cos(theta);
            sin[i] = Math.Sin(theta);
        }

        // 投票
        var accumulator = new Int32[thetaCount * rhoCount];
        var edgeX = new Int32[edges.Count];
        var edgeY = new Int32[edges.Count];
        for (var i = 0; i < edges.Count; i++)
        {
            var index = edges[i];
            var x = index % width;
            var y = index / width;
            edgeX[i] = x;
            edgeY[i] = y;

            for (var t = 0; t < thetaCount; t++)
            {
                var rho = (Int32)Math.Round(x * cos[t] + y * sin[t]) + maxRho;
                if (rho < 0 || rho >= rhoCount) continue;

                accumulator[t * rhoCount + rho]++;
            }
        }

        // 取峰值：按投票数排序后做邻域抑制，避免同一条粗边缘被重复选中
        var peaks = new List<(Int32 Theta, Int32 Rho, Int32 Votes)>();
        for (var t = 0; t < thetaCount; t++)
        {
            var offset = t * rhoCount;
            for (var r = 0; r < rhoCount; r++)
            {
                var votes = accumulator[offset + r];
                if (votes < options.Votes) continue;

                peaks.Add((t, r, votes));
            }
        }

        peaks.Sort((a, b) => b.Votes.CompareTo(a.Votes));

        var segments = new List<LineSegment>();
        var chosen = new List<(Int32 Theta, Int32 Rho)>();
        foreach (var peak in peaks)
        {
            var duplicate = false;
            foreach (var item in chosen)
            {
                if (Math.Abs(item.Theta - peak.Theta) <= 2 && Math.Abs(item.Rho - peak.Rho) <= 3) { duplicate = true; break; }
            }
            if (duplicate) continue;

            chosen.Add((peak.Theta, peak.Rho));

            var segment = Collect(edgeX, edgeY, cos[peak.Theta], sin[peak.Theta], peak.Rho, maxRho, options);
            if (segment != null)
            {
                segment.Votes = peak.Votes;
                segments.Add(segment);
            }

            if (options.MaxLines > 0 && segments.Count >= options.MaxLines) break;

            // 角度分辨率较粗时，一条真实直线可能占多个相邻峰值，已通过抑制合并
            if (chosen.Count > 512) break;
        }

        return segments;
    }

    /// <summary>把落在指定直线附近的边缘点串成线段，取最长的一段</summary>
    private static LineSegment Collect(Int32[] edgeX, Int32[] edgeY, Double cos, Double sin, Int32 rhoIndex, Int32 maxRho, LineDetectionOptions options)
    {
        var rho = rhoIndex - maxRho;

        // 直线的方向向量与法向量垂直
        var dirX = -sin;
        var dirY = cos;

        var projections = new List<Double>();
        for (var i = 0; i < edgeX.Length; i++)
        {
            var distance = edgeX[i] * cos + edgeY[i] * sin - rho;
            if (Math.Abs(distance) > 1.5) continue;

            projections.Add(edgeX[i] * dirX + edgeY[i] * dirY);
        }
        if (projections.Count < 2) return null;

        projections.Sort();

        var bestFrom = 0d;
        var bestTo = 0d;
        var bestLength = 0d;
        var start = projections[0];
        var previous = projections[0];
        for (var i = 1; i <= projections.Count; i++)
        {
            var current = i < projections.Count ? projections[i] : Double.MaxValue;
            if (i == projections.Count || current - previous > options.MaxGap)
            {
                var length = previous - start;
                if (length > bestLength)
                {
                    bestLength = length;
                    bestFrom = start;
                    bestTo = previous;
                }

                if (i < projections.Count) start = current;
            }

            previous = current;
        }

        if (bestLength < options.MinLength) return null;

        // 由投影坐标还原端点：point = rho * n + t * d
        var x1 = rho * cos + bestFrom * dirX;
        var y1 = rho * sin + bestFrom * dirY;
        var x2 = rho * cos + bestTo * dirX;
        var y2 = rho * sin + bestTo * dirY;

        var angle = Math.Atan2(y2 - y1, x2 - x1) * 180 / Math.PI;
        if (angle < 0) angle += 180;

        return new LineSegment
        {
            X1 = Math.Round(x1, 1),
            Y1 = Math.Round(y1, 1),
            X2 = Math.Round(x2, 1),
            Y2 = Math.Round(y2, 1),
            Length = Math.Round(bestLength, 1),
            Angle = Math.Round(angle, 1),
        };
    }
}
