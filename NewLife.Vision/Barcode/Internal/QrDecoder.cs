using NewLife.Vision.Internal;

namespace NewLife.Vision.Barcode.Internal;

/// <summary>QR 码解码结果</summary>
internal sealed class QrDecodeResult
{
    /// <summary>解码文本</summary>
    public String Text { get; set; }

    /// <summary>左上角横坐标</summary>
    public Int32 X { get; set; }

    /// <summary>左上角纵坐标</summary>
    public Int32 Y { get; set; }

    /// <summary>宽度</summary>
    public Int32 Width { get; set; }

    /// <summary>高度</summary>
    public Int32 Height { get; set; }

    /// <summary>置信度，按纠错比例折算，1 表示完全无错</summary>
    public Double Score { get; set; } = 1;
}

/// <summary>纯托管 QR 码解码器：定位、采样、格式与版本信息、Reed-Solomon 纠错、数据解析</summary>
internal static class QrDecoder
{
    #region 内部类型
    private sealed class Finder
    {
        public Double X;
        public Double Y;
        public Double Module;
        public Int32 Count;
    }

    private sealed class EcBlock
    {
        public Int32 Count;
        public Int32 DataCodewords;
    }

    private sealed class EcSpec
    {
        public Int32 EcPerBlock;
        public EcBlock[] Blocks;
    }

    private sealed class VersionInfo
    {
        public Int32 Version;
        public Int32[] Alignment;
        public EcSpec[] Levels;
    }
    #endregion

    #region 表
    private static readonly VersionInfo[] _versions = ParseVersions();

    private static VersionInfo[] ParseVersions()
    {
        var list = new List<VersionInfo>();
        foreach (var line in BarcodeTables.QrVersions)
        {
            var parts = line.Split('|');
            var info = new VersionInfo
            {
                Version = Int32.Parse(parts[0]),
                Alignment = parts[1].Length == 0 ? [] : parts[1].Split(',').Select(Int32.Parse).ToArray(),
                Levels = new EcSpec[4],
            };
            for (var level = 0; level < 4; level++)
            {
                var spec = parts[2 + level];
                var colon = spec.IndexOf(':');
                var ec = Int32.Parse(spec.Substring(0, colon));
                var blocks = new List<EcBlock>();
                foreach (var item in spec.Substring(colon + 1).Split(','))
                {
                    var star = item.IndexOf('*');
                    blocks.Add(new EcBlock
                    {
                        Count = Int32.Parse(item.Substring(0, star)),
                        DataCodewords = Int32.Parse(item.Substring(star + 1)),
                    });
                }
                info.Levels[level] = new EcSpec { EcPerBlock = ec, Blocks = blocks.ToArray() };
            }
            list.Add(info);
        }
        return list.ToArray();
    }
    #endregion

    #region 解码入口
    /// <summary>尝试解码图像中的 QR 码</summary>
    /// <param name="gray">灰度帧</param>
    /// <param name="result">解码结果</param>
    /// <returns>是否解码成功</returns>
    public static Boolean TryDecode(GrayFrame gray, out QrDecodeResult result)
    {
        var list = TryDecodeAll(gray);
        result = list.Count > 0 ? list[0] : null;
        return result != null;
    }

