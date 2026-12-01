namespace NewLife.Vision;

/// <summary>文字识别结果</summary>
public sealed class OcrResult
{
    /// <summary>整段文本</summary>
    public String Text { get; set; } = "";

    /// <summary>文字区域列表</summary>
    public IList<TextRegion> Regions { get; set; } = [];

    /// <summary>识别耗时</summary>
    public TimeSpan Elapsed { get; set; }

    /// <summary>识别引擎名称</summary>
    public String Provider { get; set; } = "";
}
