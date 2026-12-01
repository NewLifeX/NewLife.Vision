namespace NewLife.Vision.Detection.Onnx;

/// <summary>ONNX 算子子集实现</summary>
/// <remarks>
/// 覆盖卷积类模型常见算子：Conv、池化、激活、逐元素运算、矩阵乘、拼接与形状变换、缩放与切片。
/// 全部按 NCHW 行优先浮点计算，不依赖任何原生库；遇到未实现的算子会抛出明确异常，避免静默出错。
/// </remarks>
internal static class OnnxOps
{
    /// <summary>执行一个节点</summary>
    /// <param name="node">节点</param>
    /// <param name="inputs">已解析的输入张量，缺失的可选输入为 null</param>
    /// <returns>输出张量</returns>
    /// <exception cref="NotSupportedException">算子未实现时抛出</exception>
    public static OnnxTensor[] Execute(OnnxNode node, OnnxTensor[] inputs) => node.OpType switch
    {
        "Conv" => [Conv(node, inputs)],
        "Relu" => [Unary(inputs[0], x => x > 0 ? x : 0)],
        "Sigmoid" => [Unary(inputs[0], x => (Single)(1 / (1 + Math.Exp(-x))))],
        "Tanh" => [Unary(inputs[0], x => (Single)Math.Tanh(x))],
        "LeakyRelu" => [Unary(inputs[0], x => x >= 0 ? x : x * node.GetFloat("alpha", 0.01f))],
        "HardSigmoid" => [Unary(inputs[0], x => Math.Min(1, Math.Max(0, node.GetFloat("alpha", 0.2f) * x + node.GetFloat("beta", 0.5f))))],
        "Clip" => [Clip(node, inputs)],
        "Exp" => [Unary(inputs[0], x => (Single)Math.Exp(x))],
        "Sqrt" => [Unary(inputs[0], x => (Single)Math.Sqrt(Math.Max(0, x)))],
        "Neg" => [Unary(inputs[0], x => -x)],
        "Identity" => [inputs[0]],
        "Cast" => [inputs[0]],
        "Add" => [Broadcast(inputs[0], inputs[1], (a, b) => a + b)],
        "Sub" => [Broadcast(inputs[0], inputs[1], (a, b) => a - b)],
        "Mul" => [Broadcast(inputs[0], inputs[1], (a, b) => a * b)],
        "Div" => [Broadcast(inputs[0], inputs[1], (a, b) => a / b)],
        "MaxPool" => [Pool(node, inputs[0], true)],
        "AveragePool" => [Pool(node, inputs[0], false)],
        "GlobalAveragePool" => [GlobalAveragePool(inputs[0])],
        "Softmax" => [Softmax(node, inputs[0])],
        "Concat" => [Concat(node, inputs)],
        "Reshape" => [Reshape(inputs[0], inputs[1])],
        "Flatten" => [Flatten(node, inputs[0])],
        "Squeeze" => [Squeeze(node, inputs[0])],
        "Unsqueeze" => [Unsqueeze(node, inputs[0])],
        "Transpose" => [Transpose(node, inputs[0])],
        "Gemm" => [Gemm(node, inputs[0], inputs[1], inputs.Length > 2 ? inputs[2] : null)],
        "MatMul" => [MatMul(inputs[0], inputs[1])],
        "BatchNormalization" => [BatchNormalization(node, inputs)],
        "Constant" => [node.GetTensor("value") ?? throw new NotSupportedException("Constant 节点缺少 value 属性")],
        "Split" => Split(node, inputs[0]),
        "Slice" => [Slice(node, inputs)],
        "Gather" => [Gather(node, inputs[0], inputs[1])],
        "Resize" => [Resize(node, inputs)],
        _ => throw new NotSupportedException($"暂不支持的 ONNX 算子 {node.OpType}"),
    };

    private static OnnxTensor Unary(OnnxTensor source, Func<Single, Single> map)
    {
        var data = new Single[source.Length];
        for (var i = 0; i < data.Length; i++) data[i] = map(source.Data[i]);
        return new OnnxTensor(source.Dims, data);
    }

    private static OnnxTensor Clip(OnnxNode node, OnnxTensor[] inputs)
    {
        var min = node.GetFloat("min", Single.NegativeInfinity);
        var max = node.GetFloat("max", Single.PositiveInfinity);
        if (inputs.Length > 1 && inputs[1] != null) min = inputs[1].Data[0];
        if (inputs.Length > 2 && inputs[2] != null) max = inputs[2].Data[0];

        return Unary(inputs[0], x => Math.Min(max, Math.Max(min, x)));
    }

