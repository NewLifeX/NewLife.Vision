namespace NewLife.Vision;

/// <summary>文字识别选项</summary>
public sealed class OcrOptions
{
    /// <summary>语言提示（BCP-47 或引擎自定义代码），默认 zh-CN</summary>
    public String Language { get; set; } = "zh-CN";

    /// <summary>最低置信度，低于该值的区域被丢弃，默认 0 表示不过滤</summary>
    public Double MinScore { get; set; }

    /// <summary>是否允许旋转文字，默认 true</summary>
    public Boolean EnableRotation { get; set; } = true;

    /// <summary>是否检测整图方向，默认 true</summary>
    public Boolean DetectOrientation { get; set; } = true;

    /// <summary>输入图像最长边限制（像素），小于等于 0 表示不缩放</summary>
    public Int32 MaxSideLength { get; set; }
}
