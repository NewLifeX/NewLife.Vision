using NewLife.Imaging.Processing;

namespace NewLife.Vision.Prep;

/// <summary>透视矫正步骤</summary>
/// <remarks>
/// 由图像中的四个角点求单应变换，把任意四边形区域映射成矩形，用于拍摄角度偏斜的标签、单据。
/// 采样用双线性插值，越界填背景色；输出尺寸未指定时按源四边形边长估算。
/// </remarks>
public sealed class PerspectivePreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Perspective";

    /// <summary>源图上的四个角点，顺序为左上、右上、右下、左下</summary>
    public VisionPoint[] Corners { get; set; }

    /// <summary>输出宽度，小于等于 0 时按四边形上下边平均长度估算</summary>
    public Int32 Width { get; set; }

    /// <summary>输出高度，小于等于 0 时按四边形左右边平均长度估算</summary>
    public Int32 Height { get; set; }

    /// <summary>越界填充的背景灰度，默认 255（白）</summary>
    public Byte Background { get; set; } = 255;

    /// <summary>按四个角点拉正区域</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>拉正后的矩形图像</returns>
    /// <exception cref="ArgumentException">角点数量不是 4 时抛出</exception>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var corners = Corners;
        if (corners == null || corners.Length != 4) throw new ArgumentException("透视矫正需要四个角点", nameof(Corners));

        var width = Width > 0 ? Width : (Int32)Math.Round((Distance(corners[0], corners[1]) + Distance(corners[3], corners[2])) / 2);
        var height = Height > 0 ? Height : (Int32)Math.Round((Distance(corners[0], corners[3]) + Distance(corners[1], corners[2])) / 2);
        width = Math.Max(1, width);
        height = Math.Max(1, height);

        // 求目标矩形到源四边形的映射，逐像素反向采样
        VisionPoint[] target =
        [
            new VisionPoint(0, 0),
            new VisionPoint(width - 1, 0),
            new VisionPoint(width - 1, height - 1),
            new VisionPoint(0, height - 1),
        ];
        var matrix = Homography.Solve(target, corners);

        var format = image.Format;
        var bytesPerPixel = image.BytesPerPixel;
        var stride = width * bytesPerPixel;
        var data = new Byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var (sx, sy) = Homography.Apply(matrix, x, y);
                var pixel = Homography.Sample(image, sx, sy, Background);
                Buffer.BlockCopy(pixel, 0, data, y * stride + x * bytesPerPixel, bytesPerPixel);
            }
        }

        if (context != null) context.Scale *= (Double)width / Math.Max(1, image.Width);

        return new VisionImage(data, 0, width, height, stride, format);
    }

    private static Double Distance(VisionPoint a, VisionPoint b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
