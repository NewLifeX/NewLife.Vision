namespace NewLife.Vision.Detection;

/// <summary>模型输入预处理：等比缩放到网络输入尺寸并转成 NCHW 浮点张量</summary>
/// <remarks>沿用 YOLO 系列的 letterbox 约定：等比缩放后居中填充，输出缩放比例与填充量供坐标反算。</remarks>
internal static class ModelInput
{
    /// <summary>把图像装箱到目标尺寸，返回 NCHW 张量与反算参数</summary>
    public static (Single[] Tensor, Double Scale, Int32 PadX, Int32 PadY) Letterbox(VisionImage image, Int32 width, Int32 height, Single mean, Single std)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width), "模型输入尺寸必须为正");
        if (std <= 0) std = 1;

        var scale = Math.Min((Double)width / image.Width, (Double)height / image.Height);
        var scaledWidth = Math.Max(1, (Int32)Math.Round(image.Width * scale));
        var scaledHeight = Math.Max(1, (Int32)Math.Round(image.Height * scale));
        var padX = (width - scaledWidth) / 2;
        var padY = (height - scaledHeight) / 2;

        var tensor = new Single[3 * width * height];
        // 填充值取 114（YOLO 常用的灰边），再在有效区域写入缩放后的像素
        for (var i = 0; i < tensor.Length; i++) tensor[i] = (114 - mean) / std;

        for (var y = 0; y < scaledHeight; y++)
        {
            var sourceY = Math.Min(image.Height - 1, (Int32)(y / scale));
            var row = image.GetRowSpan(sourceY);
            var offset = (y + padY) * width + padX;
            for (var x = 0; x < scaledWidth; x++)
            {
                var sourceX = Math.Min(image.Width - 1, (Int32)(x / scale));
                ReadPixel(row, image.Format, sourceX, out var r, out var g, out var b);
                tensor[offset + x] = (r - mean) / std;
                tensor[width * height + offset + x] = (g - mean) / std;
                tensor[2 * width * height + offset + x] = (b - mean) / std;
            }
        }

        return (tensor, scale, padX, padY);
    }

    private static void ReadPixel(ReadOnlySpan<Byte> row, VisionPixelFormat format, Int32 x, out Single r, out Single g, out Single b)
    {
        switch (format)
        {
            case VisionPixelFormat.Gray8:
                r = g = b = row[x];
                break;
            case VisionPixelFormat.Rgb24:
                {
                    var i = x * 3;
                    r = row[i];
                    g = row[i + 1];
                    b = row[i + 2];
                    break;
                }
            case VisionPixelFormat.Bgr24:
                {
                    var i = x * 3;
                    b = row[i];
                    g = row[i + 1];
                    r = row[i + 2];
                    break;
                }
            case VisionPixelFormat.Rgba32:
                {
                    var i = x * 4;
                    r = row[i];
                    g = row[i + 1];
                    b = row[i + 2];
                    break;
                }
            default:
                {
                    var i = x * 4;
                    b = row[i];
                    g = row[i + 1];
                    r = row[i + 2];
                    break;
                }
        }
    }
}