    /// <summary>解码图像中的全部 QR 码</summary>
    /// <param name="gray">灰度帧</param>
    /// <returns>按位置从左到右排列的解码结果，同图多码时返回多个</returns>
    public static List<QrDecodeResult> TryDecodeAll(GrayFrame gray)
    {
        var found = new List<QrDecodeResult>();

        var finders = FindFinders(gray);
        if (finders.Count < 3) return found;

        finders.Sort((a, b) => b.Count.CompareTo(a.Count));
        if (finders.Count > 12) finders = finders.GetRange(0, 12);

        var triples = new List<(Finder P0, Finder P1, Finder P2, Double Score)>();
        for (var i = 0; i < finders.Count; i++)
        {
            for (var j = i + 1; j < finders.Count; j++)
            {
                for (var k = j + 1; k < finders.Count; k++)
                {
                    if (!OrderFinders(finders[i], finders[j], finders[k], out var p0, out var p1, out var p2)) continue;

                    var d1 = Distance(p0, p1);
                    var d2 = Distance(p0, p2);
                    var ratio = Math.Max(d1, d2) / Math.Min(d1, d2) - 1;
                    var moduleRatio = Math.Max(p0.Module, Math.Max(p1.Module, p2.Module)) / Math.Min(p0.Module, Math.Min(p1.Module, p2.Module)) - 1;
                    triples.Add((p0, p1, p2, ratio + moduleRatio));
                }
            }
        }
        if (triples.Count == 0) return found;
        triples.Sort((a, b) => a.Score.CompareTo(b.Score));

        foreach (var triple in triples)
        {
            var p0 = triple.P0;
            var p1 = triple.P1;
            var p2 = triple.P2;

            var size = (p0.Module + p1.Module + p2.Module) / 3;
            if (size < 0.8) continue;

            // 三个定位图案的质心若已落在已解码区域内，说明是同一个码的重复组合
            var centerX = (p0.X + p1.X + p2.X) / 3;
            var centerY = (p0.Y + p1.Y + p2.Y) / 3;
            if (IsInside(found, centerX, centerY)) continue;

            var distance = (Distance(p0, p1) + Distance(p0, p2)) / 2 / size;
            var version = (Int32)Math.Round((distance - 14) / 4);
            if (version < 0) version = 0;
            if (version > 39) version = 39;

            for (var delta = 0; delta <= 2; delta++)
            {
                foreach (var candidate in delta == 0 ? new[] { version } : new[] { version - delta, version + delta })
                {
                    if (candidate < 0 || candidate > 39) continue;

                    var text = DecodeVersion(gray, p0, p1, p2, candidate, out var score);
                    if (text == null) continue;

                    var minX = Math.Min(p0.X, Math.Min(p1.X, p2.X));
                    var minY = Math.Min(p0.Y, Math.Min(p1.Y, p2.Y));
                    var maxX = Math.Max(p0.X, Math.Max(p1.X, p2.X));
                    var maxY = Math.Max(p0.Y, Math.Max(p1.Y, p2.Y));
                    var half = size * 3.5;
                    var hit = new QrDecodeResult
                    {
                        Text = text,
                        Score = score,
                        X = Math.Max(0, (Int32)(minX - half)),
                        Y = Math.Max(0, (Int32)(minY - half)),
                    };
                    hit.Width = Math.Min(gray.Width, (Int32)(maxX + half)) - hit.X;
                    hit.Height = Math.Min(gray.Height, (Int32)(maxY + half)) - hit.Y;
                    found.Add(hit);
                    break;
                }

                if (found.Count > 0 && IsInside(found, centerX, centerY)) break;
            }
        }

        found.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
        return found;
    }

    private static Boolean IsInside(List<QrDecodeResult> results, Double x, Double y)
    {
        foreach (var item in results)
        {
            if (x >= item.X && x <= item.X + item.Width && y >= item.Y && y <= item.Y + item.Height) return true;
        }

        return false;
    }
    #endregion

    #region 定位
    private static List<Finder> FindFinders(GrayFrame gray)
    {
        var candidates = new List<Finder>();
        var step = Math.Max(1, gray.Height / 400);
        for (var y = 0; y < gray.Height; y += step)
        {
            var runs = gray.GetRuns(y, out var startBlack);
            var x = 0;
            for (var i = 0; i + 4 < runs.Length; i++)
            {
                var black = (i % 2 == 0) == startBlack;
                if (black)
                {
                    var module = (runs[i] + runs[i + 1] + runs[i + 2] + runs[i + 3] + runs[i + 4]) / 7.0;
                    if (module >= 0.8 &&
                        Near(runs[i], module, 0.7) && Near(runs[i + 1], module, 0.7) &&
                        Near(runs[i + 2], 3 * module, 1.2) && Near(runs[i + 3], module, 0.7) &&
                        Near(runs[i + 4], module, 0.7))
                    {
                        var cx = x + runs[i] + runs[i + 1] + runs[i + 2] / 2.0;
                        if (CheckVertical(gray, (Int32)cx, y, module, out var cy))
                        {
                            AddCandidate(candidates, new Finder { X = cx, Y = cy, Module = module, Count = 1 });
                        }
                    }
                }
                x += runs[i];
            }
        }

        return candidates;
    }

