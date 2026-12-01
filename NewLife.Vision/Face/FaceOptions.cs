namespace NewLife.Vision;

/// <summary>人脸处理选项</summary>
public sealed class FaceOptions
{
    /// <summary>最低置信度，低于该值的候选被丢弃，默认 0</summary>
    public Double MinScore { get; set; }

    /// <summary>去重的交并比阈值，默认 0.3；小于等于 0 表示不去重</summary>
    public Double OverlapThreshold { get; set; } = 0.3;

    /// <summary>是否只保留通过活体判定的结果，默认 false</summary>
    public Boolean RequireLiveness { get; set; }

    /// <summary>最多返回的人脸数，小于等于 0 表示不限制</summary>
    public Int32 MaxResults { get; set; }
}
