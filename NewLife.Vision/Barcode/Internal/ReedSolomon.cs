namespace NewLife.Vision.Barcode.Internal;

/// <summary>GF(256) 上的 Reed-Solomon 纠错，生成多项式基数 0，本原多项式 0x11D</summary>
internal static class ReedSolomon
{
    #region 域运算
    private static readonly Byte[] _exp = new Byte[512];
    private static readonly Byte[] _log = new Byte[256];

    static ReedSolomon()
    {
        var value = 1;
        for (var i = 0; i < 255; i++)
        {
            _exp[i] = (Byte)value;
            _log[value] = (Byte)i;
            value <<= 1;
            if ((value & 0x100) != 0) value ^= 0x11D;
        }
        for (var i = 255; i < 512; i++) _exp[i] = _exp[i - 255];
    }

    /// <summary>GF(256) 乘法</summary>
    /// <param name="a">乘数</param>
    /// <param name="b">乘数</param>
    /// <returns>乘积</returns>
    public static Byte Mul(Byte a, Byte b)
    {
        if (a == 0 || b == 0) return 0;
        return _exp[_log[a] + _log[b]];
    }

    /// <summary>GF(256) 除法</summary>
    /// <param name="a">被除数</param>
    /// <param name="b">除数</param>
    /// <returns>商</returns>
    public static Byte Div(Byte a, Byte b)
    {
        if (a == 0) return 0;
        var index = _log[a] - _log[b];
        if (index < 0) index += 255;
        return _exp[index];
    }

    /// <summary>GF(256) 求逆</summary>
    /// <param name="a">元素</param>
    /// <returns>逆元素</returns>
    public static Byte Inv(Byte a) => a == 0 ? (Byte)0 : _exp[255 - _log[a]];

    private static Byte Pow(Byte a, Int32 power)
    {
        if (power == 0) return 1;
        if (a == 0) return 0;
        var index = (Int32)_log[a] * power % 255;
        return _exp[index];
    }

    private static Byte Evaluate(IReadOnlyList<Byte> poly, Int32 degree, Byte x)
    {
        if (x == 0) return poly[0];
        var result = poly[0];
        for (var i = 1; i <= degree; i++) result = (Byte)(Mul(result, x) ^ poly[i]);
        return result;
    }

    private static Byte EvaluateAscending(IReadOnlyList<Byte> poly, Int32 degree, Byte x)
    {
        if (x == 0) return poly[0];
        var result = poly[degree];
        for (var i = degree - 1; i >= 0; i--) result = (Byte)(Mul(result, x) ^ poly[i]);
        return result;
    }
    #endregion

    #region 方法
    /// <summary>纠正数据块中的错误</summary>
    /// <param name="block">完整码块，末尾为纠错码</param>
    /// <param name="dataCount">数据码字数</param>
    /// <returns>纠正后是否有效</returns>
    public static Boolean Correct(Byte[] block, Int32 dataCount) => Correct(block, dataCount, out _);

    /// <summary>纠正数据块中的错误，并报告纠正的码字数</summary>
    /// <param name="block">完整码块，末尾为纠错码</param>
    /// <param name="dataCount">数据码字数</param>
    /// <param name="corrected">纠正的码字数，0 表示原样通过</param>
    /// <returns>纠正后是否有效</returns>
    public static Boolean Correct(Byte[] block, Int32 dataCount, out Int32 corrected)
    {
        corrected = 0;
        var length = block.Length;
        var ecCount = length - dataCount;
        if (ecCount <= 0) return true;

        // 伴随式 S_i = R(α^i)
        var syndrome = new Byte[ecCount];
        var clean = true;
        for (var i = 0; i < ecCount; i++)
        {
            var eval = 0;
            var alpha = _exp[i];
            foreach (var value in block) eval = Mul((Byte)eval, alpha) ^ value;
            syndrome[i] = (Byte)eval;
            if (eval != 0) clean = false;
        }
        if (clean) return true;

        // Berlekamp-Massey 求错误定位多项式 σ(x)
        var sigma = new Byte[ecCount + 1];
        var previous = new Byte[ecCount + 1];
        sigma[0] = 1;
        previous[0] = 1;
        Int32 errors = 0, shift = 1;
        Byte lastDiscrepancy = 1;
        for (var k = 0; k < ecCount; k++)
        {
            var discrepancy = syndrome[k];
            for (var i = 1; i <= errors; i++)
            {
                if (sigma[i] != 0 && k - i >= 0) discrepancy ^= Mul(sigma[i], syndrome[k - i]);
            }

            if (discrepancy == 0)
            {
                shift++;
                continue;
            }

            var scale = Div(discrepancy, lastDiscrepancy);
            var backup = (Byte[])sigma.Clone();
            for (var i = 0; i + shift <= ecCount; i++)
            {
                if (previous[i] == 0) continue;
                sigma[i + shift] ^= Mul(scale, previous[i]);
            }

            if (2 * errors <= k)
            {
                errors = k + 1 - errors;
                previous = backup;
                lastDiscrepancy = discrepancy;
                shift = 1;
            }
            else
            {
                shift++;
            }
        }

        if (errors <= 0 || errors * 2 > ecCount) return false;

        // Chien 搜索：σ(X^-1)=0 的位置即错误位置
        var positions = new List<Int32>();
        for (var i = 0; i < length; i++)
        {
            var exponent = length - 1 - i;
            var xInverse = _exp[(255 - exponent % 255) % 255];
            if (EvaluateAscending(sigma, errors, xInverse) == 0) positions.Add(i);
        }
        if (positions.Count != errors) return false;

        // 错误估值多项式 Ω(x) = S(x)σ(x) mod x^ec
        var omega = new Byte[ecCount];
        for (var i = 0; i < ecCount; i++)
        {
            var sum = (Byte)0;
            for (var k = 0; k <= errors && k <= i; k++) sum ^= Mul(sigma[k], syndrome[i - k]);
            omega[i] = sum;
        }

        // Forney 公式求错误值
        foreach (var position in positions)
        {
            var exponent = length - 1 - position;
            var xInverse = _exp[(255 - exponent % 255) % 255];

            var denominator = (Byte)0;
            for (var i = 1; i <= errors; i += 2) denominator ^= Mul(sigma[i], Pow(xInverse, i - 1));
            if (denominator == 0) return false;

            var magnitude = Mul(_exp[exponent % 255], Div(EvaluateAscending(omega, ecCount - 1, xInverse), denominator));
            if (magnitude == 0) return false;
            block[position] ^= magnitude;
        }
        corrected = errors;

        // 复核伴随式
        for (var i = 0; i < ecCount; i++)
        {
            var eval = 0;
            var alpha = _exp[i];
            foreach (var value in block) eval = Mul((Byte)eval, alpha) ^ value;
            if (eval != 0) return false;
        }

        return true;
    }
    #endregion
}
