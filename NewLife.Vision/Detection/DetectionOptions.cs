namespace NewLife.Vision;

/// <summary>目标检测选项</summary>
public sealed class DetectionOptions
{
    /// <summary>最低置信度，低于该值的目标被丢弃，默认 0</summary>
    public Double MinScore { get; set; }

    /// <summary>非极大值抑制的交并比阈值，默认 0.45；小于等于 0 表示不做抑制</summary>
    public Double NmsThreshold { get; set; } = 0.45;

    /// <summary>只保留这些类别编号，为空表示不限制</summary>
    public Int32[] ClassIds { get; set; }

    /// <summary>最多返回的目标数，小于等于 0 表示不限制</summary>
    public Int32 MaxResults { get; set; }
}