    /// <summary>按通道或标量广播的逐元素运算</summary>
    private static OnnxTensor Broadcast(OnnxTensor a, OnnxTensor b, Func<Single, Single, Single> map)
    {
        if (a.Length == b.Length && SameDims(a.Dims, b.Dims))
        {
            var data = new Single[a.Length];
            for (var i = 0; i < data.Length; i++) data[i] = map(a.Data[i], b.Data[i]);
            return new OnnxTensor(a.Dims, data);
        }

        if (b.Length == 1)
        {
            var scale = b.Data[0];
            return Unary(a, x => map(x, scale));
        }

        if (a.Length == 1)
        {
            var scale = a.Data[0];
            return Unary(b, x => map(scale, x));
        }

        // NCHW 上按通道广播：[1, C, 1, 1] 或 [C]
        if (a.Dims.Length == 4 && b.Length == a.Dims[1])
        {
            var data = new Single[a.Length];
            var channel = a.Dims[1];
            var spatial = a.Dims[2] * a.Dims[3];
            for (var c = 0; c < channel; c++)
            {
                var value = b.Data[c];
                for (var i = 0; i < spatial; i++)
                {
                    var index = c * spatial + i;
                    data[index] = map(a.Data[index], value);
                }
            }
            return new OnnxTensor(a.Dims, data);
        }

        if (b.Dims.Length == 4 && a.Length == b.Dims[1]) return Broadcast(b, a, (x, y) => map(y, x));

        throw new NotSupportedException($"不支持的广播组合 {a} 与 {b}");
    }

    private static OnnxTensor Conv(OnnxNode node, OnnxTensor[] inputs)
    {
        var x = inputs[0];
        var w = inputs[1];
        var b = inputs.Length > 2 ? inputs[2] : null;
        if (x.Dims.Length != 4 || w.Dims.Length != 4) throw new NotSupportedException("Conv 只支持 4 维输入");

        var batch = x.Dims[0];
        var inChannels = x.Dims[1];
        var inHeight = x.Dims[2];
        var inWidth = x.Dims[3];
        var outChannels = w.Dims[0];
        var group = node.GetInt32("group", 1);
        var kernel = node.GetInts("kernel_shape", [w.Dims[2], w.Dims[3]]);
        var strides = node.GetInts("strides", [1, 1]);
        var pads = node.GetInts("pads", [0, 0, 0, 0]);
        var dilations = node.GetInts("dilations", [1, 1]);

        var kernelHeight = kernel[0];
        var kernelWidth = kernel[1];
        var outHeight = (inHeight + pads[0] + pads[2] - dilations[0] * (kernelHeight - 1) - 1) / strides[0] + 1;
        var outWidth = (inWidth + pads[1] + pads[3] - dilations[1] * (kernelWidth - 1) - 1) / strides[1] + 1;
        var result = new Single[batch * outChannels * outHeight * outWidth];
        var inGroup = inChannels / group;
        var outGroup = outChannels / group;

        for (var n = 0; n < batch; n++)
        {
            for (var oc = 0; oc < outChannels; oc++)
            {
                var g = oc / outGroup;
                var bias = b != null ? b.Data[oc] : 0;
                var outBase = (n * outChannels + oc) * outHeight * outWidth;
                for (var oy = 0; oy < outHeight; oy++)
                {
                    for (var ox = 0; ox < outWidth; ox++)
                    {
                        var sum = bias;
                        for (var ic = 0; ic < inGroup; ic++)
                        {
                            var channel = g * inGroup + ic;
                            var xBase = (n * inChannels + channel) * inHeight * inWidth;
                            var wBase = (oc * inGroup + ic) * kernelHeight * kernelWidth;
                            for (var ky = 0; ky < kernelHeight; ky++)
                            {
                                var iy = oy * strides[0] - pads[0] + ky * dilations[0];
                                if (iy < 0 || iy >= inHeight) continue;

                                for (var kx = 0; kx < kernelWidth; kx++)
                                {
                                    var ix = ox * strides[1] - pads[1] + kx * dilations[1];
                                    if (ix < 0 || ix >= inWidth) continue;

                                    sum += x.Data[xBase + iy * inWidth + ix] * w.Data[wBase + ky * kernelWidth + kx];
                                }
                            }
                        }

                        result[outBase + oy * outWidth + ox] = sum;
                    }
                }
            }
        }

        return new OnnxTensor([batch, outChannels, outHeight, outWidth], result);
    }

