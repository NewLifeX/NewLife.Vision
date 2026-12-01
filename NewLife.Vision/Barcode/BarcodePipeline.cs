namespace NewLife.Vision.Barcode;

/// <summary>条码管线</summary>
/// <remarks>在读取器之上做统一后处理：按内容与码制去重，并按最大结果数截断。</remarks>
public sealed class BarcodePipeline
{
    /// <summary>条码读取器</summary>
    public IBarcodeReader Reader { get; }

    /// <summary>以指定读取器创建管线</summary>
    /// <param name="reader">条码读取器</param>
    /// <exception cref="ArgumentNullException">读取器为空时抛出</exception>
    public BarcodePipeline(IBarcodeReader reader)
    {
        Reader = reader ?? throw new ArgumentNullException(nameof(reader));
    }

    /// <summary>读取图像中的条码并做后处理</summary>
    /// <param name="image">待解码图像</param>
    /// <param name="options">解码选项，为空时使用读取器默认值</param>
    /// <returns>去重并按最大结果数截断后的条码列表</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public IList<BarcodeResult> Read(VisionImage image, BarcodeOptions options = null)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var list = new List<BarcodeResult>();
        var results = Reader.Read(image, options);
        if (results != null)
        {
            var keys = new HashSet<String>();
            foreach (var item in results)
            {
                if (item == null) continue;

                var key = (Int32)item.Format + "\u0000" + item.Text;
                if (!keys.Add(key)) continue;

                list.Add(item);
            }
        }

        var max = options?.MaxResults ?? 0;
        if (max > 0 && list.Count > max) list.RemoveRange(max, list.Count - max);

        return list;
    }
}
