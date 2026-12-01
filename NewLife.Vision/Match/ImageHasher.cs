using NewLife.Vision.Internal;

namespace NewLife.Vision.Match;

/// <summary>图像指纹与相似度</summary>
/// <remarks>
/// 三种经典哈希都输出 64 位指纹，用汉明距离衡量相似度：
/// 均值哈希看亮度分布、差值哈希看梯度方向、感知哈希看 DCT 低频结构。
/// 工业上常用于有无检测、错料比对、重复图过滤等"整图是否一样"的判定；
/// 需要像素级位置时用 <see cref="CrossCorrelationMatcher"/> 或 <see cref="FeatureRegistrar"/>。
/// </remarks>
public sealed class ImageHasher
{
    #region 属性
    /// <summary>指纹算法，默认感知哈希</summary>
    public ImageHashAlgorithm Algorithm { get; set; } = ImageHashAlgorithm.Perceptual;
    #endregion

    #region 计算
    /// <summary>计算图像指纹</summary>
    /// <param name="image">输入图像</param>
    /// <returns>64 位指纹</returns>
    /// <exception cref="ArgumentNullException">图像为空时抛出</exception>
    public UInt64 Compute(VisionImage image)
    {
        if (image == null) throw new ArgumentNullException(nameof(image));

        var gray = GrayFrame.FromImage(image);

        return Algorithm switch
        {
            ImageHashAlgorithm.Average => AverageHash(gray),
            ImageHashAlgorithm.Difference => DifferenceHash(gray),
            _ => PerceptualHash(gray),
        };
    }

    /// <summary>两个指纹的汉明距离，0 表示一致，64 表示完全不同</summary>
    /// <param name="first">第一个指纹</param>
    /// <param name="second">第二个指纹</param>
    /// <returns>不同的位数</returns>
    public static Int32 Distance(UInt64 first, UInt64 second)
    {
        var value = first ^ second;
        var count = 0;
        while (value != 0)
        {
            value &= value - 1;
            count++;
        }

        return count;
    }

    /// <summary>两个指纹的相似度</summary>
    /// <param name="first">第一个指纹</param>
    /// <param name="second">第二个指纹</param>
    /// <returns>取值 0~1，越大越像</returns>
    public static Double Similarity(UInt64 first, UInt64 second) => 1 - Distance(first, second) / 64.0;
    #endregion

    #region 算法
    private static UInt64 AverageHash(GrayFrame gray)
    {
        var grid = gray.ResizeTo(8, 8);
        var sum = 0L;
        foreach (var value in grid.Pixels) sum += value;

        var average = (Double)sum / grid.Pixels.Length;
        var bits = 0UL;
        for (var i = 0; i < grid.Pixels.Length; i++)
        {
            if (grid.Pixels[i] > average) bits |= 1UL << i;
        }

        return bits;
    }

    private static UInt64 DifferenceHash(GrayFrame gray)
    {
        var grid = gray.ResizeTo(9, 8);
        var bits = 0UL;
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                if (grid.Pixels[y * 9 + x] > grid.Pixels[y * 9 + x + 1]) bits |= 1UL << (y * 8 + x);
            }
        }

        return bits;
    }

    private static UInt64 PerceptualHash(GrayFrame gray)
    {
        const Int32 size = 32;
        const Int32 sample = 8;

        var grid = gray.ResizeTo(size, size);

        // 行方向 DCT
        var rows = new Double[size][];
        var row = new Double[size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++) row[x] = grid.Pixels[y * size + x];

            rows[y] = Dct(row);
        }

        // 列方向 DCT，取左上 8x8 低频块
        var column = new Double[size];
        var lowFrequency = new Double[sample * sample];
        for (var x = 0; x < sample; x++)
        {
            for (var y = 0; y < size; y++) column[y] = rows[y][x];

            var transformed = Dct(column);
            for (var y = 0; y < sample; y++) lowFrequency[y * sample + x] = transformed[y];
        }

        // 跳过直流分量，取其余低频系数的中位数做阈值
        var ac = new Double[lowFrequency.Length - 1];
        Array.Copy(lowFrequency, 1, ac, 0, ac.Length);

        var median = Median(ac);
        var bits = 0UL;
        for (var i = 0; i < ac.Length; i++)
        {
            if (ac[i] > median) bits |= 1UL << i;
        }

        return bits;
    }

    private static Double[] Dct(Double[] input)
    {
        var n = input.Length;
        var output = new Double[n];
        for (var k = 0; k < n; k++)
        {
            var sum = 0.0;
            for (var i = 0; i < n; i++) sum += input[i] * Math.Cos(Math.PI * (i + 0.5) * k / n);

            output[k] = sum;
        }

        return output;
    }

    private static Double Median(Double[] values)
    {
        var copy = (Double[])values.Clone();
        Array.Sort(copy);

        var count = copy.Length;
        return count % 2 == 1 ? copy[count / 2] : (copy[count / 2 - 1] + copy[count / 2]) / 2;
    }
    #endregion
}
