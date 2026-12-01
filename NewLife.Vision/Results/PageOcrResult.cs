namespace NewLife.Vision;

/// <summary>单页识别结果</summary>
public sealed class PageOcrResult
{
    /// <summary>页序号，从 0 开始</summary>
    public Int32 Page { get; set; }

    /// <summary>该页识别结果</summary>
    public OcrResult Result { get; set; }

    /// <summary>该页文本</summary>
    public String Text => Result?.Text ?? "";
}
