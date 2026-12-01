namespace NewLife.Vision;

/// <summary>人脸检测契约</summary>
/// <remarks>只输出位置、置信度与关键点；特征向量不进入核心结果模型，比对走 <see cref="IFaceMatcher"/>。</remarks>
public interface IFaceDetector
{
    /// <summary>检测图像中的人脸</summary>
    /// <param name="image">输入图像</param>
    /// <param name="options">人脸选项，为空时使用引擎默认值</param>
    /// <returns>人脸候选，按引擎自身顺序返回</returns>
    IList<FaceResult> Detect(VisionImage image, FaceOptions options = null);
}
