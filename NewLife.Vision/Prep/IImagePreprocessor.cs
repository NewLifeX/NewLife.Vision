namespace NewLife.Vision.Prep;

/// <summary>图像预处理步骤契约</summary>
/// <remarks>
/// 步骤本身不带运行期状态，同一个实例可并发调用；需要跨步骤传递的几何与阈值信息放在 <see cref="PreprocessContext"/>。
/// 像素算子优先复用 NewLife.Imaging 的 <c>ImageProcessor</c>，本库只补识别链路特有的估计与矫正。
/// </remarks>
public interface IImagePreprocessor
{
    /// <summary>步骤名称，用于结果追踪</summary>
    String Name { get; }

    /// <summary>处理图像</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>处理后的图像；不需要改动时可返回输入本身</returns>
    VisionImage Process(VisionImage image, PreprocessContext context);
}
