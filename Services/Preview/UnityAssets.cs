using System.Text;

namespace ProgressiveBotSystem.Services.Preview;

internal sealed class Field(object? value)
{
    internal static readonly Field Empty = new(null);
    internal Field this[string key]
    {
        get { return value is Dictionary<string, Field> fields ? fields.GetValueOrDefault(key, Empty) : Empty; }
    }
    internal Field[] Items
    {
        get { return value as Field[] ?? []; }
    }
    internal byte[] Bytes
    {
        get { return value as byte[] ?? []; }
    }
    internal string Text
    {
        get { return value as string ?? ""; }
    }
    internal long Number
    {
        get { return Convert.ToInt64(value); }
    }
    internal int Int
    {
        get { return unchecked((int)Number); }
    }
    internal float Float
    {
        get { return Convert.ToSingle(value); }
    }
    internal long PathId
    {
        get { return this["m_PathID"].Number; }
    }
}

internal sealed class UnityAssets
{
    // Offsets in Unity's common string table used by serialized type trees.
    private static readonly Dictionary<int, string> CommonStrings = new()
    {
        [49] = "Array",
        [76] = "bool",
        [81] = "char",
        [106] = "data",
        [117] = "double",
        [155] = "first",
        [161] = "float",
        [222] = "int",
        [231] = "long long",
        [349] = "m_Enabled",
        [374] = "m_GameObject",
        [427] = "m_Name",
        [490] = "m_Script",
        [778] = "second",
        [789] = "short",
        [795] = "size",
        [800] = "SInt16",
        [807] = "SInt32",
        [814] = "SInt64",
        [821] = "SInt8",
        [840] = "string",
        [894] = "TypelessData",
        [907] = "UInt16",
        [914] = "UInt32",
        [921] = "UInt64",
        [928] = "UInt8",
        [934] = "unsigned int",
        [947] = "unsigned long long",
        [966] = "unsigned short",
        [1152] = "FileSize",
    };

    internal UnityAssets(string name, ArraySegment<byte> bytes, UnityBundle bundle, CancellationToken cancellationToken)
    {
        Name = name;
        Bundle = bundle;
        var reader = new BundleReader(bytes);
        reader.Skip(8);
        var version = reader.ReadInt32BigEndian();
        if (version is not (22 or 23))
        {
            throw new InvalidDataException($"Unsupported serialized file version {version}.");
        }
        reader.Skip(20);
        var dataOffset = checked((int)reader.ReadInt64BigEndian());
        reader.Skip(8);
        reader.ReadNullTerminatedString();
        reader.Skip(4);
        if (reader.Byte() == 0)
        {
            throw new InvalidDataException("Client bundle has no embedded type tree.");
        }
        var types = new (int Class, Node Root)[reader.Int()];
        for (var i = 0; i < types.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = reader.Int();
            reader.Skip(3 + (type == 114 ? 32 : 16));
            if (version == 23)
            {
                reader.Skip(20);
                if (!reader.Bytes(4).SequenceEqual("mhtt"u8) || reader.Int() != 23)
                {
                    throw new InvalidDataException("Unsupported type tree header.");
                }
            }
            types[i] = (type, ReadTree(reader));
            reader.Skip(checked(reader.Int() * 4));
        }
        var objectCount = reader.Int();
        for (var i = 0; i < objectCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            reader.Align(4);
            var id = reader.Long();
            var start = checked(dataOffset + (int)reader.Long());
            var size = reader.Int();
            var type = types[reader.Int()];
            Objects.Add(
                id,
                new Asset(
                    type.Class,
                    id,
                    token => ReadField(new BundleReader(bytes.Slice(start, size)), type.Root, token),
                    () =>
                    {
                        var cursor = new BundleReader(bytes.Slice(start, size));
                        return Encoding.UTF8.GetString(cursor.Bytes(cursor.Int()));
                    }
                )
            );
        }
        var scripts = reader.Int();
        for (var i = 0; i < scripts; i++)
        {
            reader.Skip(4);
            reader.Align(4);
            reader.Skip(8);
        }
        var externals = reader.Int();
        for (var i = 0; i < externals; i++)
        {
            reader.ReadNullTerminatedString();
            reader.Skip(20);
            Externals.Add(Path.GetFileName(reader.ReadNullTerminatedString()));
        }
    }

