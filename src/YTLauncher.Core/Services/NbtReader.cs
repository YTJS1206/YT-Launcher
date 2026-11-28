using System.IO.Compression;
using System.Text;

namespace YTLauncher.Core.Services;

public sealed record SaveInfo(string LevelName, string Version, DateTimeOffset LastPlayed, bool Hardcore);

/// <summary>
/// 只读的 NBT 解析：把 level.dat 之类的文件转成可读文本。
/// 数组只展示前若干项，避免大文件把界面撑爆。
/// </summary>
public static class NbtReader
{
    private const int MaxLines = 4000;
    private const int ArrayPreview = 8;

    /// <summary>从 level.dat 里提取几个关键字段，用于存档列表展示。</summary>
    public static SaveInfo? ReadSaveInfo(string levelDatPath)
    {
        try
        {
            var root = ReadRoot(levelDatPath);
            if (!root.TryGetValue("Data", out var dataObj) || dataObj is not Dictionary<string, object?> data)
                return null;

            var name = data.TryGetValue("LevelName", out var ln) ? ln as string ?? "" : "";
            var lastPlayed = data.TryGetValue("LastPlayed", out var lp) && lp is long ms
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime()
                : DateTimeOffset.MinValue;

            var hardcore = data.TryGetValue("hardcore", out var hc) && hc is byte b && b != 0;

            var version = "";
            if (data.TryGetValue("Version", out var vObj) && vObj is Dictionary<string, object?> v &&
                v.TryGetValue("Name", out var vn))
                version = vn as string ?? "";

            return new SaveInfo(string.IsNullOrWhiteSpace(name) ? "(未命名)" : name, version, lastPlayed, hardcore);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Dictionary<string, object?> ReadRoot(string path)
    {
        var raw = File.ReadAllBytes(path);

        if (raw.Length > 2 && raw[0] == 0x1F && raw[1] == 0x8B)
        {
            using var gzip = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
            using var buffer = new MemoryStream();
            gzip.CopyTo(buffer);
            raw = buffer.ToArray();
        }

        using var reader = new BinaryReader(new MemoryStream(raw), Encoding.UTF8, leaveOpen: false);
        var type = reader.ReadByte();
        if (type != 10) throw new InvalidDataException("根标签不是 Compound");

        ReadString(reader); // 根名
        return ReadCompoundAsDictionary(reader);
    }

    private static Dictionary<string, object?> ReadCompoundAsDictionary(BinaryReader reader)
    {
        var dict = new Dictionary<string, object?>(StringComparer.Ordinal);

        while (true)
        {
            var type = reader.ReadByte();
            if (type == 0) return dict;

            var name = ReadString(reader);
            dict[name] = ReadValue(reader, type);
        }
    }

    private static object? ReadValue(BinaryReader reader, byte type)
    {
        switch (type)
        {
            case 1: return reader.ReadByte();
            case 2: return ReadI16(reader);
            case 3: return ReadI32(reader);
            case 4: return ReadI64(reader);
            case 5: return ReadF32(reader);
            case 6: return ReadF64(reader);
            case 7:
            {
                var length = ReadI32(reader);
                return reader.ReadBytes(length);
            }
            case 8: return ReadString(reader);
            case 9:
            {
                var elementType = reader.ReadByte();
                var length = ReadI32(reader);
                var list = new List<object?>(Math.Max(0, length));
                for (var i = 0; i < length; i++) list.Add(ReadValue(reader, elementType));
                return list;
            }
            case 10: return ReadCompoundAsDictionary(reader);
            case 11:
            {
                var length = ReadI32(reader);
                var array = new int[length];
                for (var i = 0; i < length; i++) array[i] = ReadI32(reader);
                return array;
            }
            case 12:
            {
                var length = ReadI32(reader);
                var array = new long[length];
                for (var i = 0; i < length; i++) array[i] = ReadI64(reader);
                return array;
            }
            default: throw new InvalidDataException($"不认识的 NBT 类型：{type}");
        }
    }

    public static string Describe(string path)
    {
        var raw = File.ReadAllBytes(path);

        // 1F 8B → gzip
        if (raw.Length > 2 && raw[0] == 0x1F && raw[1] == 0x8B)
        {
            using var gzip = new GZipStream(new MemoryStream(raw), CompressionMode.Decompress);
            using var buffer = new MemoryStream();
            gzip.CopyTo(buffer);
            raw = buffer.ToArray();
        }

        using var reader = new BinaryReader(new MemoryStream(raw), Encoding.UTF8, leaveOpen: false);
        var lines = new List<string>();

        var type = reader.ReadByte();
        if (type != 10) throw new InvalidDataException($"根标签不是 Compound（type={type}）");

        var rootName = ReadString(reader);
        lines.Add($"根：{rootName}（Compound）");
        WriteCompound(reader, lines, 1);

        if (lines.Count >= MaxLines)
            lines.Add($"…… 超过 {MaxLines} 行，已截断");

        return string.Join(Environment.NewLine, lines);
    }

    private static void WriteCompound(BinaryReader reader, List<string> lines, int depth)
    {
        while (true)
        {
            var type = reader.ReadByte();
            if (type == 0) return;

            var name = ReadString(reader);
            WriteTag(reader, type, name, depth, lines);

            if (lines.Count >= MaxLines) return;
        }
    }

    private static void WriteTag(BinaryReader reader, byte type, string name, int depth, List<string> lines)
    {
        var pad = new string(' ', depth * 2);
        var value = "";

        switch (type)
        {
            case 1: value = reader.ReadByte().ToString(); break;
            case 2: value = ReadI16(reader).ToString(); break;
            case 3: value = ReadI32(reader).ToString(); break;
            case 4: value = ReadI64(reader).ToString(); break;
            case 5: value = ReadF32(reader).ToString("0.###"); break;
            case 6: value = ReadF64(reader).ToString("0.###"); break;
            case 7:
            {
                var length = ReadI32(reader);
                value = $"[{length} bytes] " + Preview(reader, length);
                break;
            }
            case 8: value = ReadString(reader); break;
            case 9: WriteList(reader, name, depth, lines); return;
            case 10:
                lines.Add($"{pad}{name}: Compound");
                WriteCompound(reader, lines, depth + 1);
                return;
            case 11:
            {
                var length = ReadI32(reader);
                var items = new List<string>();
                for (var i = 0; i < length && i < ArrayPreview; i++) items.Add(ReadI32(reader).ToString());
                reader.BaseStream.Seek(Math.Max(0, (length - items.Count) * 4L), SeekOrigin.Current);
                value = $"[{length} ints] " + string.Join(", ", items) + (length > items.Count ? " …" : "");
                break;
            }
            case 12:
            {
                var length = ReadI32(reader);
                var items = new List<string>();
                for (var i = 0; i < length && i < ArrayPreview; i++) items.Add(ReadI64(reader).ToString());
                reader.BaseStream.Seek(Math.Max(0, (length - items.Count) * 8L), SeekOrigin.Current);
                value = $"[{length} longs] " + string.Join(", ", items) + (length > items.Count ? " …" : "");
                break;
            }
            default:
                throw new InvalidDataException($"不认识的 NBT 类型：{type}");
        }

        lines.Add($"{pad}{name}: {value}");
    }

    private static void WriteList(BinaryReader reader, string name, int depth, List<string> lines)
    {
        var elementType = reader.ReadByte();
        var length = ReadI32(reader);
        var pad = new string(' ', depth * 2);

        lines.Add($"{pad}{name}: List<{TypeName(elementType)}>（{length} 项）");

        for (var i = 0; i < length; i++)
        {
            if (lines.Count >= MaxLines) return;
            WriteTag(reader, elementType, "[" + i + "]", depth + 1, lines);
        }
    }

    private static string Preview(BinaryReader reader, int length)
    {
        var shown = Math.Min(length, ArrayPreview);
        var bytes = new StringBuilder();

        for (var i = 0; i < length; i++)
        {
            var b = reader.ReadByte();
            if (i < shown) bytes.Append(b.ToString("x2")).Append(' ');
        }

        return bytes.ToString().TrimEnd() + (length > shown ? " …" : "");
    }

    private static string ReadString(BinaryReader reader)
    {
        var length = ReadU16(reader);
        if (length == 0) return "";

        var bytes = reader.ReadBytes(length);
        return Encoding.UTF8.GetString(bytes);
    }

    // NBT 是大端；BinaryReader 默认小端，所以全部手写
    private static ushort ReadU16(BinaryReader r) =>
        (ushort)((r.ReadByte() << 8) | r.ReadByte());

    private static short ReadI16(BinaryReader r) => (short)ReadU16(r);

    private static int ReadI32(BinaryReader r)
    {
        var b = r.ReadBytes(4);
        Array.Reverse(b);
        return BitConverter.ToInt32(b, 0);
    }

    private static long ReadI64(BinaryReader r)
    {
        var b = r.ReadBytes(8);
        Array.Reverse(b);
        return BitConverter.ToInt64(b, 0);
    }

    private static float ReadF32(BinaryReader r)
    {
        var b = r.ReadBytes(4);
        Array.Reverse(b);
        return BitConverter.ToSingle(b, 0);
    }

    private static double ReadF64(BinaryReader r)
    {
        var b = r.ReadBytes(8);
        Array.Reverse(b);
        return BitConverter.ToDouble(b, 0);
    }

    private static string TypeName(byte type) => type switch
    {
        1 => "Byte",
        2 => "Short",
        3 => "Int",
        4 => "Long",
        5 => "Float",
        6 => "Double",
        7 => "ByteArray",
        8 => "String",
        9 => "List",
        10 => "Compound",
        11 => "IntArray",
        12 => "LongArray",
        _ => "?"
    };
}