    private static OnnxTensor Pool(OnnxNode node, OnnxTensor x, Boolean max)
    {
        if (x.Dims.Length != 4) throw new NotSupportedException("池化只支持 4 维输入");

        var batch = x.Dims[0];
        var channels = x.Dims[1];
        var inHeight = x.Dims[2];
        var inWidth = x.Dims[3];
        var kernel = node.GetInts("kernel_shape", [2, 2]);
        var strides = node.GetInts("strides", [kernel[0], kernel[1]]);
        var pads = node.GetInts("pads", [0, 0, 0, 0]);
        var outHeight = (inHeight + pads[0] + pads[2] - kernel[0]) / strides[0] + 1;
        var outWidth = (inWidth + pads[1] + pads[3] - kernel[1]) / strides[1] + 1;
        var result = new Single[batch * channels * outHeight * outWidth];

        for (var n = 0; n < batch; n++)
        {
            for (var c = 0; c < channels; c++)
            {
                var xBase = (n * channels + c) * inHeight * inWidth;
                var outBase = (n * channels + c) * outHeight * outWidth;
                for (var oy = 0; oy < outHeight; oy++)
                {
                    for (var ox = 0; ox < outWidth; ox++)
                    {
                        var best = max ? Single.MinValue : 0f;
                        var count = 0;
                        for (var ky = 0; ky < kernel[0]; ky++)
                        {
                            var iy = oy * strides[0] - pads[0] + ky;
                            if (iy < 0 || iy >= inHeight) continue;

                            for (var kx = 0; kx < kernel[1]; kx++)
                            {
                                var ix = ox * strides[1] - pads[1] + kx;
                                if (ix < 0 || ix >= inWidth) continue;

                                var value = x.Data[xBase + iy * inWidth + ix];
                                best = max ? Math.Max(best, value) : best + value;
                                count++;
                            }
                        }

                        if (!max) best = count > 0 ? best / count : 0;
                        result[outBase + oy * outWidth + ox] = best;
                    }
                }
            }
        }

        return new OnnxTensor([batch, channels, outHeight, outWidth], result);
    }

    private static OnnxTensor GlobalAveragePool(OnnxTensor x)
    {
        if (x.Dims.Length != 4) throw new NotSupportedException("全局平均池化只支持 4 维输入");

        var batch = x.Dims[0];
        var channels = x.Dims[1];
        var spatial = x.Dims[2] * x.Dims[3];
        var result = new Single[batch * channels];
        for (var n = 0; n < batch; n++)
        {
            for (var c = 0; c < channels; c++)
            {
                var baseIndex = (n * channels + c) * spatial;
                var sum = 0f;
                for (var i = 0; i < spatial; i++) sum += x.Data[baseIndex + i];
                result[n * channels + c] = spatial > 0 ? sum / spatial : 0;
            }
        }

        return new OnnxTensor([batch, channels, 1, 1], result);
    }

    private static OnnxTensor Softmax(OnnxNode node, OnnxTensor x)
    {
        var axis = node.GetInt32("axis", -1);
        if (axis < 0) axis += x.Dims.Length;

        var outer = 1;
        for (var i = 0; i < axis; i++) outer *= x.Dims[i];
        var inner = x.Dims[axis];
        var stride = x.Length / (outer * inner);
        var data = new Single[x.Length];
        for (var o = 0; o < outer; o++)
        {
            for (var s = 0; s < stride; s++)
            {
                var max = Single.MinValue;
                for (var i = 0; i < inner; i++)
                {
                    var index = (o * inner + i) * stride + s;
                    if (x.Data[index] > max) max = x.Data[index];
                }

                var sum = 0.0;
                for (var i = 0; i < inner; i++)
                {
                    var index = (o * inner + i) * stride + s;
                    var value = Math.Exp(x.Data[index] - max);
                    data[index] = (Single)value;
                    sum += value;
                }

                for (var i = 0; i < inner; i++)
                {
                    var index = (o * inner + i) * stride + s;
                    data[index] = (Single)(data[index] / sum);
                }
            }
        }

        return new OnnxTensor(x.Dims, data);
    }

