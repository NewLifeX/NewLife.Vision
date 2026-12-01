namespace NewLife.Vision.Prep;

/// <summary>单应变换求解与双线性采样</summary>
/// <remarks>四点对应求 8 元线性方程组，采用列主元高斯消元；采样越界按背景色处理。</remarks>
internal static class Homography
{
    /// <summary>由四组对应点求单应矩阵</summary>
    /// <param name="from">源点，顺序为左上、右上、右下、左下</param>
    /// <param name="to">目标点，顺序与源点一致</param>
    /// <returns>长度 8 的系数，映射公式为 u=(h0x+h1y+h2)/(h6x+h7y+1)、v=(h3x+h4y+h5)/(h6x+h7y+1)</returns>
    public static Double[] Solve(VisionPoint[] from, VisionPoint[] to)
    {
        var matrix = new Double[8, 9];
        for (var i = 0; i < 4; i++)
        {
            Double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            var r0 = i * 2;
            var r1 = r0 + 1;

            matrix[r0, 0] = x;
            matrix[r0, 1] = y;
            matrix[r0, 2] = 1;
            matrix[r0, 6] = -x * u;
            matrix[r0, 7] = -y * u;
            matrix[r0, 8] = u;

            matrix[r1, 3] = x;
            matrix[r1, 4] = y;
            matrix[r1, 5] = 1;
            matrix[r1, 6] = -x * v;
            matrix[r1, 7] = -y * v;
            matrix[r1, 8] = v;
        }

        return Eliminate(matrix);
    }

    /// <summary>把单应系数作用到坐标上</summary>
    /// <param name="h">长度 8 的单应系数</param>
    /// <param name="x">横坐标</param>
    /// <param name="y">纵坐标</param>
    /// <returns>映射后的坐标</returns>
    public static (Double X, Double Y) Apply(Double[] h, Double x, Double y)
    {
        var w = h[6] * x + h[7] * y + 1;
        if (Math.Abs(w) < 1e-12) return (x, y);

        return ((h[0] * x + h[1] * y + h[2]) / w, (h[3] * x + h[4] * y + h[5]) / w);
    }

    /// <summary>在源图上做双线性采样</summary>
    /// <param name="image">源图</param>
    /// <param name="x">横坐标，允许小数</param>
    /// <param name="y">纵坐标，允许小数</param>
    /// <param name="background">越界时的背景值</param>
    /// <returns>采样得到的像素字节</returns>
    public static Byte[] Sample(VisionImage image, Double x, Double y, Byte background)
    {
        var count = image.BytesPerPixel;
        var pixel = new Byte[count];
        if (x < 0 || y < 0 || x > image.Width - 1 || y > image.Height - 1)
        {
            for (var i = 0; i < count; i++) pixel[i] = background;
            return pixel;
        }

        var x0 = (Int32)x;
        var y0 = (Int32)y;
        var x1 = Math.Min(x0 + 1, image.Width - 1);
        var y1 = Math.Min(y0 + 1, image.Height - 1);
        var fx = x - x0;
        var fy = y - y0;

        var r0 = image.GetRowSpan(y0);
        var r1 = image.GetRowSpan(y1);
        for (var i = 0; i < count; i++)
        {
            var top = r0[x0 * count + i] * (1 - fx) + r0[x1 * count + i] * fx;
            var bottom = r1[x0 * count + i] * (1 - fx) + r1[x1 * count + i] * fx;
            var value = top * (1 - fy) + bottom * fy;
            pixel[i] = (Byte)Math.Round(Math.Max(0, Math.Min(255, value)));
        }

        return pixel;
    }

    /// <summary>由多组对应点做最小二乘拟合单应矩阵</summary>
    /// <param name="from">源点集合</param>
    /// <param name="to">目标点集合，与源点一一对应</param>
    /// <returns>长度 8 的系数</returns>
    public static Double[] SolveLeastSquares(IList<VisionPoint> from, IList<VisionPoint> to)
    {
        if (from == null) throw new ArgumentNullException(nameof(from));
        if (to == null) throw new ArgumentNullException(nameof(to));
        if (from.Count != to.Count || from.Count < 4) throw new ArgumentException("对应点数量不足或不等");

        // 正规方程 A^T A h = A^T b，未知数 8 个
        var normal = new Double[8, 9];
        for (var i = 0; i < from.Count; i++)
        {
            Double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            for (var row = 0; row < 2; row++)
            {
                var a = new Double[8];
                var b = row == 0 ? u : v;
                if (row == 0)
                {
                    a[0] = x;
                    a[1] = y;
                    a[2] = 1;
                    a[6] = -x * u;
                    a[7] = -y * u;
                }
                else
                {
                    a[3] = x;
                    a[4] = y;
                    a[5] = 1;
                    a[6] = -x * v;
                    a[7] = -y * v;
                }

                for (var r = 0; r < 8; r++)
                {
                    for (var c = 0; c < 8; c++) normal[r, c] += a[r] * a[c];
                    normal[r, 8] += a[r] * b;
                }
            }
        }

        return Eliminate(normal);
    }

    private static Double[] Eliminate(Double[,] matrix)
    {
        const Int32 n = 8;
        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            for (var row = col + 1; row < n; row++)
            {
                if (Math.Abs(matrix[row, col]) > Math.Abs(matrix[pivot, col])) pivot = row;
            }
            if (Math.Abs(matrix[pivot, col]) < 1e-12) throw new InvalidOperationException("四点共线或重合，无法求单应变换");

            if (pivot != col)
            {
                for (var k = col; k <= n; k++)
                {
                    (matrix[col, k], matrix[pivot, k]) = (matrix[pivot, k], matrix[col, k]);
                }
            }

            var div = matrix[col, col];
            for (var k = col; k <= n; k++) matrix[col, k] /= div;

            for (var row = 0; row < n; row++)
            {
                if (row == col) continue;

                var factor = matrix[row, col];
                if (factor == 0) continue;

                for (var k = col; k <= n; k++) matrix[row, k] -= factor * matrix[col, k];
            }
        }

        var result = new Double[n];
        for (var i = 0; i < n; i++) result[i] = matrix[i, n];
        return result;
    }
}