    private static void AddCandidate(List<Finder> list, Finder finder)
    {
        foreach (var item in list)
        {
            if (Math.Abs(item.X - finder.X) <= item.Module * 2 && Math.Abs(item.Y - finder.Y) <= item.Module * 2)
            {
                var total = item.Count + 1;
                item.X = (item.X * item.Count + finder.X) / total;
                item.Y = (item.Y * item.Count + finder.Y) / total;
                item.Module = (item.Module * item.Count + finder.Module) / total;
                item.Count = total;
                return;
            }
        }
        list.Add(finder);
    }

    private static Boolean CheckVertical(GrayFrame gray, Int32 x, Int32 y, Double module, out Int32 centerY)
    {
        centerY = y;
        if (x < 0 || x >= gray.Width || y < 0 || y >= gray.Height || !gray.IsBlack(x, y)) return false;

        var top = y;
        while (top >= 0 && gray.IsBlack(x, top)) top--;
        var bottom = y;
        while (bottom < gray.Height && gray.IsBlack(x, bottom)) bottom++;
        var center = bottom - top - 1;
        if (!Near(center, 3 * module, 1.2)) return false;

        var t = top;
        while (t >= 0 && !gray.IsBlack(x, t)) t--;
        var whiteAbove = top - t - 1;
        var t2 = t;
        while (t2 >= 0 && gray.IsBlack(x, t2)) t2--;
        var blackAbove = t - t2 - 1;

        var b = bottom;
        while (b < gray.Height && !gray.IsBlack(x, b)) b++;
        var whiteBelow = b - bottom;
        var b2 = b;
        while (b2 < gray.Height && gray.IsBlack(x, b2)) b2++;
        var blackBelow = b2 - b;

        if (!Near(whiteAbove, module, 0.8) || !Near(blackAbove, module, 0.8)) return false;
        if (!Near(whiteBelow, module, 0.8) || !Near(blackBelow, module, 0.8)) return false;

        centerY = (top + 1 + bottom - 1) / 2;
        return true;
    }

    private static Boolean OrderFinders(Finder a, Finder b, Finder c, out Finder p0, out Finder p1, out Finder p2)
    {
        p0 = p1 = p2 = null;
        var ab = Distance(a, b);
        var ac = Distance(a, c);
        var bc = Distance(b, c);

        if (ab >= ac && ab >= bc) { p0 = c; p1 = a; p2 = b; }
        else if (ac >= ab && ac >= bc) { p0 = b; p1 = a; p2 = c; }
        else { p0 = a; p1 = b; p2 = c; }

        if (p0 == null) return false;

        var cross = (p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X);
        if (cross < 0) (p1, p2) = (p2, p1);

        // 边长应接近，角度应接近直角，避免把随机三点当成定位图案
        var d1 = Distance(p0, p1);
        var d2 = Distance(p0, p2);
        if (d1 < 10 || d2 < 10) return false;
        if (Math.Max(d1, d2) > Math.Min(d1, d2) * 1.6) return false;

        var dot = (p1.X - p0.X) * (p2.X - p0.X) + (p1.Y - p0.Y) * (p2.Y - p0.Y);
        if (Math.Abs(dot / (d1 * d2)) > 0.3) return false;

        return true;
    }

    private static Boolean Near(Double actual, Double expected, Double tolerance) => Math.Abs(actual - expected) <= expected * tolerance;

