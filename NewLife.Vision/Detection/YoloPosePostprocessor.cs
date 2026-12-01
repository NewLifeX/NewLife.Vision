namespace NewLife.Vision.Detection;

/// <summary>YOLOv8-pose 姿态输出解码</summary>
/// <remarks>
/// 每个锚点占 4 + 类别数 + 3×关键点数 个通道：中心点与宽高、类别分数、以及每个关键点的 x/y/score。
/// 关键点坐标与包围盒一样按 letterbox 反算回原图，只做数学换算，推理由会话负责。
/// </remarks>
public static class YoloPosePostprocessor
{
    /// <summary>解码姿态输出</summary>
    /// <param name="output">展平的输出张量</param>
    /// <param name="anchorCount">锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>带关键点的检测结果，未做非极大值抑制</returns>
    /// <exception cref="ArgumentNullException">输出或选项为空时抛出</exception>
    /// <exception cref="ArgumentException">输出长度与锚点、类别、关键点数量不匹配时抛出</exception>
    public static IList<PoseResult> Decode(Single[] output, Int32 anchorCount, YoloPoseOptions options)
    {
        if (output == null) throw new ArgumentNullException(nameof(output));
        if (options == null) throw new ArgumentNullException(nameof(options));
        if (anchorCount <= 0) throw new ArgumentOutOfRangeException(nameof(anchorCount));

        var keypointCount = Math.Max(0, options.KeypointCount);
        var stride = 4 + Math.Max(1, options.ClassCount) + keypointCount * 3;
        if (output.Length < anchorCount * stride) throw new ArgumentException($"输出长度 {output.Length} 小于 {anchorCount}×{stride}", nameof(output));

        var scale = options.LetterboxScale > 0 ? options.LetterboxScale : 1;
        var results = new List<PoseResult>();
        for (var n = 0; n < anchorCount; n++)
        {
            Single centerX, centerY, width, height;
            if (options.Transposed)
            {
                centerX = output[n];
                centerY = output[anchorCount + n];
                width = output[2 * anchorCount + n];
                height = output[3 * anchorCount + n];
            }
            else
            {
                var offset = n * stride;
                centerX = output[offset];
                centerY = output[offset + 1];
                width = output[offset + 2];
                height = output[offset + 3];
            }

            var classOffset = 4;
            var bestClass = 0;
            var bestScore = 0f;
            for (var c = 0; c < options.ClassCount; c++)
            {
                var classScore = options.Transposed ? output[(classOffset + c) * anchorCount + n] : output[n * stride + classOffset + c];
                if (classScore <= bestScore) continue;

                bestScore = classScore;
                bestClass = c;
            }
            if (bestScore < options.MinScore) continue;

            var x = (centerX - options.PadX) / scale - width / 2 / scale;
            var y = (centerY - options.PadY) / scale - height / 2 / scale;

            var keypoints = new List<Keypoint>(keypointCount);
            for (var k = 0; k < keypointCount; k++)
            {
                var channel = classOffset + options.ClassCount + k * 3;
                var kx = options.Transposed ? output[channel * anchorCount + n] : output[n * stride + channel];
                var ky = options.Transposed ? output[(channel + 1) * anchorCount + n] : output[n * stride + channel + 1];
                var ks = options.Transposed ? output[(channel + 2) * anchorCount + n] : output[n * stride + channel + 2];

                keypoints.Add(new Keypoint(
                    Math.Round((kx - options.PadX) / scale, 1),
                    Math.Round((ky - options.PadY) / scale, 1),
                    Math.Round((Double)ks, 4)));
            }

            results.Add(new PoseResult
            {
                ClassId = bestClass,
                Label = options.Labels != null && bestClass < options.Labels.Length ? options.Labels[bestClass] : bestClass.ToString(),
                Score = bestScore,
                X = (Int32)Math.Round(x),
                Y = (Int32)Math.Round(y),
                Width = (Int32)Math.Round(width / scale),
                Height = (Int32)Math.Round(height / scale),
                Keypoints = keypoints,
            });
        }

        return results;
    }

    /// <summary>按锚点数、类别数与关键点数计算输出长度</summary>
    /// <param name="anchorCount">锚点数量</param>
    /// <param name="options">解码选项</param>
    /// <returns>期望的展平长度</returns>
    /// <exception cref="ArgumentNullException">选项为空时抛出</exception>
    public static Int32 ExpectedLength(Int32 anchorCount, YoloPoseOptions options)
    {
        if (options == null) throw new ArgumentNullException(nameof(options));

        return anchorCount * (4 + Math.Max(1, options.ClassCount) + Math.Max(0, options.KeypointCount) * 3);
    }
}
