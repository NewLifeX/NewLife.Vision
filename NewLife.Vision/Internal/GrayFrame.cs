namespace NewLife.Vision.Internal;

/// <summary>灰度帧：解码器内部使用的紧凑灰度图与二值化结果</summary>
internal sealed class GrayFrame
{
    #region 属性
    /// <summary>像素宽度</summary>
    public Int32 Width { get; }

    /// <summary>像素高度</summary>
    public Int32 Height { get; }

    /// <summary>灰度像素，按行紧密排列</summary>
    public Byte[] Pixels { get; }

    /// <summary>二值阈值，像素小于等于该值视为黑色</summary>
    public Int32 Threshold { get; }
    #endregion

    #region 构造
    private GrayFrame(Int32 width, Int32 height, Byte[] pixels, Int32 threshold)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
        Threshold = threshold;
    }
    #endregion

    #region 方法
    /// <summary>以已有灰度像素创建灰度帧，并自动计算 Otsu 阈值</summary>
    /// <param name="width">像素宽度</param>
    /// <param name="height">像素高度</param>
    /// <param name="pixels">灰度像素，按行紧密排列</param>
    /// <returns>灰度帧</returns>
    public static GrayFrame Create(Int32 width, Int32 height, Byte[] pixels) => new(width, height, pixels, Otsu(pixels));

    /// <summary>把视觉图像转换为灰度帧，并用 Otsu 计算全局阈值</summary>
    /// <param name="image">视觉图像</param>
    /// <returns>灰度帧</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">像素格式不支持时抛出</exception>
    public static GrayFrame FromImage(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var width = image.Width;
        var height = image.Height;
        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var row = image.GetRowSpan(y);
            var offset = y * width;
            switch (image.Format)
            {
                case VisionPixelFormat.Gray8:
                    for (var x = 0; x < width; x++) pixels[offset + x] = row[x];
                    break;
                case VisionPixelFormat.Rgb24:
                    for (var x = 0; x < width; x++)
                    {
                        var i = x * 3;
                        pixels[offset + x] = (Byte)((299 * row[i] + 587 * row[i + 1] + 114 * row[i + 2]) / 1000);
                    }
                    break;
                case VisionPixelFormat.Bgr24:
                    for (var x = 0; x < width; x++)
                    {
                        var i = x * 3;
                        pixels[offset + x] = (Byte)((299 * row[i + 2] + 587 * row[i + 1] + 114 * row[i]) / 1000);
                    }
                    break;
                case VisionPixelFormat.Rgba32:
                    for (var x = 0; x < width; x++)
                    {
                        var i = x * 4;
                        pixels[offset + x] = (Byte)((299 * row[i] + 587 * row[i + 1] + 114 * row[i + 2]) / 1000);
                    }
                    break;
                case VisionPixelFormat.Bgra32:
                    for (var x = 0; x < width; x++)
                    {
                        var i = x * 4;
                        pixels[offset + x] = (Byte)((299 * row[i + 2] + 587 * row[i + 1] + 114 * row[i]) / 1000);
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(image), image.Format, "不支持的像素格式");
            }
        }

        return new GrayFrame(width, height, pixels, Otsu(pixels));
    }

    /// <summary>判断指定像素是否为黑色</summary>
    /// <param name="x">横坐标</param>
    /// <param name="y">纵坐标</param>
    /// <returns>像素亮度不大于阈值时为 true</returns>
    public Boolean IsBlack(Int32 x, Int32 y) => Pixels[y * Width + x] <= Threshold;

    /// <summary>用 Otsu 法计算全局二值阈值</summary>
    /// <param name="pixels">灰度像素</param>
    /// <returns>阈值，像素小于等于该值视为黑色</returns>
    public static Int32 Otsu(Byte[] pixels)
    {
        var histogram = new Int32[256];
        foreach (var item in pixels) histogram[item]++;

        var total = pixels.Length;
        var sum = 0.0;
        for (var i = 0; i < 256; i++) sum += i * (Double)histogram[i];

        var sumB = 0.0;
        var weightB = 0;
        var best = 0.0;
        var threshold = 127;
        for (var i = 0; i < 256; i++)
        {
            weightB += histogram[i];
            if (weightB == 0) continue;

            var weightF = total - weightB;
            if (weightF == 0) break;

            sumB += i * (Double)histogram[i];
            var meanB = sumB / weightB;
            var meanF = (sum - sumB) / weightF;
            var between = (Double)weightB * weightF * (meanB - meanF) * (meanB - meanF);
            if (between > best)
            {
                best = between;
                threshold = i;
            }
        }

        return threshold;
    }

    /// <summary>按目标尺寸重采样，最近邻取值</summary>
    /// <param name="width">目标宽度</param>
    /// <param name="height">目标高度</param>
    /// <returns>缩放后的灰度帧</returns>
    public GrayFrame ResizeTo(Int32 width, Int32 height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "目标尺寸必须为正");

        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Min(Height - 1, (Int32)((Int64)y * Height / height));
            var offset = y * width;
            var source = sy * Width;
            for (var x = 0; x < width; x++)
            {
                var sx = Math.Min(Width - 1, (Int32)((Int64)x * Width / width));
                pixels[offset + x] = Pixels[source + sx];
            }
        }

        return Create(width, height, pixels);
    }

    /// <summary>按最长边等比缩小，用于估角与粗匹配等只看轮廓的场景</summary>
    /// <param name="maxSide">最长边上限</param>
    /// <returns>缩小后的灰度帧；未超限时返回自身</returns>
    public GrayFrame Scale(Int32 maxSide)
    {
        if (maxSide <= 0 || Math.Max(Width, Height) <= maxSide) return this;

        var scale = (Double)maxSide / Math.Max(Width, Height);
        var width = Math.Max(1, (Int32)(Width * scale));
        var height = Math.Max(1, (Int32)(Height * scale));
        var pixels = new Byte[width * height];
        for (var y = 0; y < height; y++)
        {
            var sy = Math.Min(Height - 1, (Int32)(y / scale));
            for (var x = 0; x < width; x++)
            {
                var sx = Math.Min(Width - 1, (Int32)(x / scale));
                pixels[y * width + x] = Pixels[sy * Width + sx];
            }
        }

        return Create(width, height, pixels);
    }

    /// <summary>把灰度帧转置，用于解码旋转 90/270 度的条码</summary>
    /// <returns>宽高互换的新灰度帧</returns>
    public GrayFrame Transpose()    {
        var width = Height;
        var height = Width;
        var pixels = new Byte[width * height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++) pixels[x * width + y] = Pixels[y * Width + x];
        }
        return new GrayFrame(width, height, pixels, Threshold);
    }

    /// <summary>把指定行转换为黑白游程长度（从左到右）</summary>
    /// <param name="y">行号</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <returns>游程长度数组</returns>
    public Int32[] GetRuns(Int32 y, out Boolean startBlack)
    {
        var width = Width;
        var offset = y * width;
        var runs = new List<Int32>(width / 2 + 1);
        var black = Pixels[offset] <= Threshold;
        startBlack = black;
        var count = 0;
        for (var x = 0; x < width; x++)
        {
            var current = Pixels[offset + x] <= Threshold;
            if (current == black)
            {
                count++;
            }
            else
            {
                runs.Add(count);
                count = 1;
                black = current;
            }
        }
        runs.Add(count);

        return runs.ToArray();
    }

    /// <summary>把指定行转换为黑白游程长度（从右到左，用于镜像/旋转条码）</summary>
    /// <param name="y">行号</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <returns>游程长度数组</returns>
    public Int32[] GetRunsReverse(Int32 y, out Boolean startBlack)
    {
        var width = Width;
        var offset = y * width + width - 1;
        var runs = new List<Int32>(width / 2 + 1);
        var black = Pixels[offset] <= Threshold;
        startBlack = black;
        var count = 0;
        for (var x = width - 1; x >= 0; x--)
        {
            var current = Pixels[y * width + x] <= Threshold;
            if (current == black)
            {
                count++;
            }
            else
            {
                runs.Add(count);
                count = 1;
                black = current;
            }
        }
        runs.Add(count);

        return runs.ToArray();
    }
    #endregion
}
