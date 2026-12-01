namespace NewLife.Vision.Ocr;

/// <summary>OCR 管线</summary>
/// <remarks>在识别器之上做统一后处理：置信度过滤、区域排序与整段文本合并，使不同引擎输出结构一致。</remarks>
public sealed class OcrPipeline
{
    /// <summary>文字识别器</summary>
    public ITextRecognizer Recognizer { get; }

    /// <summary>以指定识别器创建管线</summary>
    /// <param name="recognizer">文字识别器</param>
    /// <exception cref="ArgumentNullException">识别器为空时抛出</exception>
    public OcrPipeline(ITextRecognizer recognizer)
    {
        Recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
    }

    /// <summary>识别图像中的文字并做后处理</summary>
    /// <param name="image">待识别图像</param>
    /// <param name="options">识别选项，为空时使用识别器默认值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>排序、过滤并合并文本后的识别结果</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    /// <exception cref="InvalidOperationException">识别器返回空结果时抛出</exception>
    public async Task<OcrResult> RecognizeAsync(VisionImage image, OcrOptions options = null, CancellationToken cancellationToken = default)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var result = await Recognizer.RecognizeAsync(image, options, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("文字识别器返回空结果");

        var minScore = options?.MinScore ?? 0;
        var regions = new List<TextRegion>();
        if (result.Regions != null)
        {
            foreach (var item in result.Regions)
            {
                if (item == null) continue;
                if (minScore > 0 && item.Score < minScore) continue;
                regions.Add(item);
            }
        }

        var sorted = OcrTextMerger.Sort(regions);
        var text = OcrTextMerger.Merge(sorted);
        if (text.Length == 0 && !String.IsNullOrEmpty(result.Text)) text = result.Text;

        return new OcrResult
        {
            Text = text,
            Regions = sorted,
            Elapsed = result.Elapsed,
            Provider = result.Provider,
        };
    }
}
