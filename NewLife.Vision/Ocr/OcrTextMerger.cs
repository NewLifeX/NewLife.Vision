using System.Text;

namespace NewLife.Vision.Ocr;

/// <summary>OCR 文本合并器</summary>
/// <remarks>按纵坐标把文字区域聚成行，行内按横坐标排序并用空格连接，行间用换行符连接。</remarks>
public static class OcrTextMerger
{
    /// <summary>按 Y 再按 X 排序文字区域</summary>
    /// <param name="regions">文字区域集合</param>
    /// <returns>新的已排序列表，输入集合不被修改</returns>
    public static IList<TextRegion> Sort(IEnumerable<TextRegion> regions)
    {
        var list = new List<TextRegion>();
        if (regions != null)
        {
            foreach (var item in regions)
            {
                if (item != null) list.Add(item);
            }
        }

        list.Sort((x, y) =>
        {
            var rs = x.Y.CompareTo(y.Y);
            return rs != 0 ? rs : x.X.CompareTo(y.X);
        });

        return list;
    }

    /// <summary>按行合并文字区域为文本</summary>
    /// <param name="regions">文字区域集合</param>
    /// <returns>合并后的文本；没有有效文字时返回空字符串</returns>
    public static String Merge(IEnumerable<TextRegion> regions)
    {
        var list = Sort(regions);
        if (list.Count == 0) return String.Empty;

        var lines = new List<List<TextRegion>>();
        var centers = new List<Double>();
        var heights = new List<Int32>();
        foreach (var region in list)
        {
            var height = region.Height > 0 ? region.Height : 1;
            var center = region.Y + height / 2.0;

            var index = -1;
            for (var i = 0; i < lines.Count; i++)
            {
                var tolerance = Math.Max(2, Math.Min(heights[i], height) / 2);
                if (Math.Abs(center - centers[i]) <= tolerance)
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                lines.Add([region]);
                centers.Add(center);
                heights.Add(height);
            }
            else
            {
                lines[index].Add(region);
                centers[index] = (centers[index] * (lines[index].Count - 1) + center) / lines[index].Count;
                if (height > heights[index]) heights[index] = height;
            }
        }

        var sb = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            line.Sort((x, y) => x.X.CompareTo(y.X));

            if (i > 0) sb.Append('\n');
            var first = true;
            foreach (var region in line)
            {
                var text = region.Text?.Trim();
                if (String.IsNullOrEmpty(text)) continue;

                if (!first) sb.Append(' ');
                sb.Append(text);
                first = false;
            }
        }

        return sb.ToString();
    }
}