    private static OnnxTensor Concat(OnnxNode node, OnnxTensor[] inputs)
    {
        var axis = node.GetInt32("axis", 0);
        var first = inputs[0];
        if (axis < 0) axis += first.Dims.Length;

        var dims = (Int32[])first.Dims.Clone();
        var total = 0;
        foreach (var item in inputs)
        {
            if (item == null) continue;
            total += item.Dims[axis];
        }
        dims[axis] = total;

        var outer = 1;
        for (var i = 0; i < axis; i++) outer *= dims[i];
        var inner = 1;
        for (var i = axis + 1; i < dims.Length; i++) inner *= dims[i];

        var data = new Single[outer * total * inner];
        for (var o = 0; o < outer; o++)
        {
            var offset = 0;
            foreach (var item in inputs)
            {
                if (item == null) continue;

                var block = item.Dims[axis] * inner;
                Array.Copy(item.Data, o * block, data, o * total * inner + offset, block);
                offset += block;
            }
        }

        return new OnnxTensor(dims, data);
    }

    private static OnnxTensor Reshape(OnnxTensor x, OnnxTensor shape)
    {
        var dims = new Int32[shape.Length];
        var negative = -1;
        var known = 1;
        for (var i = 0; i < shape.Length; i++)
        {
            dims[i] = (Int32)shape.Data[i];
            if (dims[i] < 0) negative = i;
            else known *= dims[i];
        }

        if (negative >= 0) dims[negative] = known > 0 ? x.Length / known : 1;
        return x.Reshape(dims);
    }

    private static OnnxTensor Flatten(OnnxNode node, OnnxTensor x)
    {
        var axis = node.GetInt32("axis", 1);
        if (axis < 0) axis += x.Dims.Length;

        var outer = 1;
        for (var i = 0; i < axis; i++) outer *= x.Dims[i];
        var inner = outer > 0 ? x.Length / outer : 0;
        return x.Reshape([outer, inner]);
    }

    private static OnnxTensor Squeeze(OnnxNode node, OnnxTensor x)
    {
        var axes = node.GetInts("axes");
        var list = new List<Int32>();
        for (var i = 0; i < x.Dims.Length; i++)
        {
            var remove = axes.Length == 0 ? x.Dims[i] == 1 : Array.IndexOf(axes, i) >= 0;
            if (!remove) list.Add(x.Dims[i]);
        }

        return x.Reshape(list.ToArray());
    }

    private static OnnxTensor Unsqueeze(OnnxNode node, OnnxTensor x)
    {
        var axes = node.GetInts("axes");
        var dims = new List<Int32>(x.Dims);
        foreach (var axis in axes)
        {
            var index = axis < 0 ? axis + dims.Count + 1 : axis;
            dims.Insert(Math.Min(index, dims.Count), 1);
        }

        return x.Reshape(dims.ToArray());
    }

    private static OnnxTensor Transpose(OnnxNode node, OnnxTensor x)
    {
        var perm = node.GetInts("perm");
        if (perm.Length == 0)
        {
            perm = new Int32[x.Dims.Length];
            for (var i = 0; i < perm.Length; i++) perm[i] = perm.Length - 1 - i;
        }

        var dims = new Int32[x.Dims.Length];
        for (var i = 0; i < dims.Length; i++) dims[i] = x.Dims[perm[i]];

        var data = new Single[x.Length];
        var index = new Int32[x.Dims.Length];
        for (var i = 0; i < x.Length; i++)
        {
            var source = 0;
            var stride = 1;
            for (var d = x.Dims.Length - 1; d >= 0; d--)
            {
                source += index[d] * stride;
                stride *= x.Dims[d];
            }

            var target = 0;
            var targetStride = 1;
            for (var d = dims.Length - 1; d >= 0; d--)
            {
                target += index[perm[d]] * targetStride;
                targetStride *= dims[d];
            }

            data[target] = x.Data[source];

            for (var d = x.Dims.Length - 1; d >= 0; d--)
            {
                if (++index[d] < x.Dims[d]) break;
                index[d] = 0;
            }
        }

        return new OnnxTensor(dims, data);
    }

    private static OnnxTensor MatMul(OnnxTensor a, OnnxTensor b)
    {
        if (a.Dims.Length != 2 || b.Dims.Length != 2) throw new NotSupportedException("MatMul 只支持二维矩阵");

        var rows = a.Dims[0];
        var common = a.Dims[1];
        if (b.Dims[0] != common) throw new InvalidDataException($"MatMul 维度不匹配 {a} × {b}");

        var columns = b.Dims[1];
        var data = new Single[rows * columns];
        for (var i = 0; i < rows; i++)
        {
            for (var j = 0; j < columns; j++)
            {
                var sum = 0f;
                for (var k = 0; k < common; k++) sum += a.Data[i * common + k] * b.Data[k * columns + j];
                data[i * columns + j] = sum;
            }
        }

        return new OnnxTensor([rows, columns], data);
    }

