namespace NewLife.Vision.Calib;

/// <summary>小型稠密线性代数工具：标定用的对称特征分解与线性方程求解</summary>
internal static class LinearAlgebra
{
    /// <summary>对称矩阵特征分解（循环 Jacobi 旋转）</summary>
    /// <param name="matrix">对称矩阵</param>
    /// <returns>特征值与特征向量，向量按列存放，与特征值一一对应</returns>
    public static (Double[] Values, Double[][] Vectors) SymmetricEigen(Double[][] matrix)
    {
        var n = matrix.Length;
        var a = new Double[n][];
        for (var i = 0; i < n; i++) a[i] = (Double[])matrix[i].Clone();

        var v = new Double[n][];
        for (var i = 0; i < n; i++)
        {
            v[i] = new Double[n];
            v[i][i] = 1;
        }

        for (var sweep = 0; sweep < 60; sweep++)
        {
            var off = 0.0;
            for (var p = 0; p < n - 1; p++)
            {
                for (var q = p + 1; q < n; q++) off += a[p][q] * a[p][q];
            }
            if (off < 1e-24) break;

            for (var p = 0; p < n - 1; p++)
            {
                for (var q = p + 1; q < n; q++)
                {
                    if (Math.Abs(a[p][q]) < 1e-18) continue;

                    var theta = (a[q][q] - a[p][p]) / (2 * a[p][q]);
                    var t = theta == 0 ? 1 : Math.Sign(theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));

                    var c = 1 / Math.Sqrt(t * t + 1);
                    var s = t * c;

                    for (var k = 0; k < n; k++)
                    {
                        var akp = a[k][p];
                        var akq = a[k][q];
                        a[k][p] = c * akp - s * akq;
                        a[k][q] = s * akp + c * akq;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        var apk = a[p][k];
                        var aqk = a[q][k];
                        a[p][k] = c * apk - s * aqk;
                        a[q][k] = s * apk + c * aqk;
                    }
                    for (var k = 0; k < n; k++)
                    {
                        var vkp = v[k][p];
                        var vkq = v[k][q];
                        v[k][p] = c * vkp - s * vkq;
                        v[k][q] = s * vkp + c * vkq;
                    }
                }
            }
        }

        var values = new Double[n];
        for (var i = 0; i < n; i++) values[i] = a[i][i];

