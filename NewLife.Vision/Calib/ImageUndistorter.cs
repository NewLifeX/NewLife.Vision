namespace NewLife.Vision.Calib;

/// <summary>畸变矫正重映射</summary>
/// <remarks>
/// 按目标像素反查源像素：理想归一化坐标反解出畸变坐标，再换算回源图像素做双线性采样。
/// 输出与输入同尺寸同格式，落在源图之外的像素填 <see cref="Fill"/>（默认 0）。
/// </remarks>
public sealed class ImageUndistorter
{
    /// <summary>越界像素的填充值，默认 0</summary>
    public Byte Fill { get; set; }

    /// <summary>反解畸变的迭代次数，默认 20</summary>
    public Int32 Iterations { get; set; } = 20;

    /// <summary>矫正图像畸变</summary>
    /// <param name="image">输入图像</param>
    /// <param name="intrinsics">相机内参与畸变系数</param>
    /// <returns>矫正后的图像，与输入同尺寸同格式</returns>
    /// <exception cref="ArgumentNullException">图像或内参为空时抛出</exception>
    /// <exception cref="ArgumentException">焦距不为正时抛出</exception>
    public VisionImage Undistort(VisionImage image, CameraIntrinsics intrinsics)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (intrinsics == null) throw new ArgumentNullException(nameof(intrinsics));
        if (intrinsics.Fx <= 0 || intrinsics.Fy <= 0) throw new ArgumentException("焦距必须为正，请检查内参", nameof(intrinsics));

        var width = image.Width;
        var height = image.Height;
        var bpp = image.Format.GetBytesPerPixel();
        var output = VisionImage.Create(width, height, image.Format);
        if (Fill != 0)
        {
            for (var y = 0; y < height; y++) output.GetRowSpan(y).Fill(Fill);
        }

        for (var y = 0; y < height; y++)
        {
            var row = output.GetRowSpan(y);
            for (var x = 0; x < width; x++)
            {
                var (xd, yd) = intrinsics.Undistort((x - intrinsics.Cx) / intrinsics.Fx, (y - intrinsics.Cy) / intrinsics.Fy, Iterations);
                var (u, v) = intrinsics.ToPixel(xd, yd);

                Sample(image, bpp, u, v, row.Slice(x * bpp, bpp));
            }
        }

        return output;
    }

    private static void Sample(VisionImage image, Int32 bpp, Double u, Double v, Span<Byte> target)
    {
        if (u < 0 || v < 0 || u > image.Width - 1 || v > image.Height - 1) return;

        var x0 = (Int32)u;
        var y0 = (Int32)v;
        var x1 = Math.Min(image.Width - 1, x0 + 1);
        var y1 = Math.Min(image.Height - 1, y0 + 1);
        var fx = u - x0;
        var fy = v - y0;

        var top = image.GetRowSpan(y0);
        var bottom = image.GetRowSpan(y1);
        for (var c = 0; c < bpp; c++)
        {
            var value = top[x0 * bpp + c] * (1 - fx) * (1 - fy)
                + top[x1 * bpp + c] * fx * (1 - fy)
                + bottom[x0 * bpp + c] * (1 - fx) * fy
                + bottom[x1 * bpp + c] * fx * fy;
            target[c] = value <= 0 ? (Byte)0 : value >= 255 ? (Byte)255 : (Byte)Math.Round(value);
        }
    }
}
