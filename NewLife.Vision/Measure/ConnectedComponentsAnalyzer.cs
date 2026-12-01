using NewLife.Vision.Internal;

namespace NewLife.Vision.Measure;

/// <summary>连通域分析</summary>
/// <remarks>
/// 用两遍扫描加并查集给前景像素打标签，可同时计算包围盒、质心与形状指标。
/// 默认前景是暗像素（印刷体、工件在亮背景上），亮背景上找目标时把 <see cref="DarkForeground"/> 置为 false。
/// 形状里的最小外接矩形按凸包旋转卡壳求得，最小外接圆用 Ritter 近似，够工业判定用。
/// </remarks>
public sealed class ConnectedComponentsAnalyzer
{
    /// <summary>前景阈值，灰度小于等于该值的像素属于前景；0 表示按 Otsu 自动估算</summary>
    public Int32 Threshold { get; set; }

    /// <summary>是否把暗像素当作前景，默认 true</summary>
    public Boolean DarkForeground { get; set; } = true;

    /// <summary>最小面积，小于该值的连通域被丢弃，默认 1</summary>
    public Int32 MinArea { get; set; } = 1;

    /// <summary>是否同时计算形状指标，默认 true；只要包围盒时可关闭以省时间</summary>
    public Boolean ComputeShapes { get; set; } = true;

    /// <summary>最多返回的连通域数量，按面积从大到小截断；小于等于 0 表示不限制</summary>
    public Int32 MaxCount { get; set; }

    /// <summary>多边形逼近容差（像素），大于 0 时输出逼近后的顶点，默认 0 不逼近</summary>
    public Double PolygonTolerance { get; set; }

    /// <summary>分析图像中的连通域</summary>
    /// <param name="image">输入图像</param>
    /// <returns>连通域列表，按面积从大到小排列</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<ConnectedComponent> Analyze(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var gray = GrayFrame.FromImage(image);
        var width = gray.Width;
        var height = gray.Height;
        var threshold = Threshold > 0 ? Threshold : gray.Threshold;

        var labels = Label(gray, threshold);
        var stats = Accumulate(labels, width, height);
        var boundaries = ComputeShapes ? CollectBoundaries(labels, width, height) : null;

        var items = new List<(Int32 Root, ConnectedComponent Component)>(stats.Count);
        foreach (var item in stats)
        {
            if (item.Value.Area < MinArea) continue;

            var component = new ConnectedComponent
            {
                Area = item.Value.Area,
                X = item.Value.X,
                Y = item.Value.Y,
                Width = item.Value.Right - item.Value.X + 1,
                Height = item.Value.Bottom - item.Value.Y + 1,
                CenterX = item.Value.SumX / item.Value.Area,
                CenterY = item.Value.SumY / item.Value.Area,
            };
            items.Add((item.Key, component));
        }

        items.Sort((a, b) => b.Component.Area.CompareTo(a.Component.Area));
        if (MaxCount > 0 && items.Count > MaxCount) items.RemoveRange(MaxCount, items.Count - MaxCount);

        var list = new List<ConnectedComponent>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var (root, component) = items[i];
            component.Label = i + 1;
            if (boundaries != null && boundaries.TryGetValue(root, out var points)) component.Shape = ShapeGeometry.Measure(component, points, PolygonTolerance);

            list.Add(component);
        }

        return list;
    }

    private Int32[] Label(GrayFrame gray, Int32 threshold)
    {
        var width = gray.Width;
        var height = gray.Height;
        var labels = new Int32[width * height];
        var parent = new List<Int32> { 0 };
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                if (!IsForeground(gray.Pixels[index], threshold)) continue;

                var left = x > 0 ? labels[index - 1] : 0;
                var up = y > 0 ? labels[index - width] : 0;
                if (left == 0 && up == 0)
                {
                    labels[index] = parent.Count;
                    parent.Add(parent.Count);
                }
                else if (left != 0 && up != 0)
                {
                    labels[index] = Math.Min(left, up);
                    Union(parent, left, up);
                }
                else
                {
                    labels[index] = left != 0 ? left : up;
                }
            }
        }

        for (var i = 0; i < labels.Length; i++)
        {
            if (labels[i] != 0) labels[i] = Find(parent, labels[i]);
        }

        return labels;
    }

    private static Dictionary<Int32, Stats> Accumulate(Int32[] labels, Int32 width, Int32 height)
    {
        var result = new Dictionary<Int32, Stats>();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var label = labels[y * width + x];
                if (label == 0) continue;

                if (!result.TryGetValue(label, out var stats))
                {
                    stats = new Stats { X = x, Y = y, Right = x, Bottom = y };
                    result[label] = stats;
                }

                stats.Area++;
                stats.SumX += x;
                stats.SumY += y;
                if (x < stats.X) stats.X = x;
                if (y < stats.Y) stats.Y = y;
                if (x > stats.Right) stats.Right = x;
                if (y > stats.Bottom) stats.Bottom = y;
            }
        }

        return result;
    }

    private Boolean IsForeground(Byte value, Int32 threshold) => DarkForeground ? value <= threshold : value >= threshold;

    private static Dictionary<Int32, List<VisionPoint>> CollectBoundaries(Int32[] labels, Int32 width, Int32 height)
    {
        var result = new Dictionary<Int32, List<VisionPoint>>();
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var index = y * width + x;
                var label = labels[index];
                if (label == 0) continue;

                var border = x == 0 || x == width - 1 || y == 0 || y == height - 1
                    || labels[index - 1] != label || labels[index + 1] != label
                    || labels[index - width] != label || labels[index + width] != label;
                if (!border) continue;

                if (!result.TryGetValue(label, out var points))
                {
                    points = [];
                    result[label] = points;
                }
                points.Add(new VisionPoint(x, y));
            }
        }

        return result;
    }

    private static Int32 Find(List<Int32> parent, Int32 index)
    {
        while (parent[index] != index)
        {
            parent[index] = parent[parent[index]];
            index = parent[index];
        }

        return index;
    }

    private static void Union(List<Int32> parent, Int32 a, Int32 b)
    {
        var rootA = Find(parent, a);
        var rootB = Find(parent, b);
        if (rootA == rootB) return;

        if (rootA < rootB) parent[rootB] = rootA;
        else parent[rootA] = rootB;
    }

    private sealed class Stats
    {
        public Int32 Area;
        public Int32 X;
        public Int32 Y;
        public Int32 Right;
        public Int32 Bottom;
        public Double SumX;
        public Double SumY;
    }
}
