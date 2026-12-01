using NewLife.Vision.Internal;

namespace NewLife.Vision.Measure;

/// <summary>Sobel 梯度图，供霍夫变换一类的边缘投票使用</summary>
internal static class EdgeMap
{
    /// <summary>计算 Sobel 梯度，边界按最近像素复制</summary>
    /// <param name="gray">灰度图</param>
    /// <returns>横向与纵向梯度，行优先</returns>
    public static (Single[] Gx, Single[] Gy) Compute(GrayFrame gray)
    {
        var width = gray.Width;
        var height = gray.Height;
        var pixels = gray.Pixels;
        var gx = new Single[width * height];
        var gy = new Single[width * height];

        for (var y = 0; y < height; y++)
        {
            var top = Math.Max(0, y - 1) * width;
            var middle = y * width;
            var bottom = Math.Min(height - 1, y + 1) * width;
            for (var x = 0; x < width; x++)
            {
                var left = Math.Max(0, x - 1);
                var right = Math.Min(width - 1, x + 1);

                // [-1 0 1; -2 0 2; -1 0 1] 与转置
                gx[middle + x] = pixels[top + right] + 2 * pixels[middle + right] + pixels[bottom + right]
                    - pixels[top + left] - 2 * pixels[middle + left] - pixels[bottom + left];
                gy[middle + x] = pixels[bottom + left] + 2 * pixels[bottom + x] + pixels[bottom + right]
                    - pixels[top + left] - 2 * pixels[top + x] - pixels[top + right];
            }
        }

        return (gx, gy);
    }

    /// <summary>取梯度幅值超过阈值的像素索引</summary>
    /// <param name="gx">横向梯度</param>
    /// <param name="gy">纵向梯度</param>
    /// <param name="threshold">幅值阈值</param>
    /// <returns>像素索引列表</returns>
    public static List<Int32> StrongEdges(Single[] gx, Single[] gy, Double threshold)
    {
        var edges = new List<Int32>();
        for (var i = 0; i < gx.Length; i++)
        {
            var magnitude = Math.Sqrt(gx[i] * gx[i] + gy[i] * gy[i]);
            if (magnitude >= threshold) edges.Add(i);
        }

        return edges;
    }

    /// <summary>3x3 高斯平滑，抑制栅格化带来的梯度方向抖动</summary>
    /// <param name="gray">灰度图</param>
    /// <returns>平滑后的灰度图</returns>
    public static GrayFrame Blur(GrayFrame gray)
    {
        var width = gray.Width;
        var height = gray.Height;
        var source = gray.Pixels;
        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var top = Math.Max(0, y - 1) * width;
            var middle = y * width;
            var bottom = Math.Min(height - 1, y + 1) * width;
            for (var x = 0; x < width; x++)
            {
                var left = Math.Max(0, x - 1);
                var right = Math.Min(width - 1, x + 1);
                var sum = source[top + left] + 2 * source[top + x] + source[top + right]
                    + 2 * source[middle + left] + 4 * source[middle + x] + 2 * source[middle + right]
                    + source[bottom + left] + 2 * source[bottom + x] + source[bottom + right];
                pixels[middle + x] = (Byte)((sum + 8) / 16);
            }
        }

        return GrayFrame.Create(width, height, pixels);
    }
}