        return (values, v);
    }

    /// <summary>求对称矩阵最小特征值对应的特征向量</summary>
    /// <param name="matrix">对称矩阵</param>
    /// <returns>单位特征向量</returns>
    public static Double[] SmallestEigenvector(Double[][] matrix)
    {
        var (values, vectors) = SymmetricEigen(matrix);
        var index = 0;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] < values[index]) index = i;
        }

        var n = values.Length;
        var result = new Double[n];
        for (var i = 0; i < n; i++) result[i] = vectors[i][index];

        return result;
    }

    /// <summary>高斯消元解线性方程组（列主元）</summary>
    /// <param name="matrix">系数矩阵</param>
    /// <param name="b">右端向量</param>
    /// <returns>解向量</returns>
    public static Double[] Solve(Double[][] matrix, Double[] b)
    {
        var n = b.Length;
        var a = new Double[n][];
        for (var i = 0; i < n; i++)
        {
            a[i] = new Double[n + 1];
            Array.Copy(matrix[i], a[i], n);
            a[i][n] = b[i];
        }

        for (var col = 0; col < n; col++)
        {
            var pivot = col;
            for (var row = col + 1; row < n; row++)
            {
                if (Math.Abs(a[row][col]) > Math.Abs(a[pivot][col])) pivot = row;
            }
            if (Math.Abs(a[pivot][col]) < 1e-12) throw new InvalidOperationException("方程组奇异，无法求解标定参数");

            if (pivot != col) (a[pivot], a[col]) = (a[col], a[pivot]);

            var divisor = a[col][col];
            for (var k = col; k <= n; k++) a[col][k] /= divisor;

            for (var row = 0; row < n; row++)
            {
                if (row == col) continue;

                var factor = a[row][col];
                if (factor == 0) continue;

                for (var k = col; k <= n; k++) a[row][k] -= factor * a[col][k];
            }
        }

        var result = new Double[n];
        for (var i = 0; i < n; i++) result[i] = a[i][n];

        return result;
    }

    /// <summary>最小二乘解</summary>
    /// <param name="matrix">系数矩阵</param>
    /// <param name="b">右端向量</param>
    /// <returns>解向量</returns>
    public static Double[] LeastSquares(Double[][] matrix, Double[] b)
    {
        var rows = matrix.Length;
        var cols = matrix[0].Length;
        var normal = new Double[cols][];
        var rhs = new Double[cols];
        for (var i = 0; i < cols; i++)
        {
            normal[i] = new Double[cols];
            for (var j = 0; j < cols; j++)
            {
                var sum = 0.0;
                for (var k = 0; k < rows; k++) sum += matrix[k][i] * matrix[k][j];
                normal[i][j] = sum;
            }

            var value = 0.0;
            for (var k = 0; k < rows; k++) value += matrix[k][i] * b[k];
            rhs[i] = value;
        }

        return Solve(normal, rhs);
    }

    /// <summary>矩阵乘法</summary>
    /// <param name="a">左矩阵</param>
    /// <param name="b">右矩阵</param>
    /// <returns>乘积矩阵</returns>
    public static Double[][] Multiply(Double[][] a, Double[][] b)
    {
        var rows = a.Length;
        var inner = b.Length;
        var cols = b[0].Length;
        var result = new Double[rows][];
        for (var i = 0; i < rows; i++)
        {
            result[i] = new Double[cols];
            for (var k = 0; k < inner; k++)
            {
                var value = a[i][k];
                if (value == 0) continue;

                for (var j = 0; j < cols; j++) result[i][j] += value * b[k][j];
            }
        }

        return result;
    }

    /// <summary>3x3 矩阵求逆</summary>
    /// <param name="matrix">3x3 矩阵</param>
    /// <returns>逆矩阵</returns>
    /// <exception cref="InvalidOperationException">矩阵奇异时抛出</exception>
    public static Double[][] Inverse3(Double[][] matrix)
    {
        var det = matrix[0][0] * (matrix[1][1] * matrix[2][2] - matrix[1][2] * matrix[2][1])
            - matrix[0][1] * (matrix[1][0] * matrix[2][2] - matrix[1][2] * matrix[2][0])
            + matrix[0][2] * (matrix[1][0] * matrix[2][1] - matrix[1][1] * matrix[2][0]);
        if (Math.Abs(det) < 1e-15) throw new InvalidOperationException("矩阵奇异，无法求逆");

        var inverse = new Double[3][];
        for (var i = 0; i < 3; i++) inverse[i] = new Double[3];

        inverse[0][0] = (matrix[1][1] * matrix[2][2] - matrix[1][2] * matrix[2][1]) / det;
        inverse[0][1] = (matrix[0][2] * matrix[2][1] - matrix[0][1] * matrix[2][2]) / det;
        inverse[0][2] = (matrix[0][1] * matrix[1][2] - matrix[0][2] * matrix[1][1]) / det;
        inverse[1][0] = (matrix[1][2] * matrix[2][0] - matrix[1][0] * matrix[2][2]) / det;
        inverse[1][1] = (matrix[0][0] * matrix[2][2] - matrix[0][2] * matrix[2][0]) / det;
        inverse[1][2] = (matrix[0][2] * matrix[1][0] - matrix[0][0] * matrix[1][2]) / det;
        inverse[2][0] = (matrix[1][0] * matrix[2][1] - matrix[1][1] * matrix[2][0]) / det;
        inverse[2][1] = (matrix[0][1] * matrix[2][0] - matrix[0][0] * matrix[2][1]) / det;
        inverse[2][2] = (matrix[0][0] * matrix[1][1] - matrix[0][1] * matrix[1][0]) / det;

        return inverse;
    }
}
