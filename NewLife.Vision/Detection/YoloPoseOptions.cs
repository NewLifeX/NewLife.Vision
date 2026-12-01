namespace NewLife.Vision.Detection;

/// <summary>YOLO 姿态输出解码选项</summary>
public sealed class YoloPoseOptions : YoloOptions
{
    /// <summary>每个目标的关键点数量，COCO 默认 17</summary>
    public Int32 KeypointCount { get; set; } = 17;
}