    private static OnnxTensor Gemm(OnnxNode node, OnnxTensor a, OnnxTensor b, OnnxTensor c)
    {
        var transA = node.GetInt32("transA") != 0;
        var transB = node.GetInt32("transB") != 0;
        var alpha = node.GetFloat("alpha", 1);
        var beta = node.GetFloat("beta", 1);

        var left = transA ? Transpose(new OnnxNode(), a) : a;
        var right = transB ? Transpose(new OnnxNode(), b) : b;
        var product = MatMul(left, right);
        if (alpha != 1) product = Unary(product, x => x * alpha);
        if (c == null) return product;

        return Broadcast(product, c, (x, y) => x + beta * y);
    }

    private static OnnxTensor BatchNormalization(OnnxNode node, OnnxTensor[] inputs)
    {
        var x = inputs[0];
        var scale = inputs[1];
        var bias = inputs[2];
        var mean = inputs[3];
        var variance = inputs[4];
        var epsilon = node.GetFloat("epsilon", 1e-5f);

        var channels = x.Dims.Length > 1 ? x.Dims[1] : 1;
        var spatial = x.Length / Math.Max(1, channels * x.Dims[0]);
        var data = new Single[x.Length];
        for (var n = 0; n < x.Dims[0]; n++)
        {
            for (var c = 0; c < channels; c++)
            {
                var factor = (Single)(scale.Data[c] / Math.Sqrt(variance.Data[c] + epsilon));
                var offset = bias.Data[c] - mean.Data[c] * factor;
                var baseIndex = (n * channels + c) * spatial;
                for (var i = 0; i < spatial; i++) data[baseIndex + i] = x.Data[baseIndex + i] * factor + offset;
            }
        }

        return new OnnxTensor(x.Dims, data);
    }

    private static OnnxTensor[] Split(OnnxNode node, OnnxTensor x)
    {
        var axis = node.GetInt32("axis", 0);
        if (axis < 0) axis += x.Dims.Length;

        var splits = node.GetInts("split");
        var outer = 1;
        for (var i = 0; i < axis; i++) outer *= x.Dims[i];
        var inner = 1;
        for (var i = axis + 1; i < x.Dims.Length; i++) inner *= x.Dims[i];

        if (splits.Length == 0)
        {
            var count = node.Outputs.Count;
            var each = x.Dims[axis] / Math.Max(1, count);
            splits = new Int32[count];
            for (var i = 0; i < count; i++) splits[i] = each;
        }

        var results = new OnnxTensor[splits.Length];
        var offset = 0;
        for (var s = 0; s < splits.Length; s++)
        {
            var dims = (Int32[])x.Dims.Clone();
            dims[axis] = splits[s];
            var data = new Single[outer * splits[s] * inner];
            for (var o = 0; o < outer; o++)
            {
                Array.Copy(x.Data, o * x.Dims[axis] * inner + offset, data, o * splits[s] * inner, splits[s] * inner);
            }
            results[s] = new OnnxTensor(dims, data);
            offset += splits[s] * inner;
        }

        return results;
    }

    private static OnnxTensor Slice(OnnxNode node, OnnxTensor[] inputs)
    {
        var x = inputs[0];
        var starts = inputs.Length > 1 && inputs[1] != null ? ToInts(inputs[1]) : node.GetInts("starts");
        var ends = inputs.Length > 2 && inputs[2] != null ? ToInts(inputs[2]) : node.GetInts("ends");
        var axes = inputs.Length > 3 && inputs[3] != null ? ToInts(inputs[3]) : node.GetInts("axes");
        if (axes.Length == 0)
        {
            axes = new Int32[starts.Length];
            for (var i = 0; i < axes.Length; i++) axes[i] = i;
        }

        var begin = new Int32[x.Dims.Length];
        var end = (Int32[])x.Dims.Clone();
        for (var i = 0; i < axes.Length; i++)
        {
            var axis = axes[i] < 0 ? axes[i] + x.Dims.Length : axes[i];
            var start = Math.Max(0, Math.Min(x.Dims[axis], starts[i] < 0 ? starts[i] + x.Dims[axis] : starts[i]));
            var stop = Math.Min(x.Dims[axis], ends[i] < 0 ? ends[i] + x.Dims[axis] : ends[i]);
            begin[axis] = start;
            end[axis] = Math.Max(start, stop);
        }

        return Crop(x, begin, end);
    }

