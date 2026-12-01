namespace NewLife.Vision;

/// <summary>视觉识别聚合结果</summary>
/// <remarks>用于把文字、条码等单项结果合并为一次输出的场景，例如工业相机一次触发后的识别。</remarks>
public sealed class VisionResult
{
    /// <summary>整段文本</summary>
    public String Text { get; set; } = "";

    /// <summary>文字区域列表</summary>
    public IList<TextRegion> Regions { get; set; } = [];

    /// <summary>条码结果列表</summary>
    public IList<BarcodeResult> Barcodes { get; set; } = [];

    /// <summary>总耗时</summary>
    public TimeSpan Elapsed { get; set; }

    /// <summary>参与本次识别的引擎名称</summary>
    public String Provider { get; set; } = "";
}
