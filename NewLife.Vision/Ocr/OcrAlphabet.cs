using NewLife.Imaging.Drawing;

namespace NewLife.Vision.Ocr;

/// <summary>字符集与字形来源的组合，供语言路由使用</summary>
/// <remarks>
/// 不同语种需要不同的字符集与字形表：拉丁语种用内置点阵字体即可，
/// 中文等语种把现场字体做成 <c>TtfGlyphSource</c> 再配上对应字符集，模板匹配才能对上。
/// </remarks>
public sealed class OcrAlphabet
{
    /// <summary>参与匹配的字符集</summary>
    public String Charset { get; set; }

    /// <summary>字形来源，为空时沿用识别器的默认字形来源</summary>
    public IGlyphSource Glyphs { get; set; }

    /// <summary>以字符集创建字符表</summary>
    /// <param name="charset">字符集</param>
    public OcrAlphabet(String charset) => Charset = charset;

    /// <summary>以字符集与字形来源创建字符表</summary>
    /// <param name="charset">字符集</param>
    /// <param name="glyphs">字形来源</param>
    public OcrAlphabet(String charset, IGlyphSource glyphs) : this(charset) => Glyphs = glyphs;
}