    internal Dictionary<long, Asset> Objects { get; } = [];
    internal List<string> Externals { get; } = [];
    internal string Name { get; }
    internal UnityBundle Bundle { get; }

    private static Node ReadTree(BundleReader reader)
    {
        var count = reader.Int();
        var size = reader.Int();
        var rows = reader.Bytes(checked(count * 32)).ToArray();
        var strings = reader.Bytes(size).ToArray();
        string Resolve(int offset)
        {
            if (offset < 0)
            {
                return CommonStrings.GetValueOrDefault(offset & int.MaxValue, "");
            }
            return Encoding.UTF8.GetString(strings, offset, Array.IndexOf(strings, (byte)0, offset) - offset);
        }
        var nodes = new BundleReader(rows);
        var stack = new Node[256];
        for (var i = 0; i < count; i++)
        {
            nodes.Skip(2);
            var depth = nodes.Byte();
            nodes.Skip(1);
            var type = Resolve(nodes.Int());
            var name = Resolve(nodes.Int());
            var length = nodes.Int();
            nodes.Skip(4);
            var node = new Node(name, type, length, (nodes.Int() & 0x4000) != 0);
            nodes.Skip(8);
            if (depth > 0)
            {
                stack[depth - 1].Children.Add(node);
            }
            stack[depth] = node;
        }
        return stack[0];
    }

    private static Field ReadField(BundleReader reader, Node node, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        object? value;
        switch (node.Type)
        {
            case "string":
                value = Encoding.UTF8.GetString(reader.Bytes(reader.Int()));
                reader.Align(4);
                break;
            case "TypelessData":
                value = reader.Bytes(reader.Int()).ToArray();
                break;
            case "bool":
            case "UInt8":
            case "char":
            case "SInt8":
                value = reader.Byte();
                break;
            case "UInt16":
            case "unsigned short":
            case "SInt16":
            case "short":
                value = reader.Short();
                break;
            case "UInt32":
            case "unsigned int":
            case "SInt32":
            case "int":
                value = reader.Int();
                break;
            case "UInt64":
            case "SInt64":
            case "FileSize":
            case "long long":
            case "unsigned long long":
                value = reader.Long();
                break;
            case "float":
                value = reader.Float();
                break;
            case "Array":
                var count = reader.Int();
                var element = node.Children[1];
                if (element.Size == 1 && element.Children.Count == 0)
                {
                    value = reader.Bytes(count).ToArray();
                    break;
                }
                if (count < 0 || count > reader.Data.Count - reader.Position)
                {
                    throw new InvalidDataException("Invalid serialized array size.");
                }
                var array = new Field[count];
                for (var i = 0; i < count; i++)
                {
                    array[i] = ReadField(reader, element, token);
                }
                value = array;
                break;
            default:
                if (node.Children.Count == 1 && node.Children[0].Type == "Array")
                {
                    var result = ReadField(reader, node.Children[0], token);
                    if (node.Align)
                    {
                        reader.Align(4);
                    }
                    return result;
                }
                if (node.Children.Count == 0)
                {
                    reader.Skip(node.Size);
                    value = null;
                    break;
                }
                var fields = new Dictionary<string, Field>();
                foreach (var child in node.Children)
                {
                    fields[child.Name] = ReadField(reader, child, token);
                }
                value = fields;
                break;
        }
        if (node.Align)
        {
            reader.Align(4);
        }
        return new Field(value);
    }

    private sealed record Node(string Name, string Type, int Size, bool Align)
    {
        internal List<Node> Children { get; } = [];
    }

    internal record Asset(int Class, long Id, Func<CancellationToken, Field> Read, Func<string> ReadName);
}
