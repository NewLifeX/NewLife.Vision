namespace NewLife.Vision;

/// <summary>模板匹配选项</summary>
public sealed class MatchOptions
{
    /// <summary>最低分数（归一化相关系数），低于该值不算命中，默认 0.7</summary>
    public Double MinScore { get; set; } = 0.7;

    /// <summary>最多返回的结果数，默认 1</summary>
    public Int32 MaxResults { get; set; } = 1;

    /// <summary>去重半径（像素），小于等于 0 时取模板短边的一半</summary>
    public Double SuppressionRadius { get; set; }

    /// <summary>候选尺度，按模板边长等比缩放，为空表示只用原始尺度</summary>
    public Double[] Scales { get; set; }

    /// <summary>候选角度（度），正值表示旋转后参与匹配，为空表示只匹配未旋转模板</summary>
    public Double[] Angles { get; set; }

    /// <summary>粗匹配时图像的最长边，默认 320；越小越快、定位越粗</summary>
    public Int32 CoarseMaxSide { get; set; } = 320;
}
