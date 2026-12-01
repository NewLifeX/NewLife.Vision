namespace NewLife.Vision.Measure;

/// <summary>形状筛选条件</summary>
/// <remarks>
/// 按面积、长宽比、圆度与填充率过滤连通域，把"找到合格目标"这类判定从调用方代码里收进库内。
/// 所有条件都是闭区间，留空（null）表示不限制。
/// </remarks>
public sealed class ShapeCriteria
{
    /// <summary>最小面积</summary>
    public Int32? MinArea { get; set; }

    /// <summary>最大面积</summary>
    public Int32? MaxArea { get; set; }

    /// <summary>最小长宽比（长边比短边）</summary>
    public Double? MinAspectRatio { get; set; }

    /// <summary>最大长宽比</summary>
    public Double? MaxAspectRatio { get; set; }

    /// <summary>最小圆度，1 表示正圆</summary>
    public Double? MinCircularity { get; set; }

    /// <summary>最大圆度</summary>
    public Double? MaxCircularity { get; set; }

    /// <summary>最小填充率，面积占包围盒的比例</summary>
    public Double? MinFillRatio { get; set; }

    /// <summary>最大填充率</summary>
    public Double? MaxFillRatio { get; set; }

    /// <summary>判断形状是否满足全部条件</summary>
    /// <param name="shape">形状指标</param>
    /// <returns>满足所有已设置的条件时返回 true</returns>
    /// <exception cref="ArgumentNullException">形状为空时抛出</exception>
    /// <exception cref="InvalidOperationException">形状未包含测量结果时抛出</exception>
    public Boolean Match(ShapeMeasurement shape)
    {
        if (shape == null) throw new ArgumentNullException(nameof(shape));
        if (shape.Area <= 0) throw new InvalidOperationException("形状缺少测量结果，请开启 ComputeShapes");

        if (MinArea != null && shape.Area < MinArea.Value) return false;
        if (MaxArea != null && shape.Area > MaxArea.Value) return false;
        if (MinAspectRatio != null && shape.AspectRatio < MinAspectRatio.Value) return false;
        if (MaxAspectRatio != null && shape.AspectRatio > MaxAspectRatio.Value) return false;
        if (MinCircularity != null && shape.Circularity < MinCircularity.Value) return false;
        if (MaxCircularity != null && shape.Circularity > MaxCircularity.Value) return false;
        if (MinFillRatio != null && shape.FillRatio < MinFillRatio.Value) return false;
        if (MaxFillRatio != null && shape.FillRatio > MaxFillRatio.Value) return false;

        return true;
    }

    /// <summary>按条件筛选连通域</summary>
    /// <param name="components">连通域列表</param>
    /// <returns>满足条件的连通域</returns>
    /// <exception cref="ArgumentNullException">列表为空时抛出</exception>
    public IList<ConnectedComponent> Filter(IList<ConnectedComponent> components)
    {
        if (components == null) throw new ArgumentNullException(nameof(components));

        var list = new List<ConnectedComponent>();
        foreach (var item in components)
        {
            if (item?.Shape == null) continue;
            if (Match(item.Shape)) list.Add(item);
        }

        return list;
    }
}
