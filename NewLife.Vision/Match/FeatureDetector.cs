using NewLife.Vision.Internal;

namespace NewLife.Vision.Match;

/// <summary>特征点检测与描述子计算</summary>
/// <remarks>
/// 检测用 FAST-9 角点加 Harris 打分，方向用灰度质心法，描述子用旋转后的 BRIEF 位串（rBRIEF）。
/// 描述子采样模式用固定种子生成，保证同一输入得到同一描述子；不依赖任何外部模型或第三方库。
/// </remarks>
internal static class FeatureDetector
{
    /// <summary>描述子字节数，256 位</summary>
    public const Int32 DescriptorLength = 32;

    /// <summary>特征点</summary>
    public struct FeaturePoint
    {
        public Int32 X;
        public Int32 Y;
        public Single Score;
        public Single Angle;
        public Byte[] Descriptor;
    }

    private static readonly Int32[] _patternX;
    private static readonly Int32[] _patternY;

    static FeatureDetector()
    {
        // 固定种子的伪随机采样对，256 对 × 2 点，半径限制在 12 像素内
        var random = new Random(20261201);
        var count = DescriptorLength * 8;
        _patternX = new Int32[count];
        _patternY = new Int32[count];
        for (var i = 0; i < count; i++)
        {
            _patternX[i] = random.Next(-12, 13);
            _patternY[i] = random.Next(-12, 13);
        }
    }

    /// <summary>提取特征点与描述子</summary>
    /// <param name="gray">灰度帧</param>
    /// <param name="maxFeatures">最多保留的特征点数</param>
    /// <param name="threshold">FAST 阈值，默认 20</param>
    /// <returns>特征点列表，按响应强度降序</returns>
    public static List<FeaturePoint> Detect(GrayFrame gray, Int32 maxFeatures, Int32 threshold = 20)
    {
        var width = gray.Width;
        var height = gray.Height;

        // 描述子采样半径 12，旋转后最远约 17 像素，留够边界余量
        var border = 18;
        if (width <= border * 2 || height <= border * 2) return [];

        var candidates = new List<FeaturePoint>();
        for (var y = border; y < height - border; y++)
        {
            for (var x = border; x < width - border; x++)
            {
                if (!IsFastCorner(gray, x, y, threshold)) continue;

                candidates.Add(new FeaturePoint { X = x, Y = y, Score = HarrisScore(gray, x, y) });
            }
        }
        if (candidates.Count == 0) return [];

        // 按响应强度取前 N 个，再做简单的邻域去重
        candidates.Sort((a, b) => b.Score.CompareTo(a.Score));
        var picked = new List<FeaturePoint>();
        foreach (var item in candidates)
        {
            var duplicated = false;
            foreach (var exist in picked)
            {
                if (Math.Abs(exist.X - item.X) <= 3 && Math.Abs(exist.Y - item.Y) <= 3)
                {
                    duplicated = true;
                    break;
                }
            }
            if (duplicated) continue;

            picked.Add(item);
            if (picked.Count >= maxFeatures) break;
        }

        for (var i = 0; i < picked.Count; i++)
        {
            var item = picked[i];
            item.Angle = Orientation(gray, item.X, item.Y);
            item.Descriptor = Describe(gray, item.X, item.Y, item.Angle);
            picked[i] = item;
        }

        return picked;
    }

    /// <summary>计算两个描述子的汉明距离</summary>
    public static Int32 Distance(Byte[] a, Byte[] b)
    {
        var distance = 0;
        for (var i = 0; i < a.Length; i++) distance += PopCount((Byte)(a[i] ^ b[i]));
        return distance;
    }

    private static Int32 PopCount(Byte value)
    {
        var count = 0;
        while (value != 0)
        {
            count += value & 1;
            value >>= 1;
        }
        return count;
    }

    /// <summary>FAST-9：圆周 16 点中连续 9 点同时亮于或暗于中心</summary>
    private static Boolean IsFastCorner(GrayFrame gray, Int32 x, Int32 y, Int32 threshold)
    {
        Int32 center = gray.Pixels[y * gray.Width + x];
        var bright = 0;
        var dark = 0;
        foreach (var (dx, dy) in Circle)
        {
            var value = gray.Pixels[(y + dy) * gray.Width + x + dx];
            if (value > center + threshold) bright++;
            else if (value < center - threshold) dark++;
        }

        return bright >= 9 || dark >= 9;
    }

    private static readonly (Int32 Dx, Int32 Dy)[] Circle =
    [
        (0, -3), (1, -3), (2, -2), (3, -1), (3, 0), (3, 1), (2, 2), (1, 3),
        (0, 3), (-1, 3), (-2, 2), (-3, 1), (-3, 0), (-3, -1), (-2, -2), (-1, -3),
    ];

    /// <summary>Harris 响应，作为角点强弱的排序依据</summary>
    private static Single HarrisScore(GrayFrame gray, Int32 x, Int32 y)
    {
        var sumXX = 0.0;
        var sumYY = 0.0;
        var sumXY = 0.0;
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var px = x + dx;
                var py = y + dy;

                var gx = gray.Pixels[py * gray.Width + px + 1] - gray.Pixels[py * gray.Width + px - 1];
                var gy = gray.Pixels[(py + 1) * gray.Width + px] - gray.Pixels[(py - 1) * gray.Width + px];
                sumXX += gx * gx;
                sumYY += gy * gy;
                sumXY += gx * gy;
            }
        }

        var trace = sumXX + sumYY;
        var determinant = sumXX * sumYY - sumXY * sumXY;
        return (Single)(determinant - 0.04 * trace * trace);
    }

    /// <summary>灰度质心法求方向</summary>
    private static Single Orientation(GrayFrame gray, Int32 x, Int32 y)
    {
        var sumX = 0.0;
        var sumY = 0.0;
        for (var dy = -6; dy <= 6; dy++)
        {
            for (var dx = -6; dx <= 6; dx++)
            {
                var value = gray.Pixels[(y + dy) * gray.Width + x + dx];
                sumX += dx * value;
                sumY += dy * value;
            }
        }

        return (Single)Math.Atan2(sumY, sumX);
    }

    /// <summary>旋转 BRIEF：按方向把采样对旋到统一基准后比较灰度</summary>
    private static Byte[] Describe(GrayFrame gray, Int32 x, Int32 y, Single angle)
    {
        var descriptor = new Byte[DescriptorLength];
        var cos = Math.Cos(angle);
        var sin = Math.Sin(angle);
        var width = gray.Width;
        var height = gray.Height;
        for (var i = 0; i < DescriptorLength * 8; i++)
        {
            var rx1 = (Int32)Math.Round(_patternX[i] * cos - _patternY[i] * sin);
            var ry1 = (Int32)Math.Round(_patternX[i] * sin + _patternY[i] * cos);
            var rx2 = (Int32)Math.Round(_patternX[i + 1] * cos - _patternY[i + 1] * sin);
            var ry2 = (Int32)Math.Round(_patternX[i + 1] * sin + _patternY[i + 1] * cos);

            var px1 = Math.Min(width - 1, Math.Max(0, x + rx1));
            var py1 = Math.Min(height - 1, Math.Max(0, y + ry1));
            var px2 = Math.Min(width - 1, Math.Max(0, x + rx2));
            var py2 = Math.Min(height - 1, Math.Max(0, y + ry2));

            var first = gray.Pixels[py1 * width + px1];
            var second = gray.Pixels[py2 * width + px2];
            if (first < second) descriptor[i / 8] |= (Byte)(1 << (i % 8));

            i++;
        }

        return descriptor;
    }
}