    private static Double Distance(Finder a, Finder b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
    #endregion

    #region 采样
    private static String DecodeVersion(GrayFrame gray, Finder p0, Finder p1, Finder p2, Int32 versionIndex, out Double score)
    {
        score = 0;
        var info = _versions[versionIndex];
        var dim = 17 + 4 * info.Version;
        var module = (p0.Module + p1.Module + p2.Module) / 3;

        var alignX = 0.0;
        var alignY = 0.0;
        var hasAlign = false;
        if (info.Version > 1)
        {
            var predictedX = p0.X + (p1.X - p0.X) * (dim - 10) / (dim - 7) + (p2.X - p0.X) * (dim - 10) / (dim - 7);
            var predictedY = p0.Y + (p1.Y - p0.Y) * (dim - 10) / (dim - 7) + (p2.Y - p0.Y) * (dim - 10) / (dim - 7);
            hasAlign = FindAlignment(gray, predictedX, predictedY, module, out alignX, out alignY);
        }

        var topLeftX = p0.X;
        var topLeftY = p0.Y;
        var topRightX = p1.X;
        var topRightY = p1.Y;
        var bottomLeftX = p2.X;
        var bottomLeftY = p2.Y;
        var bottomRightX = p1.X + p2.X - p0.X;
        var bottomRightY = p1.Y + p2.Y - p0.Y;
        if (hasAlign)
        {
            bottomRightX = alignX;
            bottomRightY = alignY;
        }

        var transform = PerspectiveTransform.Create(
            3.5, 3.5, dim - 3.5, 3.5, hasAlign ? dim - 6.5 : dim - 3.5, hasAlign ? dim - 6.5 : dim - 3.5, 3.5, dim - 3.5,
            topLeftX, topLeftY, topRightX, topRightY, bottomRightX, bottomRightY, bottomLeftX, bottomLeftY);
        if (transform == null)
        {
            return null;
        }

        var matrix = new Boolean[dim, dim];
        for (var y = 0; y < dim; y++)
        {
            for (var x = 0; x < dim; x++)
            {
                transform.Transform(x + 0.5, y + 0.5, out var px, out var py);
                var ix = (Int32)Math.Round(px);
                var iy = (Int32)Math.Round(py);
                if (ix < 0 || ix >= gray.Width || iy < 0 || iy >= gray.Height)
                {
                    return null;
                }
                matrix[y, x] = gray.IsBlack(ix, iy);
            }
        }

        if (info.Version >= 7)
        {
            var readVersion = ReadVersionInfo(matrix, dim);
            if (readVersion > 0 && readVersion != info.Version) return null;
        }

        var format = ReadFormatInfo(matrix, dim);
        if (format < 0)
        {
            return null;
        }

        // 格式信息中的纠错级别编码：0=M、1=L、2=H、3=Q；表内顺序为 L/M/Q/H
        var levelBits = (format >> 3) & 0x03;
        var levelIndex = levelBits switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };
        var mask = format & 0x07;
        var spec = info.Levels[levelIndex];
        if (spec == null) return null;

        var function = BuildFunctionMask(info, dim);
        var bits = new List<Boolean>();
        var upward = true;
        for (var right = dim - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var vert = 0; vert < dim; vert++)
            {
                var y = upward ? dim - 1 - vert : vert;
                for (var j = 0; j < 2; j++)
                {
                    var x = right - j;
                    if (function[y, x]) continue;
                    bits.Add(matrix[y, x] ^ MaskBit(mask, x, y));
                }
            }
            upward = !upward;
        }

        var totalCodewords = 0;
        foreach (var block in spec.Blocks) totalCodewords += block.Count * (block.DataCodewords + spec.EcPerBlock);
        if (bits.Count < totalCodewords * 8)
        {
            return null;
        }

