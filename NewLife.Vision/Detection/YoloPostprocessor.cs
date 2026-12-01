namespace NewLife.Vision.Detection;

/// <summary>YOLO 输出解码</summary>
/// <remarks>
/// 把 YOLOv5/YOLOv8 的原始输出张量解码成检测框：按行或按列取出中心点与宽高，
/// 取类别分数（v5 再乘目标置信度），再按 letterbox 参数换算回原图坐标。
/// 只做数学换算，不依赖推理引擎；拿到张量后直接对接 <see cref="DetectionPipeline"/> 做抑制与截断。
/// </remarks>
public static class YoloPostprocessor
{
    /// <summary>解析原始输出张量</summary>
    /// <param name="output">展平的输出张量</param>
    /// <param name="anchorCount">锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>检测结果，未做非极大值抑制</returns>
    /// <exception cref="ArgumentNullException">输出或选项为空时抛出</exception>
    /// <exception cref="ArgumentException">输出长度与锚点数量、类别数量不匹配时抛出</exception>
    public static IList<DetectionResult> Decode(Single[] output, Int32 anchorCount, YoloOptions options)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (options == null) throw new ArgumentNullException(nameof(options));
        if (anchorCount <= 0) throw new ArgumentOutOfRangeException(nameof(anchorCount));

        var stride = 4 + (options.HasObjectness ? 1 : 0) + Math.Max(1, options.ClassCount);
        if (output.Length < anchorCount * stride) throw new ArgumentException($"输出长度 {output.Length} 小于锚点数量与通道数的乘积 {anchorCount * stride}");

        var scale = options.LetterboxScale > 0 ? options.LetterboxScale : 1;
        var results = new List<DetectionResult>();
        for (var n = 0; n < anchorCount; n++)
        {
            Single centerX, centerY, width, height, objectness;
            if (options.Transposed)
            {
                centerX = output[0 * anchorCount + n];
                centerY = output[1 * anchorCount + n];
                width = output[2 * anchorCount + n];
                height = output[3 * anchorCount + n];
                objectness = options.HasObjectness ? output[4 * anchorCount + n] : 1;
            }
            else
            {
                var offset = n * stride;
                centerX = output[offset];
                centerY = output[offset + 1];
                width = output[offset + 2];
                height = output[offset + 3];
                objectness = options.HasObjectness ? output[offset + 4] : 1;
            }

            var classOffset = 4 + (options.HasObjectness ? 1 : 0);
            var bestClass = 0;
            var bestScore = 0f;
            for (var c = 0; c < options.ClassCount; c++)
            {
                var classScore = options.Transposed ? output[(classOffset + c) * anchorCount + n] : output[n * stride + classOffset + c];
                if (classScore <= bestScore) continue;

                bestScore = classScore;
                bestClass = c;
            }

            var confidence = bestScore * objectness;
            if (confidence < options.MinScore) continue;

            // 反 letterbox：先去填充再除缩放
            var x = (centerX - options.PadX) / scale - width / 2 / scale;
            var y = (centerY - options.PadY) / scale - height / 2 / scale;
            results.Add(new DetectionResult
            {
                ClassId = bestClass,
                Label = options.Labels != null && bestClass < options.Labels.Length ? options.Labels[bestClass] : bestClass.ToString(),
                Score = confidence,
                X = (Int32)Math.Round(x),
                Y = (Int32)Math.Round(y),
                Width = (Int32)Math.Round(width / scale),
                Height = (Int32)Math.Round(height / scale),
            });
        }

        return results;
    }

    /// <summary>按锚点数与类别数计算输出长度，便于调用方校验张量尺寸</summary>
    /// <param name="anchorCount">锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>期望的展平长度</returns>
    /// <exception cref="ArgumentNullException">选项为空时抛出</exception>
    public static Int32 ExpectedLength(Int32 anchorCount, YoloOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        return anchorCount * (4 + (options.HasObjectness ? 1 : 0) + Math.Max(1, options.ClassCount));
    }
}
