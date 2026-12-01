namespace NewLife.Vision.Detection;

/// <summary>YOLO 输出解码选项</summary>
public class YoloOptions
{
    /// <summary>类别数量，默认 80（COCO）</summary>
    public Int32 ClassCount { get; set; } = 80;

    /// <summary>输出是否包含目标置信度列，YOLOv5 为 true，YOLOv8 为 false</summary>
    public Boolean HasObjectness { get; set; }

    /// <summary>输出是否为 [通道, 锚点] 转置布局，YOLOv8 常见为 true</summary>
    public Boolean Transposed { get; set; } = true;

    /// <summary>最低分数，低于该值的候选丢弃，默认 0.25</summary>
    public Double MinScore { get; set; } = 0.25;

    /// <summary>类别名称，为空时用类别编号作名称</summary>
    public String[] Labels { get; set; }

    /// <summary>letterbox 缩放比例，1 表示未缩放</summary>
    public Double LetterboxScale { get; set; } = 1;

    /// <summary>letterbox 左侧填充像素</summary>
    public Int32 PadX { get; set; }

    /// <summary>letterbox 顶部填充像素</summary>
    public Int32 PadY { get; set; }
}
