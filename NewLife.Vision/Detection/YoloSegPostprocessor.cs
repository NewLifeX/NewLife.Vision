namespace NewLife.Vision.Detection;

/// <summary>YOLOv8-seg 分割输出解码</summary>
/// <remarks>
/// 输入两路张量：预测张量按 [4 + 类别数 + 掩码系数] 行、锚点为列存放，原型张量按 [掩码系数, 高, 宽] 存放。
/// 每个目标的掩码由"系数 × 原型"的线性组合经 sigmoid 得到，再按包围盒在原图中的位置取样成等尺寸掩码。
/// 只做数学换算，推理由会话负责。
/// </remarks>
public static class YoloSegPostprocessor
{
    /// <summary>解码分割输出</summary>
    /// <param name="outputs">模型输出，第一路是预测、第二路是原型</param>
    /// <param name="anchorCount">预测张量的锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>带掩码的检测结果，未做非极大值抑制</returns>
    /// <exception cref="ArgumentNullException">输出或选项为空时抛出</exception>
    /// <exception cref="ArgumentException">输出路数或张量长度与选项不匹配时抛出</exception>
    public static IList<SegmentationResult> Decode(IList<Single[]> outputs, Int32 anchorCount, YoloSegOptions options)
    {
        if (outputs == null) throw new ArgumentNullException(nameof(outputs));
        if (options == null) throw new ArgumentNullException(nameof(options));
        if (anchorCount <= 0) throw new ArgumentOutOfRangeException(nameof(anchorCount));
        if (outputs.Count < 2) throw new ArgumentException("分割输出需要预测张量与原型张量两路", nameof(outputs));

        var maskCount = Math.Max(1, options.MaskCount);
        var maskWidth = Math.Max(1, options.MaskWidth);
        var maskHeight = Math.Max(1, options.MaskHeight);
        var stride = 4 + Math.Max(1, options.ClassCount) + maskCount;

        var predictions = outputs[0];
        var prototypes = outputs[1];
        if (predictions == null || prototypes == null) throw new ArgumentException("预测张量与原型张量不能为空", nameof(outputs));
        if (predictions.Length < anchorCount * stride) throw new ArgumentException($"预测张量长度 {predictions.Length} 小于 {anchorCount}×{stride}", nameof(outputs));
        if (prototypes.Length < maskCount * maskWidth * maskHeight) throw new ArgumentException($"原型张量长度 {prototypes.Length} 小于 {maskCount}×{maskWidth}×{maskHeight}", nameof(outputs));

        var scale = options.LetterboxScale > 0 ? options.LetterboxScale : 1;
        var results = new List<SegmentationResult>();
        var coefficients = new Single[maskCount];
        for (var n = 0; n < anchorCount; n++)
        {
            Single centerX, centerY, width, height;
            if (options.Transposed)
            {
                centerX = predictions[n];
                centerY = predictions[anchorCount + n];
                width = predictions[2 * anchorCount + n];
                height = predictions[3 * anchorCount + n];
            }
            else
            {
                var offset = n * stride;
                centerX = predictions[offset];
                centerY = predictions[offset + 1];
                width = predictions[offset + 2];
                height = predictions[offset + 3];
            }

            var classOffset = 4;
            var bestClass = 0;
            var bestScore = 0f;
            for (var c = 0; c < options.ClassCount; c++)
            {
                var classScore = options.Transposed ? predictions[(classOffset + c) * anchorCount + n] : predictions[n * stride + classOffset + c];
                if (classScore <= bestScore) continue;

                bestScore = classScore;
                bestClass = c;
            }
            if (bestScore < options.MinScore) continue;

            for (var k = 0; k < maskCount; k++)
            {
                coefficients[k] = options.Transposed ? predictions[(classOffset + options.ClassCount + k) * anchorCount + n] : predictions[n * stride + classOffset + options.ClassCount + k];
            }

            // 反 letterbox 得到原图上的框
            var x = (centerX - options.PadX) / scale - width / 2 / scale;
            var y = (centerY - options.PadY) / scale - height / 2 / scale;
            var boxWidth = Math.Max(1, (Int32)Math.Round(width / scale));
            var boxHeight = Math.Max(1, (Int32)Math.Round(height / scale));

            var result = new SegmentationResult
            {
                ClassId = bestClass,
                Label = options.Labels != null && bestClass < options.Labels.Length ? options.Labels[bestClass] : bestClass.ToString(),
                Score = bestScore,
                X = (Int32)Math.Round(x),
                Y = (Int32)Math.Round(y),
                Width = boxWidth,
                Height = boxHeight,
            };
            result.Mask = BuildMask(result, coefficients, prototypes, options);

            results.Add(result);
        }

        return results;
    }

    /// <summary>预测张量的期望长度</summary>
    /// <param name="anchorCount">锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>展平长度</returns>
    /// <exception cref="ArgumentNullException">选项为空时抛出</exception>
    public static Int32 ExpectedLength(Int32 anchorCount, YoloSegOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        return anchorCount * (4 + Math.Max(1, options.ClassCount) + Math.Max(1, options.MaskCount));
    }

    /// <summary>按包围盒在原图中的位置，从原型掩码取样成等尺寸二值掩码</summary>
    private static Byte[] BuildMask(SegmentationResult result, Single[] coefficients, Single[] prototypes, YoloSegOptions options)
    {
        var maskWidth = Math.Max(1, options.MaskWidth);
        var maskHeight = Math.Max(1, options.MaskHeight);
        var mask = new Byte[result.Width * result.Height];

        var scale = options.LetterboxScale > 0 ? options.LetterboxScale : 1;
        var inputWidth = options.InputWidth > 0 ? options.InputWidth : maskWidth;
        var inputHeight = options.InputHeight > 0 ? options.InputHeight : maskHeight;
        var ratioX = (Double)maskWidth / inputWidth;
        var ratioY = (Double)maskHeight / inputHeight;
        var threshold = options.MaskThreshold;

        for (var y = 0; y < result.Height; y++)
        {
            var sourceY = (result.Y + y + 0.5) * scale + options.PadY;
            var py = (Int32)Math.Floor(sourceY * ratioY);
            if (py < 0 || py >= maskHeight) continue;

            for (var x = 0; x < result.Width; x++)
            {
                var sourceX = (result.X + x + 0.5) * scale + options.PadX;
                var px = (Int32)Math.Floor(sourceX * ratioX);
                if (px < 0 || px >= maskWidth) continue;

                var logit = 0.0;
                for (var k = 0; k < coefficients.Length; k++) logit += coefficients[k] * prototypes[k * maskHeight * maskWidth + py * maskWidth + px];

                var value = 1 / (1 + Math.Exp(-logit));
                if (value >= threshold) mask[y * result.Width + x] = 255;
            }
        }

        return mask;
    }
}
