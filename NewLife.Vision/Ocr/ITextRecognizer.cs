namespace NewLife.Vision;

/// <summary>文字识别器契约</summary>
/// <remarks>实现方可以接入本地模型或云端服务，但公共 API 不得暴露具体引擎类型。</remarks>
public interface ITextRecognizer
{
    /// <summary>识别图像中的文字</summary>
    /// <param name="image">待识别图像</param>
    /// <param name="options">识别选项，为空时使用实现方默认值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>识别结果，包含整段文本与文字区域</returns>
    Task<OcrResult> RecognizeAsync(VisionImage image, OcrOptions options = null, CancellationToken cancellationToken = default);
}
