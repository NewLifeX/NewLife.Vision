using System.Diagnostics;

namespace NewLife.Vision.Prep;

/// <summary>预处理管线</summary>
/// <remarks>
/// 按添加顺序依次执行步骤，步骤无状态、可并发复用；管线本身只持有步骤配置，不保存运行期数据。
/// 识别链路只需要最小子集，完整的像素处理仍归 NewLife.Imaging。
/// </remarks>
public sealed class PreprocessPipeline
{
    private readonly List<IImagePreprocessor> _steps = [];

    /// <summary>步骤列表，按执行顺序排列</summary>
    public IList<IImagePreprocessor> Steps => _steps;

    /// <summary>追加一个步骤</summary>
    /// <param name="step">预处理步骤</param>
    /// <returns>返回自身，便于链式添加</returns>
    /// <exception cref="ArgumentNullException">步骤为空时抛出</exception>
    public PreprocessPipeline Add(IImagePreprocessor step)
    {
        _steps.Add(step ?? throw new ArgumentNullException(nameof(step)));
        return this;
    }

    /// <summary>依次执行所有步骤</summary>
    /// <param name="image">输入图像</param>
    /// <returns>预处理结果，包含图像、累计角度与缩放、阈值与耗时</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public PreprocessResult Process(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var watch = Stopwatch.StartNew();
        var context = new PreprocessContext();
        var names = new List<String>(_steps.Count);
        var current = image;
        foreach (var step in _steps)
        {
            current = step.Process(current, context);
            if (current == null) throw new InvalidOperationException($"预处理步骤 {step.Name} 返回空图像");

            names.Add(step.Name);
        }
        watch.Stop();

        return new PreprocessResult
        {
            Image = current,
            Angle = context.Angle,
            Threshold = context.Threshold,
            Scale = context.Scale,
            Steps = names,
            Elapsed = watch.Elapsed,
        };
    }

    /// <summary>创建文字识别用的默认预处理链</summary>
    /// <remarks>灰度 → 对比度拉伸 → 限制最长边。二值化留给识别器，避免重复处理。</remarks>
    /// <returns>预处理管线</returns>
    public static PreprocessPipeline CreateOcr() => new PreprocessPipeline()
        .Add(new GrayscalePreprocessor())
        .Add(new ContrastPreprocessor())
        .Add(new ResizePreprocessor { MaxSide = 2000 });

    /// <summary>创建条码识别用的默认预处理链</summary>
    /// <remarks>灰度 → 限制最长边；条码解码器自己按 Otsu 二值化，这里不再重复。</remarks>
    /// <returns>预处理管线</returns>
    public static PreprocessPipeline CreateBarcode() => new PreprocessPipeline()
        .Add(new GrayscalePreprocessor())
        .Add(new ResizePreprocessor { MaxSide = 1600 });
}
