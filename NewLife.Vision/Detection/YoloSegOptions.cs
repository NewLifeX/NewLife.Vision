namespace NewLife.Vision.Detection;

/// <summary>YOLO 分割输出解码选项</summary>
public sealed class YoloSegOptions : YoloOptions
{
    /// <summary>掩码系数通道数，YOLOv8-seg 默认 32</summary>
    public Int32 MaskCount { get; set; } = 32;

    /// <summary>原型掩码宽度（像素），YOLOv8-seg 在 640 输入下通常是 160</summary>
    public Int32 MaskWidth { get; set; } = 160;

    /// <summary>原型掩码高度（像素）</summary>
    public Int32 MaskHeight { get; set; } = 160;

    /// <summary>模型输入宽度，用于把原图坐标换算到原型坐标；小于等于 0 表示原型与原图 1:1</summary>
    public Int32 InputWidth { get; set; }

    /// <summary>模型输入高度，用于把原图坐标换算到原型坐标；小于等于 0 表示原型与原图 1:1</summary>
    public Int32 InputHeight { get; set; }

    /// <summary>掩码判定阈值，sigmoid 后大于等于该值算目标，默认 0.5</summary>
    public Double MaskThreshold { get; set; } = 0.5;
}
