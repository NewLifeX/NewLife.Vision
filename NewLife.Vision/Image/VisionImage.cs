namespace NewLife.Vision;

/// <summary>视觉图像：一块像素缓冲区的只读视图</summary>
/// <remarks>
/// 只描述像素布局，不承担编解码与格式转换。<see cref="Offset"/> 与 <see cref="Stride"/> 允许直接包裹外部缓冲区，
/// 行尾填充不参与像素计算。
/// </remarks>
public sealed class VisionImage
{
    #region 属性
    /// <summary>像素缓冲区</summary>
    public Byte[] Data { get; }

    /// <summary>第一个像素在缓冲区中的字节偏移</summary>
    public Int32 Offset { get; }

    /// <summary>宽度（像素）</summary>
    public Int32 Width { get; }

    /// <summary>高度（像素）</summary>
    public Int32 Height { get; }

    /// <summary>行跨度（字节），包含行尾填充</summary>
    public Int32 Stride { get; }

    /// <summary>像素格式</summary>
    public VisionPixelFormat Format { get; }

    /// <summary>每像素字节数</summary>
    public Int32 BytesPerPixel => Format.GetBytesPerPixel();

    /// <summary>有效像素占用字节数（不含行尾填充）</summary>
    public Int32 PixelSize => Width * BytesPerPixel * Height;
    #endregion

    #region 构造
    /// <summary>以紧凑布局包裹像素缓冲区</summary>
    /// <param name="data">像素缓冲区</param>
    /// <param name="width">宽度（像素）</param>
    /// <param name="height">高度（像素）</param>
    /// <param name="format">像素格式</param>
    /// <exception cref="ArgumentNullException">缓冲区为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">宽高或偏移非法时抛出</exception>
    /// <exception cref="ArgumentException">缓冲区长度不足时抛出</exception>
    public VisionImage(Byte[] data, Int32 width, Int32 height, VisionPixelFormat format)
        : this(data, 0, width, height, width * format.GetBytesPerPixel(), format) { }

    /// <summary>以指定偏移与行跨度包裹像素缓冲区</summary>
    /// <param name="data">像素缓冲区</param>
    /// <param name="offset">第一个像素的字节偏移</param>
    /// <param name="width">宽度（像素）</param>
    /// <param name="height">高度（像素）</param>
    /// <param name="stride">行跨度（字节），小于等于 0 时按紧凑布局计算</param>
    /// <param name="format">像素格式</param>
    /// <exception cref="ArgumentNullException">缓冲区为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">宽高、偏移或行跨度非法时抛出</exception>
    /// <exception cref="ArgumentException">缓冲区长度不足时抛出</exception>
    public VisionImage(Byte[] data, Int32 offset, Int32 width, Int32 height, Int32 stride, VisionPixelFormat format)
    {
        if (data == null) throw new ArgumentNullException(nameof(data));
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), width, "宽度必须大于 0");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), height, "高度必须大于 0");
        if (offset < 0 || offset > data.Length) throw new ArgumentOutOfRangeException(nameof(offset), offset, "偏移超出缓冲区范围");

        var bytesPerPixel = format.GetBytesPerPixel();
        var minStride = width * bytesPerPixel;
        if (stride <= 0) stride = minStride;
        if (stride < minStride) throw new ArgumentOutOfRangeException(nameof(stride), stride, "行跨度不能小于每行像素字节数");

        var required = (Int64)offset + (Int64)stride * height;
        if (required > data.Length) throw new ArgumentException("像素缓冲区长度不足", nameof(data));

        Data = data;
        Offset = offset;
        Width = width;
        Height = height;
        Stride = stride;
        Format = format;
    }
    #endregion

    #region 方法
    /// <summary>创建指定尺寸和格式的紧凑图像</summary>
    /// <param name="width">宽度（像素）</param>
    /// <param name="height">高度（像素）</param>
    /// <param name="format">像素格式</param>
    /// <returns>已分配像素缓冲区的新图像</returns>
    /// <exception cref="ArgumentOutOfRangeException">宽高非法时抛出</exception>
    public static VisionImage Create(Int32 width, Int32 height, VisionPixelFormat format)
    {
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), width, "宽度必须大于 0");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), height, "高度必须大于 0");

        var stride = width * format.GetBytesPerPixel();
        return new VisionImage(new Byte[stride * height], 0, width, height, stride, format);
    }

    /// <summary>获取整幅图像的像素跨度（包含行尾填充）</summary>
    /// <returns>从 <see cref="Offset"/> 开始、覆盖全部行的像素跨度</returns>
    public Span<Byte> GetPixelSpan() => Data.AsSpan(Offset, Stride * Height);

    /// <summary>获取指定行的像素跨度（不含行尾填充）</summary>
    /// <param name="y">行号，从 0 开始</param>
    /// <returns>该行的像素跨度</returns>
    /// <exception cref="ArgumentOutOfRangeException">行号超出范围时抛出</exception>
    public Span<Byte> GetRowSpan(Int32 y)
    {
        if (y < 0 || y >= Height) throw new ArgumentOutOfRangeException(nameof(y), y, "行号超出范围");

        return Data.AsSpan(Offset + y * Stride, Width * BytesPerPixel);
    }

    /// <summary>复制为紧凑布局的新图像</summary>
    /// <returns>与当前图像同尺寸同格式的新实例，行尾填充被去除</returns>
    public VisionImage Clone()
    {
        var stride = Width * BytesPerPixel;
        var data = new Byte[stride * Height];
        for (var y = 0; y < Height; y++)
        {
            GetRowSpan(y).CopyTo(data.AsSpan(y * stride));
        }

        return new VisionImage(data, 0, Width, Height, stride, Format);
    }
    #endregion
}