        var codewords = new Byte[totalCodewords];
        for (var i = 0; i < totalCodewords; i++)
        {
            var value = 0;
            for (var j = 0; j < 8; j++)
            {
                value <<= 1;
                if (bits[i * 8 + j]) value |= 1;
            }
            codewords[i] = (Byte)value;
        }

        var data = Deinterleave(codewords, spec, out var corrected);
        if (data == null)
        {
            return null;
        }

        var parsed = ParseData(data, info.Version);
        if (parsed != null)
        {
            // 置信度按纠正比例折算：完全无错为 1，纠错越多越接近 0
            var total = 0;
            foreach (var item in spec.Blocks) total += item.Count * (item.DataCodewords + spec.EcPerBlock);
            score = total > 0 ? Math.Max(0, 1 - (Double)corrected / total) : 1;
        }
        return parsed;
    }

    private static Boolean FindAlignment(GrayFrame gray, Double predictedX, Double predictedY, Double module, out Double x, out Double y)
    {
        x = predictedX;
        y = predictedY;
        var radius = (Int32)Math.Max(4, module * 4);
        var cx = (Int32)Math.Round(predictedX);
        var cy = (Int32)Math.Round(predictedY);
        var best = Double.MaxValue;
        var found = false;

        for (var dy = -radius; dy <= radius; dy++)
        {
            for (var dx = -radius; dx <= radius; dx++)
            {
                var px = cx + dx;
                var py = cy + dy;
                if (px < 2 || py < 2 || px >= gray.Width - 2 || py >= gray.Height - 2) continue;

                var error = AlignmentError(gray, px, py, module);
                if (error < 0) continue;
                var distance = dx * dx + dy * dy;
                var score = error + distance * 0.001;
                if (score < best)
                {
                    best = score;
                    x = px;
                    y = py;
                    found = true;
                }
            }
        }

        return found;
    }

    private static Double AlignmentError(GrayFrame gray, Int32 cx, Int32 cy, Double module)
    {
        // 中心为黑，上下左右 1 个模块处为白环，2 个模块处为黑边
        if (!gray.IsBlack(cx, cy)) return -1;

        var errors = 0.0;
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            var ringX = (Int32)Math.Round(cx + dx * module);
            var ringY = (Int32)Math.Round(cy + dy * module);
            var edgeX = (Int32)Math.Round(cx + dx * module * 2);
            var edgeY = (Int32)Math.Round(cy + dy * module * 2);
            if (ringX < 0 || ringY < 0 || ringX >= gray.Width || ringY >= gray.Height) return -1;
            if (edgeX < 0 || edgeY < 0 || edgeX >= gray.Width || edgeY >= gray.Height) return -1;

            if (gray.IsBlack(ringX, ringY)) errors += 1;
            if (!gray.IsBlack(edgeX, edgeY)) errors += 1;
        }

        return errors;
    }

    private static Int32 ReadFormatInfo(Boolean[,] matrix, Int32 dim)
    {
        var first = 0;
        for (var i = 0; i < 6; i++) first = (first << 1) | (matrix[8, i] ? 1 : 0);
        first = (first << 1) | (matrix[8, 7] ? 1 : 0);
        first = (first << 1) | (matrix[8, 8] ? 1 : 0);
        first = (first << 1) | (matrix[7, 8] ? 1 : 0);
        for (var i = 5; i >= 0; i--) first = (first << 1) | (matrix[i, 8] ? 1 : 0);

        var second = 0;
        for (var i = dim - 1; i >= dim - 7; i--) second = (second << 1) | (matrix[i, 8] ? 1 : 0);
        for (var i = dim - 8; i < dim; i++) second = (second << 1) | (matrix[8, i] ? 1 : 0);

        return DecodeFormatBits(first, second);
    }

    private static Int32 DecodeFormatBits(Int32 first, Int32 second)
    {
        var best = -1;
        var bestDistance = 4;
        for (var data = 0; data < 32; data++)
        {
            var code = FormatCodeword(data);
            foreach (var value in new[] { first, second })
            {
                if (value == 0) continue;
                var distance = PopCount(value ^ code);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = data;
                }
            }
        }
        return bestDistance <= 3 ? best : -1;
    }

    private static Int32 FormatCodeword(Int32 data)
    {
        var value = data << 10;
        var remainder = value;
        for (var i = 14; i >= 10; i--)
        {
            if (((remainder >> i) & 1) != 0) remainder ^= 0x537 << (i - 10);
        }
        return (value | remainder) ^ 0x5412;
    }

    private static Int32 ReadVersionInfo(Boolean[,] matrix, Int32 dim)
    {
        var first = 0;
        for (var j = 5; j >= 0; j--)
        {
            for (var i = dim - 9; i >= dim - 11; i--) first = (first << 1) | (matrix[j, i] ? 1 : 0);
        }

        var second = 0;
        for (var i = 5; i >= 0; i--)
        {
            for (var j = dim - 9; j >= dim - 11; j--) second = (second << 1) | (matrix[j, i] ? 1 : 0);
        }

        var best = -1;
        var bestDistance = 4;
        for (var version = 7; version <= 40; version++)
        {
            var code = VersionCodeword(version);
            foreach (var value in new[] { first, second })
            {
                if (value == 0) continue;
                var distance = PopCount(value ^ code);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = version;
                }
            }
        }

        return bestDistance <= 3 ? best : -1;
    }

    private static Int32 VersionCodeword(Int32 version)
    {
        var value = version << 12;
        var remainder = value;
        for (var i = 17; i >= 12; i--)
        {
            if (((remainder >> i) & 1) != 0) remainder ^= 0x1F25 << (i - 12);
        }
        return value | remainder;
    }

    private static Int32 PopCount(Int32 value)
    {
        var count = 0;
        while (value != 0)
        {
            count += value & 1;
            value >>= 1;
        }
        return count;
    }

    private static Boolean[,] BuildFunctionMask(VersionInfo info, Int32 dim)
    {
        var mask = new Boolean[dim, dim];
        for (var y = 0; y < 9; y++)
        {
            for (var x = 0; x < 9; x++) mask[y, x] = true;
        }
        for (var y = 0; y < 9; y++)
        {
            for (var x = dim - 8; x < dim; x++) mask[y, x] = true;
        }
        for (var y = dim - 8; y < dim; y++)
        {
            for (var x = 0; x < 9; x++) mask[y, x] = true;
        }

        for (var i = 9; i <= dim - 9; i++)
        {
            mask[6, i] = true;
            mask[i, 6] = true;
        }

        var align = info.Alignment;
        for (var a = 0; a < align.Length; a++)
        {
            for (var b = 0; b < align.Length; b++)
            {
                var cx = align[b];
                var cy = align[a];
                if ((a == 0 && b == 0) || (a == 0 && b == align.Length - 1) || (a == align.Length - 1 && b == 0)) continue;
                for (var y = cy - 2; y <= cy + 2; y++)
                {
                    for (var x = cx - 2; x <= cx + 2; x++)
                    {
                        if (y >= 0 && y < dim && x >= 0 && x < dim) mask[y, x] = true;
                    }
                }
            }
        }

        if (info.Version >= 7)
        {
            for (var y = 0; y < 6; y++)
            {
                for (var x = dim - 11; x <= dim - 9; x++) mask[y, x] = true;
            }
            for (var y = dim - 11; y <= dim - 9; y++)
            {
                for (var x = 0; x < 6; x++) mask[y, x] = true;
            }
        }

        return mask;
    }

    private static Boolean MaskBit(Int32 mask, Int32 x, Int32 y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (y / 2 + x / 3) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
    };
    #endregion

    #region 纠错与解析
    private static Byte[] Deinterleave(Byte[] codewords, EcSpec spec, out Int32 corrected)
    {
        corrected = 0;
        var blocks = new List<Byte[]>();
        foreach (var item in spec.Blocks)
        {
            for (var i = 0; i < item.Count; i++) blocks.Add(new Byte[item.DataCodewords + spec.EcPerBlock]);
        }

        var dataCounts = new List<Int32>();
        foreach (var item in spec.Blocks)
        {
            for (var i = 0; i < item.Count; i++) dataCounts.Add(item.DataCodewords);
        }

        var maxData = 0;
        foreach (var item in spec.Blocks) maxData = Math.Max(maxData, item.DataCodewords);

        var index = 0;
        for (var i = 0; i < maxData; i++)
        {
            for (var b = 0; b < blocks.Count; b++)
            {
                if (i >= dataCounts[b]) continue;
                if (index >= codewords.Length) return null;
                blocks[b][i] = codewords[index++];
            }
        }

        for (var i = 0; i < spec.EcPerBlock; i++)
        {
            for (var b = 0; b < blocks.Count; b++)
            {
                if (index >= codewords.Length) return null;
                blocks[b][dataCounts[b] + i] = codewords[index++];
            }
        }

        var data = new List<Byte>();
        for (var b = 0; b < blocks.Count; b++)
        {
            if (!ReedSolomon.Correct(blocks[b], dataCounts[b], out var fixedCount)) return null;
            corrected += fixedCount;

            for (var i = 0; i < dataCounts[b]; i++) data.Add(blocks[b][i]);
        }

        return data.ToArray();
    }

    private static String ParseData(Byte[] data, Int32 version)
    {
        var bits = new BitReader(data);
        var text = new System.Text.StringBuilder();
        var group = version <= 9 ? 0 : version <= 26 ? 1 : 2;

        while (bits.Available >= 4)
        {
            var mode = bits.Read(4);
            if (mode == 0) break;

            switch (mode)
            {
                case 1:
                {
                    var count = bits.Read(group == 0 ? 10 : group == 1 ? 12 : 14);
                    if (count < 0) return null;
                    for (var i = 0; i < count; i += 3)
                    {
                        var remaining = count - i;
                        if (remaining >= 3)
                        {
                            var value = bits.Read(10);
                            if (value < 0 || value > 999) return null;
                            text.Append(value.ToString("D3"));
                        }
                        else if (remaining == 2)
                        {
                            var value = bits.Read(7);
                            if (value < 0 || value > 99) return null;
                            text.Append(value.ToString("D2"));
                        }
                        else
                        {
                            var value = bits.Read(4);
                            if (value < 0 || value > 9) return null;
                            text.Append((Char)('0' + value));
                        }
                    }
                    break;
                }
                case 2:
                {
                    var count = bits.Read(group == 0 ? 9 : group == 1 ? 11 : 13);
                    if (count < 0) return null;
                    for (var i = 0; i < count; i += 2)
                    {
                        if (count - i >= 2)
                        {
                            var value = bits.Read(11);
                            if (value < 0 || value >= 45 * 45) return null;
                            text.Append(Alphanumeric[value / 45]);
                            text.Append(Alphanumeric[value % 45]);
                        }
                        else
                        {
                            var value = bits.Read(6);
                            if (value < 0 || value >= 45) return null;
                            text.Append(Alphanumeric[value]);
                        }
                    }
                    break;
                }
                case 4:
                {
                    var count = bits.Read(group == 0 ? 8 : 16);
                    if (count < 0) return null;
                    var bytes = new Byte[count];
                    for (var i = 0; i < count; i++)
                    {
                        var value = bits.Read(8);
                        if (value < 0) return null;
                        bytes[i] = (Byte)value;
                    }
                    text.Append(DecodeBytes(bytes));
                    break;
                }
                case 7:
                {
                    // ECI 指示符，读取后忽略
                    var first = bits.Read(8);
                    if (first < 0) return null;
                    if ((first & 0x80) != 0)
                    {
                        if ((first & 0xC0) == 0x80) bits.Read(8);
                        else if ((first & 0xE0) == 0xC0) bits.Read(16);
                    }
                    break;
                }
                case 3:
                {
                    bits.Read(16);
                    break;
                }
                case 5:
                case 9:
                    break;
                default:
                    return text.Length > 0 ? text.ToString() : null;
            }
        }

        return text.ToString();
    }

    private static String DecodeBytes(Byte[] bytes)
    {
        try
        {
            return new System.Text.UTF8Encoding(false, true).GetString(bytes);
        }
        catch (ArgumentException)
        {
            var chars = new Char[bytes.Length];
            for (var i = 0; i < bytes.Length; i++) chars[i] = (Char)bytes[i];
            return new String(chars);
        }
    }

    private const String Alphanumeric = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
    #endregion

    #region 透视变换
    private sealed class PerspectiveTransform
    {
        private readonly Double[] _m;

        private PerspectiveTransform(Double[] m) => _m = m;

        public void Transform(Double x, Double y, out Double px, out Double py)
        {
            var denominator = _m[6] * x + _m[7] * y + 1;
            px = (_m[0] * x + _m[1] * y + _m[2]) / denominator;
            py = (_m[3] * x + _m[4] * y + _m[5]) / denominator;
        }

        public static PerspectiveTransform Create(
            Double x0, Double y0, Double x1, Double y1, Double x2, Double y2, Double x3, Double y3,
            Double u0, Double v0, Double u1, Double v1, Double u2, Double v2, Double u3, Double v3)
        {
            // 求解 8 个未知数：h00..h21
            var a = new Double[8, 9];
            SetRow(a, 0, x0, y0, u0, 0);
            SetRow(a, 1, x1, y1, u1, 0);
            SetRow(a, 2, x2, y2, u2, 0);
            SetRow(a, 3, x3, y3, u3, 0);
            SetRow(a, 4, x0, y0, v0, 1);
            SetRow(a, 5, x1, y1, v1, 1);
            SetRow(a, 6, x2, y2, v2, 1);
            SetRow(a, 7, x3, y3, v3, 1);

            for (var i = 0; i < 8; i++)
            {
                var pivot = i;
                for (var j = i + 1; j < 8; j++)
                {
                    if (Math.Abs(a[j, i]) > Math.Abs(a[pivot, i])) pivot = j;
                }
                if (Math.Abs(a[pivot, i]) < 1e-10) return null;

                if (pivot != i)
                {
                    for (var k = i; k < 9; k++) (a[i, k], a[pivot, k]) = (a[pivot, k], a[i, k]);
                }

                var divisor = a[i, i];
                for (var k = i; k < 9; k++) a[i, k] /= divisor;

                for (var j = 0; j < 8; j++)
                {
                    if (j == i) continue;
                    var factor = a[j, i];
                    if (factor == 0) continue;
                    for (var k = i; k < 9; k++) a[j, k] -= factor * a[i, k];
                }
            }

            var m = new Double[8];
            for (var i = 0; i < 8; i++) m[i] = a[i, 8];
            return new PerspectiveTransform(m);
        }

        private static void SetRow(Double[,] a, Int32 row, Double x, Double y, Double target, Int32 kind)
        {
            if (kind == 0)
            {
                a[row, 0] = x;
                a[row, 1] = y;
                a[row, 2] = 1;
            }
            else
            {
                a[row, 3] = x;
                a[row, 4] = y;
                a[row, 5] = 1;
            }
            a[row, 6] = -target * x;
            a[row, 7] = -target * y;
            a[row, 8] = target;
        }
    }
    #endregion

    #region 位读取
    private sealed class BitReader
    {
        private readonly Byte[] _data;
        private Int32 _position;

        public BitReader(Byte[] data) => _data = data;

        public Int32 Available => _data.Length * 8 - _position;

        public Int32 Read(Int32 count)
        {
            if (count > Available) return -1;
            var value = 0;
            for (var i = 0; i < count; i++)
            {
                var index = _position++;
                value = (value << 1) | ((_data[index >> 3] >> (7 - (index & 7))) & 1);
            }
            return value;
        }
    }
    #endregion
}
