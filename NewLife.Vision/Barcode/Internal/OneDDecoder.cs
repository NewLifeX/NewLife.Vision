namespace NewLife.Vision.Barcode.Internal;

/// <summary>一维码解码结果</summary>
internal sealed class OneDResult
{
    /// <summary>解码文本</summary>
    public String Text { get; set; }

    /// <summary>码制</summary>
    public Vision.BarcodeFormat Format { get; set; }

    /// <summary>起始游程索引</summary>
    public Int32 StartRun { get; set; }

    /// <summary>结束游程索引</summary>
    public Int32 EndRun { get; set; }
}

/// <summary>一维码扫描解码器：Code128、Code39、EAN-13、EAN-8、UPC-A</summary>
internal static class OneDDecoder
{
    #region EAN/UPC
    private static readonly Int32[][] _eanParity =
    [
        [0,0,0,0,0,0], [0,0,1,0,1,1], [0,0,1,1,0,1], [0,0,1,1,1,0], [0,1,0,0,1,1],
        [0,1,1,0,0,1], [0,1,1,1,0,0], [0,1,0,1,0,1], [0,1,0,1,1,0], [0,1,1,0,1,0],
    ];

    /// <summary>尝试解码 UPC/EAN。游程从行首开始。</summary>
    /// <param name="runs">游程长度</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <param name="allowEan13">允许 EAN-13/UPC-A</param>
    /// <param name="allowEan8">允许 EAN-8</param>
    /// <param name="result">解码结果</param>
    /// <returns>是否解码成功</returns>
    public static Boolean TryDecodeEan(Int32[] runs, Boolean startBlack, Boolean allowEan13, Boolean allowEan8, out OneDResult result)
    {
        result = null;
        var count = runs.Length;
        for (var start = 0; start + 3 < count; start++)
        {
            if (!IsBlackIndex(start, startBlack)) continue;

            // 起始保护：黑、白、黑，宽度接近
            var module = (runs[start] + runs[start + 1] + runs[start + 2]) / 3.0;
            if (module < 1) continue;
            if (!Near(runs[start], module) || !Near(runs[start + 1], module) || !Near(runs[start + 2], module)) continue;

            // 起始保护之前需要足够的静区
            if (start > 0 && runs[start - 1] < module * 3) continue;

            if (allowEan13 && TryEan13(runs, start, module, out result)) return true;
            if (allowEan8 && TryEan8(runs, start, module, out result)) return true;
        }

        return false;
    }

    private static Boolean IsBlackIndex(Int32 index, Boolean startBlack) => (index % 2 == 0) == startBlack;

    private static Boolean HasQuietZone(Int32[] runs, Int32 index, Double module)
    {
        // index 指向结束保护之后的第一段（白色静区）
        if (index >= runs.Length) return true;
        return runs[index] >= module * 3;
    }

    private static Boolean TryEan13(Int32[] runs, Int32 start, Double module, out OneDResult result)
    {
        result = null;
        var index = start + 3;
        var digits = new Int32[13];
        var parity = new Int32[6];
        for (var i = 0; i < 6; i++)
        {
            if (!MatchEanDigit(runs, index, true, out var digit, out var isG)) return false;
            digits[i + 1] = digit;
            parity[i] = isG ? 1 : 0;
            index += 4;
        }

        if (!MatchEanGuard(runs, index, 5, module)) return false;
        index += 5;

        for (var i = 0; i < 6; i++)
        {
            if (!MatchEanDigit(runs, index, false, out var digit, out _)) return false;
            digits[i + 7] = digit;
            index += 4;
        }

        if (!MatchEanGuard(runs, index, 3, module)) return false;
        index += 3;
        if (!HasQuietZone(runs, index, module)) return false;

        var first = -1;
        for (var i = 0; i < _eanParity.Length; i++)
        {
            var match = true;
            for (var j = 0; j < 6; j++)
            {
                if (_eanParity[i][j] != parity[j]) { match = false; break; }
            }
            if (match) { first = i; break; }
        }
        if (first < 0) return false;
        digits[0] = first;

        if (!ValidChecksum(digits)) return false;

        var text = String.Concat(digits.Select(e => e.ToString()));
        if (text[0] == '0')
        {
            result = new OneDResult { Text = text.Substring(1), Format = Vision.BarcodeFormat.Upca, StartRun = start, EndRun = index - 1 };
        }
        else
        {
            result = new OneDResult { Text = text, Format = Vision.BarcodeFormat.Ean13, StartRun = start, EndRun = index - 1 };
        }
        return true;
    }

