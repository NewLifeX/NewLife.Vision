namespace NewLife.Vision;

/// <summary>文字区域</summary>
public sealed class TextRegion
{
    /// <summary>区域内文字</summary>
    public String Text { get; set; } = "";

    /// <summary>置信度，取值 0~1</summary>
    public Double Score { get; set; }

    /// <summary>左上角 X 坐标</summary>
    public Int32 X { get; set; }

    /// <summary>左上角 Y 坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>区域宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>区域高度</summary>
    public Int32 Height { get; set; }

    /// <summary>文字倾斜角度（度），0 表示水平</summary>
    public Double Angle { get; set; }
}