    private static OnnxTensor Crop(OnnxTensor x, Int32[] begin, Int32[] end)
    {
        var dims = new Int32[x.Dims.Length];
        for (var i = 0; i < dims.Length; i++) dims[i] = end[i] - begin[i];

        var length = 1;
        foreach (var item in dims) length *= item;

        var data = new Single[length];
        var index = new Int32[x.Dims.Length];
        for (var i = 0; i < length; i++)
        {
            var source = 0;
            var stride = 1;
            for (var d = x.Dims.Length - 1; d >= 0; d--)
            {
                source += (index[d] + begin[d]) * stride;
                stride *= x.Dims[d];
            }

            data[i] = x.Data[source];
            for (var d = x.Dims.Length - 1; d >= 0; d--)
            {
                if (++index[d] < dims[d]) break;
                index[d] = 0;
            }
        }

        return new OnnxTensor(dims, data);
    }

    private static OnnxTensor Gather(OnnxNode node, OnnxTensor x, OnnxTensor indices)
    {
        var axis = node.GetInt32("axis", 0);
        if (axis < 0) axis += x.Dims.Length;

        var outer = 1;
        for (var i = 0; i < axis; i++) outer *= x.Dims[i];
        var inner = 1;
        for (var i = axis + 1; i < x.Dims.Length; i++) inner *= x.Dims[i];
        var step = x.Dims[axis] * inner;

        var dims = new List<Int32>();
        for (var i = 0; i < axis; i++) dims.Add(x.Dims[i]);
        dims.Add(indices.Length);
        for (var i = axis + 1; i < x.Dims.Length; i++) dims.Add(x.Dims[i]);

        var data = new Single[outer * indices.Length * inner];
        for (var o = 0; o < outer; o++)
        {
            for (var k = 0; k < indices.Length; k++)
            {
                var index = (Int32)indices.Data[k];
                if (index < 0) index += x.Dims[axis];
                Array.Copy(x.Data, o * step + index * inner, data, (o * indices.Length + k) * inner, inner);
            }
        }

        return new OnnxTensor(dims.ToArray(), data);
    }

    private static OnnxTensor Resize(OnnxNode node, OnnxTensor[] inputs)
    {
        var x = inputs[0];
        if (x.Dims.Length != 4) throw new NotSupportedException("Resize 只支持 4 维输入");

        Single[] scales = null;
        if (inputs.Length > 3 && inputs[3] != null && inputs[3].Length >= 2) scales = inputs[3].Data;
        else if (inputs.Length > 2 && inputs[2] != null && inputs[2].Length >= 2) scales = inputs[2].Data;

        Int32[] sizes = null;
        if (scales == null && inputs.Length > 3 && inputs[3] != null && inputs[3].Length == 4)
        {
            sizes = ToInts(inputs[3]);
        }

        var outHeight = sizes != null ? sizes[2] : (Int32)Math.Round(x.Dims[2] * (scales != null ? scales[2] : 1));
        var outWidth = sizes != null ? sizes[3] : (Int32)Math.Round(x.Dims[3] * (scales != null ? scales[3] : 1));
        outHeight = Math.Max(1, outHeight);
        outWidth = Math.Max(1, outWidth);

        var batch = x.Dims[0];
        var channels = x.Dims[1];
        var inHeight = x.Dims[2];
        var inWidth = x.Dims[3];
        var data = new Single[batch * channels * outHeight * outWidth];
        var scaleY = (Double)inHeight / outHeight;
        var scaleX = (Double)inWidth / outWidth;
        for (var n = 0; n < batch; n++)
        {
            for (var c = 0; c < channels; c++)
            {
                var source = (n * channels + c) * inHeight * inWidth;
                var target = (n * channels + c) * outHeight * outWidth;
                for (var y = 0; y < outHeight; y++)
                {
                    var sy = Math.Min(inHeight - 1, (Int32)(y * scaleY));
                    for (var xx = 0; xx < outWidth; xx++)
                    {
                        var sx = Math.Min(inWidth - 1, (Int32)(xx * scaleX));
                        data[target + y * outWidth + xx] = x.Data[source + sy * inWidth + sx];
                    }
                }
            }
        }

        return new OnnxTensor([batch, channels, outHeight, outWidth], data);
    }

    private static Int32[] ToInts(OnnxTensor tensor)
    {
        var result = new Int32[tensor.Length];
        for (var i = 0; i < result.Length; i++) result[i] = (Int32)tensor.Data[i];
        return result;
    }

    private static Boolean SameDims(Int32[] a, Int32[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }

        return true;
    }
}
