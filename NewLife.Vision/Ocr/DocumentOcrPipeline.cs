namespace NewLife.Vision.Ocr;

/// <summary>文档页识别管线</summary>
/// <remarks>
/// 按页调用渲染器取图、逐页识别、汇总成整篇文本。渲染交给 <see cref="IDocumentPageSource"/>，
/// 核心不引入 PDF/Office 依赖；单页失败不中断整篇，失败页在结果里保留空文本并由调用方按需重试。
/// </remarks>
public sealed class DocumentOcrPipeline
{
    /// <summary>文字识别器</summary>
    public ITextRecognizer Recognizer { get; }

    /// <summary>以指定识别器创建管线</summary>
    /// <param name="recognizer">文字识别器</param>
    /// <exception cref="ArgumentNullException">识别器为空时抛出</exception>
    public DocumentOcrPipeline(ITextRecognizer recognizer) => Recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));

    /// <summary>逐页识别整篇文档</summary>
    /// <param name="source">文档页来源</param>
    /// <param name="options">识别选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐页结果，按页序号排列</returns>
    /// <exception cref="ArgumentNullException">页来源为空时抛出</exception>
    public async Task<IList<PageOcrResult>> RecognizeAsync(IDocumentPageSource source, OcrOptions options = null, CancellationToken cancellationToken = default)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        var list = new List<PageOcrResult>(Math.Max(0, source.PageCount));
        for (var page = 0; page < source.PageCount; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var image = source.RenderPage(page);
            if (image == null)
            {
                list.Add(new PageOcrResult { Page = page, Result = new OcrResult() });
                continue;
            }

            var result = await Recognizer.RecognizeAsync(image, options, cancellationToken).ConfigureAwait(false);
            list.Add(new PageOcrResult { Page = page, Result = result ?? new OcrResult() });
        }

        return list;
    }

    /// <summary>把逐页结果拼成整篇文本，页间用空行分隔</summary>
    /// <param name="pages">逐页结果</param>
    /// <returns>整篇文本</returns>
    /// <exception cref="ArgumentNullException">逐页结果为空时抛出</exception>
    public static String MergeText(IList<PageOcrResult> pages)
    {
        if (pages == null) throw new ArgumentNullException(nameof(pages));

        var text = new System.Text.StringBuilder();
        foreach (var page in pages)
        {
            if (page == null || String.IsNullOrEmpty(page.Text)) continue;
            if (text.Length > 0) text.Append("\n\n");

            text.Append(page.Text);
        }

        return text.ToString();
    }
}
