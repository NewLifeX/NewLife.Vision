namespace NewLife.Vision;

/// <summary>条码读取器契约</summary>
/// <remarks>实现方可以接入任意解码引擎，但公共 API 不得暴露具体引擎类型。</remarks>
public interface IBarcodeReader
{
    /// <summary>读取图像中的条码</summary>
    /// <param name="image">待解码图像</param>
    /// <param name="options">解码选项，为空时使用实现方默认值</param>
    /// <returns>解码结果列表，未找到时返回空列表</returns>
    IList<BarcodeResult> Read(VisionImage image, BarcodeOptions options = null);
}
