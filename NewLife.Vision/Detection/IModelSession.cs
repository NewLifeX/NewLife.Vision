namespace NewLife.Vision;

/// <summary>模型推理会话</summary>
/// <remarks>
/// 把"怎么算"留给会话实现（自研推理栈、本地后端或调用方自带的引擎），
/// Vision 只负责图像预处理、张量布局、输出解码与后处理，换后端不动业务代码。
/// </remarks>
public interface IModelSession
{
    /// <summary>输入宽度（像素）</summary>
    Int32 InputWidth { get; }

    /// <summary>输入高度（像素）</summary>
    Int32 InputHeight { get; }

    /// <summary>执行一次推理</summary>
    /// <param name="input">按通道优先（NCHW）展平的输入张量，长度等于 3×宽×高</param>
    /// <returns>各输出张量，按模型定义的顺序</returns>
    IList<Single[]> Run(Single[] input);
}
