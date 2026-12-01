namespace NewLife.Vision;

/// <summary>图像质量指标</summary>
public sealed class ImageQuality
{
    /// <summary>清晰度，取拉普拉斯响应的方差，越大越清晰</summary>
    public Double Sharpness { get; set; }

    /// <summary>平均灰度，范围 0~255</summary>
    public Double Brightness { get; set; }

    /// <summary>灰度标准差，反映整体对比度</summary>
    public Double Contrast { get; set; }

    /// <summary>过曝像素比例，灰度大于等于 250 视为过曝</summary>
    public Double OverexposedRatio { get; set; }

    /// <summary>欠曝像素比例，灰度小于等于 5 视为欠曝</summary>
    public Double UnderexposedRatio { get; set; }

    /// <summary>图像宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>图像高度</summary>
    public Int32 Height { get; set; }
}
