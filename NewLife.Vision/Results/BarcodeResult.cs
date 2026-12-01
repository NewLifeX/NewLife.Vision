namespace NewLife.Vision;

/// <summary>条码结果</summary>
public sealed class BarcodeResult
{
    /// <summary>条码内容</summary>
    public String Text { get; set; } = "";

    /// <summary>条码格式</summary>
    public BarcodeFormat Format { get; set; }

    /// <summary>包围盒左上角 X 坐标</summary>
    public Int32 X { get; set; }

    /// <summary>包围盒左上角 Y 坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>包围盒宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>包围盒高度</summary>
    public Int32 Height { get; set; }

    /// <summary>置信度，取值 0~1；引擎不提供时为 1</summary>
    public Double Score { get; set; } = 1;
}
