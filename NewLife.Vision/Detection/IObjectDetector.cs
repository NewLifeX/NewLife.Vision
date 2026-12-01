namespace NewLife.Vision;

/// <summary>目标检测契约</summary>
/// <remarks>
/// 引擎只负责出候选（类别、包围盒、分数），过滤、抑制与截断统一由 <c>DetectionPipeline</c> 完成，
/// 换引擎不改变调用方拿到结果的形状。
/// </remarks>
public interface IObjectDetector
{
    /// <summary>检测图像中的目标</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">检测选项，为空时使用引擎默认值</param>
    /// <returns>检测结果，按引擎自身顺序返回，未做抑制</returns>
    IList<DetectionResult> Detect(VisionImage image, DetectionOptions options = null);
}
