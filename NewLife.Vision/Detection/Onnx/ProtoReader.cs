namespace NewLife.Vision.Detection.Onnx;

/// <summary>极简 protobuf 读取器，覆盖 ONNX 模型解析所需的线型</summary>
internal struct ProtoReader
{
    private readonly Byte[] _data;
    private Int32 _offset;

    public ProtoReader(Byte[] data)
    {
        _data = data;
        _offset = 0;
    }

    public Boolean End => _offset >= _data.Length;

    public Boolean TryReadTag(out Int32 field, out Int32 wire)
    {
        field = 0;
        wire = 0;
        if (_offset >= _data.Length) return false;

        var tag = ReadVarint();
        field = (Int32)(tag >> 3);
        wire = (Int32)(tag & 0x7);

        return field > 0;
    }

    public UInt64 ReadVarint()
    {
        UInt64 result = 0;
        var shift = 0;
        while (_offset < _data.Length)
        {
            var b = _data[_offset++];
            result |= (UInt64)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) break;

            shift += 7;
        }

        return result;
    }

    public Int32 ReadInt32() => (Int32)ReadVarint();

    public Single ReadFloat()
    {
        if (_offset + 4 > _data.Length) return 0;

        var value = BitConverter.ToSingle(_data, _offset);
        _offset += 4;
        return value;
    }

    public Byte[] ReadBytes()
    {
        var length = (Int32)ReadVarint();
        if (length <= 0 || _offset + length > _data.Length) return [];

        var result = new Byte[length];
        Array.Copy(_data, _offset, result, 0, length);
        _offset += length;
        return result;
    }

    public String ReadString() => System.Text.Encoding.UTF8.GetString(ReadBytes());

    public void Skip(Int32 wire)
    {
        switch (wire)
        {
            case 0:
                ReadVarint();
                break;
            case 1:
                _offset += 8;
                break;
            case 2:
                _offset += (Int32)ReadVarint();
                break;
            case 5:
                _offset += 4;
                break;
            default:
                _offset = _data.Length;
                break;
        }
    }
}
