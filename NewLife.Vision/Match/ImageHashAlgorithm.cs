namespace NewLife.Vision.Match;

/// <summary>图像指纹算法</summary>
public enum ImageHashAlgorithm
{
    /// <summary>均值哈希：缩到小图后与均值比较，对亮度变化最稳</summary>
    Average = 0,

    /// <summary>差值哈希：比较水平相邻像素，对渐变光照更稳</summary>
    Difference = 1,

    /// <summary>感知哈希：DCT 低频系数与中位数比较，对缩放与压缩最稳</summary>
    Perceptual = 2,
}
