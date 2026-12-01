namespace NewLife.Vision;

/// <summary>文档页来源</summary>
/// <remarks>渲染能力由调用方提供（PDF/Office 渲染器、截图或扫描件），Vision 只负责逐页识别与结果汇总。</remarks>
public interface IDocumentPageSource
{
    /// <summary>页数</summary>
    Int32 PageCount { get; }

    /// <summary>渲染指定页</summary>
    /// <param name="index">页序号，从 0 开始</param>
    /// <returns>该页的视觉图像</returns>
    VisionImage RenderPage(Int32 index);
}
