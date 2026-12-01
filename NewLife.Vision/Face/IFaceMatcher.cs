namespace NewLife.Vision;

/// <summary>人脸比对契约</summary>
/// <remarks>输入两张人脸图，输出相似度；是否同一人的阈值由调用方按引擎标定，库不做业务判断。</remarks>
public interface IFaceMatcher
{
    /// <summary>比较两张人脸图的相似度</summary>
    /// <param name="first">第一张人脸图</param>
    /// <param name="second">第二张人脸图</param>
    /// <returns>相似度，取值 0~1，越大越像</returns>
    Double Compare(VisionImage first, VisionImage second);
}
