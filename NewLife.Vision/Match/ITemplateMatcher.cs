namespace NewLife.Vision;

/// <summary>模板匹配契约</summary>
/// <remarks>输入源图与模板，输出位置、分数、尺度与角度；实现应保证同一输入可重复得到同样结果。</remarks>
public interface ITemplateMatcher
{
    /// <summary>在源图中查找模板</summary>
    /// <param name="image">源图</param>
    /// <param name="template">模板图，通常从源图中裁出或来自标样</param>
    /// <param name="options">匹配选项，为空时使用默认选项</param>
    /// <returns>匹配结果，按分数从高到低排列；无命中时返回空列表</returns>
    IList<MatchResult> Match(VisionImage image, VisionImage template, MatchOptions options = null);
}