    private static Boolean TryEan8(Int32[] runs, Int32 start, Double module, out OneDResult result)
    {
        result = null;
        var index = start + 3;
        var digits = new Int32[8];
        for (var i = 0; i < 4; i++)
        {
            if (!MatchEanDigit(runs, index, true, out var digit, out var isG) || isG) return false;
            digits[i] = digit;
            index += 4;
        }

        if (!MatchEanGuard(runs, index, 5, module)) return false;
        index += 5;

        for (var i = 0; i < 4; i++)
        {
            if (!MatchEanDigit(runs, index, false, out var digit, out _)) return false;
            digits[i + 4] = digit;
            index += 4;
        }

        if (!MatchEanGuard(runs, index, 3, module)) return false;
        index += 3;
        if (!HasQuietZone(runs, index, module)) return false;

        if (!ValidChecksum(digits)) return false;

        result = new OneDResult { Text = String.Concat(digits.Select(e => e.ToString())), Format = Vision.BarcodeFormat.Ean8, StartRun = start, EndRun = index - 1 };
        return true;
    }

    private static Boolean ValidChecksum(Int32[] digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length - 1; i++)
        {
            var weight = ((digits.Length - 1 - i) % 2 == 1) ? 3 : 1;
            sum += digits[i] * weight;
        }
        return (10 - sum % 10) % 10 == digits[^1];
    }

    private static Boolean MatchEanDigit(Int32[] runs, Int32 index, Boolean left, out Int32 digit, out Boolean isG)
    {
        digit = -1;
        isG = false;
        if (index + 4 > runs.Length) return false;

        for (var i = 0; i < 10; i++)
        {
            if (MatchPattern(runs, index, BarcodeTables.EanLPatterns[i], 0.7))
            {
                digit = i;
                return true;
            }

            if (!left) continue;

            var source = BarcodeTables.EanLPatterns[i];
            var reversed = new[] { source[3], source[2], source[1], source[0] };
            if (MatchPattern(runs, index, reversed, 0.7))
            {
                digit = i;
                isG = true;
                return true;
            }
        }

        return false;
    }

    private static Boolean MatchEanGuard(Int32[] runs, Int32 index, Int32 length, Double module)
    {
        if (index + length > runs.Length) return false;
        for (var i = 0; i < length; i++)
        {
            if (Math.Abs(runs[index + i] - module) > module * 0.8) return false;
        }
        return true;
    }
    #endregion

    #region Code128
    /// <summary>尝试解码 Code128</summary>
    /// <param name="runs">游程长度</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <param name="result">解码结果</param>
    /// <returns>是否解码成功</returns>
    public static Boolean TryDecodeCode128(Int32[] runs, Boolean startBlack, out OneDResult result)
    {
        result = null;
        var count = runs.Length;
        for (var start = 0; start + 6 < count; start++)
        {
            if (!IsBlackIndex(start, startBlack)) continue;
            if (!MatchPattern(runs, start, BarcodeTables.Code128Patterns[103], 0.6) &&
                !MatchPattern(runs, start, BarcodeTables.Code128Patterns[104], 0.6) &&
                !MatchPattern(runs, start, BarcodeTables.Code128Patterns[105], 0.6)) continue;

            var startTotal = 0;
            for (var i = 0; i < 6; i++) startTotal += runs[start + i];
            var module = startTotal / 11.0;
            if (start > 0 && runs[start - 1] < module * 3) continue;

            var values = new List<Int32>();
            var index = start;
            var complete = false;
            while (index + 6 <= count)
            {
                if (index + 7 <= count && MatchPattern(runs, index, BarcodeTables.Code128Patterns[106], 0.6))
                {
                    complete = true;
                    index += 7;
                    break;
                }

                var value = -1;
                for (var v = 0; v < 106; v++)
                {
                    if (MatchPattern(runs, index, BarcodeTables.Code128Patterns[v], 0.6))
                    {
                        value = v;
                        break;
                    }
                }
                if (value < 0) break;

                values.Add(value);
                index += 6;
            }

            if (!complete || values.Count < 2) continue;
            if (index < count && runs[index] < module * 3) continue;

            // 最后一个数据符号是校验码
            var checksum = values[0];
            for (var i = 1; i < values.Count - 1; i++) checksum += values[i] * i;
            if (checksum % 103 != values[^1]) continue;

            var text = DecodeCode128Text(values);
            if (text == null) continue;

            result = new OneDResult { Text = text, Format = Vision.BarcodeFormat.Code128, StartRun = start, EndRun = index - 1 };
            return true;
        }

        return false;
    }

    private static String DecodeCode128Text(List<Int32> values)
    {
        var sb = new System.Text.StringBuilder();
        var set = values[0] switch
        {
            103 => 1,
            104 => 2,
            105 => 3,
            _ => 0,
        };
        if (set == 0) return null;

        var shift = 0;
        for (var i = 1; i < values.Count - 1; i++)
        {
            var value = values[i];
            if (value == 99)
            {
                set = 3;
                continue;
            }
            if (value == 100)
            {
                set = 2;
                continue;
            }
            if (value == 101)
            {
                set = 1;
                continue;
            }
            if (value == 98)
            {
                shift = set == 1 ? 2 : 1;
                continue;
            }
            if (value >= 96) continue;

            var current = shift != 0 ? shift : set;
            shift = 0;
            if (current == 3)
            {
                sb.Append((Char)('0' + value / 10));
                sb.Append((Char)('0' + value % 10));
            }
            else if (current == 1)
            {
                sb.Append((Char)(value < 64 ? value + 32 : value - 64));
            }
            else
            {
                sb.Append((Char)(value + 32));
            }
        }

        return sb.ToString();
    }
    #endregion

    #region Code39
    /// <summary>尝试解码 Code39</summary>
    /// <param name="runs">游程长度</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <param name="result">解码结果</param>
    /// <returns>是否解码成功</returns>
    public static Boolean TryDecodeCode39(Int32[] runs, Boolean startBlack, out OneDResult result)
    {
        result = null;
        var count = runs.Length;
        for (var start = 0; start + 9 < count; start++)
        {
            if (!IsBlackIndex(start, startBlack)) continue;
            if (ToNarrowWidePattern(runs, start) != BarcodeTables.Code39Asterisk) continue;

            var startTotal = 0;
            for (var i = 0; i < 9; i++) startTotal += runs[start + i];
            var module = startTotal / 15.0;
            if (start > 0 && runs[start - 1] < module * 3) continue;

            var index = start + 9;
            var chars = new List<Char>();
            var complete = false;
            while (index + 9 <= count)
            {
                // 跳过字符间隔
                index++;
                if (index + 9 > count) break;

                var pattern = ToNarrowWidePattern(runs, index);
                if (pattern == BarcodeTables.Code39Asterisk)
                {
                    complete = true;
                    index += 9;
                    break;
                }

                var position = Array.IndexOf(BarcodeTables.Code39Patterns, pattern);
                if (position < 0) break;
                chars.Add(BarcodeTables.Code39Alphabet[position]);
                index += 9;
            }

            if (!complete || chars.Count == 0) continue;
            if (index < count && runs[index] < module * 3) continue;

            var text = new String(chars.ToArray());
            result = new OneDResult { Text = text, Format = Vision.BarcodeFormat.Code39, StartRun = start, EndRun = index - 1 };
            return true;
        }

        return false;
    }

    private static Int32 ToNarrowWidePattern(Int32[] runs, Int32 offset)
    {
        var maxNarrow = 0;
        var wide = 0;
        do
        {
            var min = Int32.MaxValue;
            for (var i = 0; i < 9; i++)
            {
                var counter = runs[offset + i];
                if (counter < min && counter > maxNarrow) min = counter;
            }
            if (min == Int32.MaxValue) return -1;
            maxNarrow = min;

            wide = 0;
            var totalWide = 0;
            var pattern = 0;
            for (var i = 0; i < 9; i++)
            {
                var counter = runs[offset + i];
                if (counter > maxNarrow)
                {
                    pattern |= 1 << (8 - i);
                    wide++;
                    totalWide += counter;
                }
            }

            if (wide == 3)
            {
                for (var i = 0; i < 9 && wide > 0; i++)
                {
                    var counter = runs[offset + i];
                    if (counter > maxNarrow)
                    {
                        wide--;
                        if (counter * 2 >= totalWide) return -1;
                    }
                }
                return pattern;
            }
        } while (wide > 3);

        return -1;
    }
    #endregion

    #region Code93
    /// <summary>尝试解码 Code93</summary>
    /// <param name="runs">游程长度</param>
    /// <param name="startBlack">首段是否为黑色</param>
    /// <param name="result">解码结果</param>
    /// <returns>是否解码成功</returns>
    public static Boolean TryDecodeCode93(Int32[] runs, Boolean startBlack, out OneDResult result)
    {
        result = null;
        var count = runs.Length;
        var asterisk = BarcodeTables.Code93Patterns[^1];
        for (var start = 0; start + 6 < count; start++)
        {
            if (!IsBlackIndex(start, startBlack)) continue;

            // 起止符前后都有静区，6 段游程完整，用它估出模块宽度
            var startTotal = 0;
            for (var i = 0; i < 6; i++) startTotal += runs[start + i];
            var module = startTotal / 9.0;
            if (module < 1) continue;

            if (!ToModuleBits(runs, start, 9, module, out var bits) || bits != asterisk) continue;

            if (start > 0 && runs[start - 1] < module * 3) continue;

            var chars = new List<Char>();
            var index = start + 6;
            var complete = false;
            while (index + 6 <= count)
            {
                if (!ToModuleBits(runs, index, 9, module, out bits)) break;

                var position = Array.IndexOf(BarcodeTables.Code93Patterns, bits);
                if (position < 0) break;

                index += 6;
                if (position == BarcodeTables.Code93Patterns.Length - 1)
                {
                    complete = true;
                    break;
                }

                chars.Add(BarcodeTables.Code93Alphabet[position]);
            }

            // 至少要有数据和 C/K 两个校验符
            if (!complete || chars.Count < 3) continue;
            if (index < count && runs[index] < module * 3) continue;

            if (!ValidateCode93(chars)) continue;

            chars.RemoveRange(chars.Count - 2, 2);
            var text = DecodeCode93Text(chars);
            if (text == null) continue;

            result = new OneDResult { Text = text, Format = Vision.BarcodeFormat.Code93, StartRun = start, EndRun = index - 1 };
            return true;
        }

        return false;
    }

    /// <summary>Code93 双重校验：C 用 20 权重，K 用 15 权重，均取模 47</summary>
    private static Boolean ValidateCode93(List<Char> chars)
    {
        var count = chars.Count;
        if (Code93Weighted(chars, count - 2, 20) != Code93Value(chars[count - 2])) return false;
        return Code93Weighted(chars, count - 1, 15) == Code93Value(chars[count - 1]);
    }

    private static Int32 Code93Weighted(List<Char> chars, Int32 end, Int32 maxWeight)
    {
        var sum = 0;
        var weight = 1;
        for (var i = end - 1; i >= 0 && weight <= maxWeight; i--, weight++)
        {
            sum += Code93Value(chars[i]) * weight;
        }

        return sum % 47;
    }

    private static Int32 Code93Value(Char value)
    {
        var index = BarcodeTables.Code93Alphabet.IndexOf(value);
        if (index < 0 || index >= 47) return -1;

        return index;
    }

    /// <summary>按移位符还原全 ASCII：($) 转控制符，(%)/(/)/(+) 分别转标点、小写与特殊字符</summary>
    private static String DecodeCode93Text(List<Char> chars)
    {
        var sb = new System.Text.StringBuilder(chars.Count);
        for (var i = 0; i < chars.Count; i++)
        {
            var ch = chars[i];
            switch (ch)
            {
                case 'a':
                    if (++i >= chars.Count) return null;
                    var control = chars[i];
                    if (control < 'A' || control > 'Z') return null;
                    sb.Append((Char)(control - 64));
                    break;
                case 'b':
                    if (++i >= chars.Count) return null;
                    var percent = chars[i];
                    if (percent >= 'A' && percent <= 'E') sb.Append((Char)(percent - 38));
                    else if (percent >= 'F' && percent <= 'J') sb.Append((Char)(percent - 11));
                    else if (percent >= 'K' && percent <= 'O') sb.Append((Char)(percent + 16));
                    else if (percent >= 'P' && percent <= 'T') sb.Append((Char)(percent + 43));
                    else if (percent == 'U') sb.Append((Char)0);
                    else if (percent == 'V') sb.Append('@');
                    else if (percent == 'W') sb.Append('`');
                    else return null;
                    break;
                case 'c':
                    if (++i >= chars.Count) return null;
                    var slash = chars[i];
                    if (slash >= 'A' && slash <= 'O') sb.Append((Char)(slash - 32));
                    else if (slash == 'Z') sb.Append(':');
                    else return null;
                    break;
                case 'd':
                    if (++i >= chars.Count) return null;
                    var plus = chars[i];
                    if (plus >= 'A' && plus <= 'Z') sb.Append((Char)(plus + 32));
                    else return null;
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>把 6 段游程按模块宽度换算成定长位图，游程偏差过大时失败</summary>
    /// <param name="runs">游程数组</param>
    /// <param name="offset">起始索引</param>
    /// <param name="totalModules">符号占用的模块总数</param>
    /// <param name="module">模块宽度（像素）</param>
    /// <param name="bits">位图，最高位对应最左侧模块</param>
    /// <returns>是否匹配</returns>
    private static Boolean ToModuleBits(Int32[] runs, Int32 offset, Int32 totalModules, Double module, out Int32 bits)
    {
        bits = 0;
        if (offset + 6 > runs.Length) return false;

        var position = 0;
        var bar = true;
        for (var i = 0; i < 6; i++)
        {
            var units = (Int32)Math.Round(runs[offset + i] / module);

            // 末字符的最后一个空会与右侧静区连成一段，只要求宽度足够
            if (i == 5)
            {
                var needed = totalModules - position;
                if (units < needed) return false;

                units = needed;
            }
            else
            {
                if (units < 1 || units > totalModules - position) return false;
                if (Math.Abs(runs[offset + i] - units * module) > module * 0.7) return false;
            }

            if (bar)
            {
                for (var k = 0; k < units; k++) bits |= 1 << (totalModules - 1 - position - k);
            }

            position += units;
            bar = !bar;
        }

        return position == totalModules;
    }
    #endregion

    #region 辅助
    private static Boolean Near(Int32 actual, Double expected) => Math.Abs(actual - expected) <= expected * 0.7;
    /// <summary>按模块宽度匹配一段游程</summary>
    /// <param name="runs">游程数组</param>
    /// <param name="offset">起始索引</param>
    /// <param name="pattern">期望的模块宽度</param>
    /// <param name="tolerance">单段容差（以模块为单位）</param>
    /// <returns>是否匹配</returns>
    public static Boolean MatchPattern(Int32[] runs, Int32 offset, Int32[] pattern, Double tolerance)
    {
        var count = pattern.Length;
        if (offset + count > runs.Length) return false;

        var patternTotal = 0;
        for (var i = 0; i < count; i++) patternTotal += pattern[i];

        var runTotal = 0;
        for (var i = 0; i < count; i++) runTotal += runs[offset + i];

        var module = (Double)runTotal / patternTotal;
        if (module < 0.8) return false;

        for (var i = 0; i < count; i++)
        {
            if (Math.Abs(runs[offset + i] - pattern[i] * module) > module * tolerance) return false;
        }

        return true;
    }
    #endregion
}
