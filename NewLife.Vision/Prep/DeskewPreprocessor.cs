using NewLife.Imaging.Drawing;
using NewLife.Imaging.Processing;
using NewLife.Vision.Internal;

namespace NewLife.Vision.Prep;

/// <summary>倾斜矫正步骤</summary>
/// <remarks>
/// 用投影轮廓法估角：把图像沿候选角度投影成一维墨迹直方图，文字行越整齐直方图越尖，
/// 取尖峰最强的角度作为倾斜角，再反向旋转拉正。只处理小幅倾斜（默认 ±15°），
/// 大角度旋转交给调用方或用做透视矫正。
/// </remarks>
public sealed class DeskewPreprocessor : IImagePreprocessor
{
    /// <summary>步骤名称</summary>
    public String Name => "Deskew";

    /// <summary>搜索的最大倾斜角（度），默认 15</summary>
    public Double MaxAngle { get; set; } = 15;

    /// <summary>估角时缩图的最长边，默认 400；越小越快、越省内存</summary>
    public Int32 MaxSampleSide { get; set; } = 400;

    /// <summary>旋转填充的背景灰度，默认 255（白）</summary>
    public Byte Background { get; set; } = 255;

    /// <summary>小于该角度（度）时不旋转，默认 0.2</summary>
    public Double MinAngle { get; set; } = 0.2;

    /// <summary>估计倾斜角并拉正</summary>
    /// <param name="image">输入图像</param>
    /// <param name="context">预处理上下文</param>
    /// <returns>拉正后的图像；角度小于阈值时返回输入图像</returns>
    public VisionImage Process(VisionImage image, PreprocessContext context)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var angle = Estimate(image);
        if (Math.Abs(angle) < MinAngle) return image;

        if (context != null) context.Angle += angle;

        var color = ImageColor.FromRgb(Background, Background, Background);
        return ImageProcessor.Rotate(image.ToImageFrame(), -angle, color).ToVisionImage();
    }

    /// <summary>估计图像中文字行的倾斜角（度），正值表示文字向右下倾斜</summary>
    /// <param name="image">输入图像</param>
    /// <returns>倾斜角，0 表示未倾斜</returns>
    public Double Estimate(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var gray = GrayFrame.FromImage(image);
        gray = gray.Scale(MaxSampleSide);

        var best = 0.0;
        var bestScore = Double.MinValue;
        for (var angle = -MaxAngle; angle <= MaxAngle; angle += 1)
        {
            var score = Score(gray, angle);
            if (score > bestScore)
            {
                bestScore = score;
                best = angle;
            }
        }

        var from = Math.Max(-MaxAngle, best - 1);
        var to = Math.Min(MaxAngle, best + 1);
        for (var angle = from; angle <= to; angle += 0.1)
        {
            var score = Score(gray, angle);
            if (score > bestScore)
            {
                bestScore = score;
                best = angle;
            }
        }

        return Math.Round(best, 1);
    }

    /// <summary>沿指定角度投影，返回直方图的归一化尖峰强度</summary>
    private static Double Score(GrayFrame gray, Double angle)
    {
        var radians = angle * Math.PI / 180;
        var cos = Math.Cos(radians);
        var sin = Math.Sin(radians);
        var width = gray.Width;
        var height = gray.Height;
        var cx = width / 2.0;
        var cy = height / 2.0;
        var half = (Int32)(Math.Sqrt((Double)width * width + (Double)height * height) / 2) + 1;

        var profile = new Int32[height];
        var total = 0.0;
        for (var offset = -height / 2; offset < height / 2; offset++)
        {
            var bin = offset + height / 2;
            for (var t = -half; t <= half; t += 2)
            {
                var x = (Int32)Math.Round(cx + t * cos - offset * sin);
                var y = (Int32)Math.Round(cy + t * sin + offset * cos);
                if (x < 0 || x >= width || y < 0 || y >= height) continue;
                if (gray.Pixels[y * width + x] > gray.Threshold) continue;

                profile[bin]++;
                total++;
            }
        }
        if (total < 1) return 0;

        // 用均方和除以总墨迹平方，得到与墨迹量无关的尖峰强度
        var sum = 0.0;
        foreach (var item in profile) sum += (Double)item * item;

        return sum / (total * total);
    }
}
