using System.Buffers.Binary;
using System.Text;

namespace ProgressiveBotSystem.Services.Preview;

internal sealed class UnityBundle
{
    private const int DirectoryAtEnd = 128;
    private const int AlignBlockData = 512;
    private const int CompressionMask = 63;

    internal UnityBundle(string path, CancellationToken cancellationToken)
    {
        var file = new BundleReader(ReadFile(path, cancellationToken));
        if (file.ReadNullTerminatedString() != "UnityFS" || file.ReadInt32BigEndian() < 7)
        {
            throw new InvalidDataException("Unsupported Unity bundle.");
        }
        file.ReadNullTerminatedString();
        file.ReadNullTerminatedString();
        file.Skip(8);
        var compressedSize = file.ReadInt32BigEndian();
        var size = file.ReadInt32BigEndian();
        var flags = file.ReadInt32BigEndian();
        file.Align(16);
        var dataStart = file.Position;
        if ((flags & DirectoryAtEnd) != 0)
        {
            file.Position = file.Data.Count - compressedSize;
        }
        var info = new BundleReader(Expand(file.Bytes(compressedSize), size, flags));
        if ((flags & DirectoryAtEnd) != 0)
        {
            file.Position = dataStart;
        }
        if ((flags & AlignBlockData) != 0)
        {
            file.Align(16);
        }
        info.Skip(16);
        var blocks = new (int Size, int Compressed, int Codec)[info.ReadInt32BigEndian()];
        for (var i = 0; i < blocks.Length; i++)
        {
            blocks[i] = (info.ReadInt32BigEndian(), info.ReadInt32BigEndian(), info.ReadUInt16BigEndian());
        }
        var data = new byte[blocks.Sum(block => block.Size)];
        var offset = 0;
        foreach (var block in blocks)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ExpandInto(file.Bytes(block.Compressed), data.AsSpan(offset, block.Size), block.Codec);
            offset += block.Size;
        }
        var count = info.ReadInt32BigEndian();
        for (var i = 0; i < count; i++)
        {
            var start = checked((int)info.ReadInt64BigEndian());
            var length = checked((int)info.ReadInt64BigEndian());
            info.Skip(4);
            Files.Add(info.ReadNullTerminatedString(), new ArraySegment<byte>(data, start, length));
        }
    }

    internal Dictionary<string, ArraySegment<byte>> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal static string? ReadCabName(string path)
    {
        // Read the directory only. Some material dependencies are larger than the entire preview.
        using var stream = File.OpenRead(path);
        var header = new byte[Math.Min(stream.Length, 512)];
        stream.ReadExactly(header);
        var file = new BundleReader(header);
        if (file.ReadNullTerminatedString() != "UnityFS" || file.ReadInt32BigEndian() < 7)
        {
            return null;
        }
        file.ReadNullTerminatedString();
        file.ReadNullTerminatedString();
        file.Skip(8);
        var compressed = file.ReadInt32BigEndian();
        var size = file.ReadInt32BigEndian();
        var flags = file.ReadInt32BigEndian();
        file.Align(16);
        stream.Position = (flags & DirectoryAtEnd) != 0 ? stream.Length - compressed : file.Position;
        var bytes = new byte[compressed];
        stream.ReadExactly(bytes);
        var info = new BundleReader(Expand(bytes, size, flags));
        info.Skip(16);
        info.Skip(checked(10 * info.ReadInt32BigEndian()));
        var count = info.ReadInt32BigEndian();
        for (var i = 0; i < count; i++)
        {
            info.Skip(20);
            var name = info.ReadNullTerminatedString();
            if (!name.Contains('.'))
            {
                return name;
            }
        }
        return null;
    }

    internal static byte[] ReadFile(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var stream = File.OpenRead(path);
        var bytes = new byte[checked((int)stream.Length)];
        const int chunkSize = 65536;
        for (var offset = 0; offset < bytes.Length; )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunk = bytes.AsSpan(offset, Math.Min(chunkSize, bytes.Length - offset));
            stream.ReadExactly(chunk);
            offset += chunk.Length;
        }
        return bytes;
    }

    private static byte[] Expand(ReadOnlySpan<byte> source, int size, int codec)
    {
        var result = new byte[size];
        ExpandInto(source, result, codec);
        return result;
    }

    private static int ReadMatchOrLiteralLength(ReadOnlySpan<byte> source, ref int index, int length)
    {
        if (length == 15)
        {
            byte next;
            do
            {
                next = source[index++];
                length = checked(length + next);
            } while (next == 255);
        }
        return length;
    }

    private static void ExpandInto(ReadOnlySpan<byte> source, Span<byte> output, int codec)
    {
        switch (codec & CompressionMask)
        {
            case 0 when source.Length == output.Length:
                source.CopyTo(output);
                return;
            case 2:
            case 3:
                break;
            default:
                throw new InvalidDataException("Unsupported UnityFS compression.");
        }
        int input = 0,
            written = 0;
        while (input < source.Length)
        {
            var token = source[input++];
            var literal = ReadMatchOrLiteralLength(source, ref input, token >> 4);
            source.Slice(input, literal).CopyTo(output[written..]);
            input += literal;
            written += literal;
            if (input == source.Length)
            {
                break;
            }
            var distance = BinaryPrimitives.ReadUInt16LittleEndian(source[input..]);
            input += 2;
            var length = checked(4 + ReadMatchOrLiteralLength(source, ref input, token & 15));
            if (distance == 0 || distance > written || length > output.Length - written)
            {
                throw new InvalidDataException("Invalid LZ4 match.");
            }
            while (length > 0)
            {
                var chunk = Math.Min(distance, length);
                output.Slice(written - distance, chunk).CopyTo(output[written..]);
                written += chunk;
                length -= chunk;
            }
        }
        if (written != output.Length)
        {
            throw new InvalidDataException("Incomplete UnityFS block.");
        }
    }
}

internal sealed class BundleReader(ArraySegment<byte> data)
{
    internal ArraySegment<byte> Data { get; } = data;
    internal int Position { get; set; }

    internal void Skip(int size)
    {
        Position = checked(Position + size);
    }

    internal void Align(int alignment)
    {
        Position = Position + alignment - 1 & -alignment;
    }

    internal ReadOnlySpan<byte> Bytes(int size)
    {
        var bytes = Data.AsSpan(Position, size);
        Skip(size);
        return bytes;
    }

    internal byte Byte()
    {
        return Bytes(1)[0];
    }

    internal int ReadUInt16BigEndian()
    {
        return BinaryPrimitives.ReadUInt16BigEndian(Bytes(2));
    }

    internal int ReadInt32BigEndian()
    {
        return BinaryPrimitives.ReadInt32BigEndian(Bytes(4));
    }

    internal long ReadInt64BigEndian()
    {
        return BinaryPrimitives.ReadInt64BigEndian(Bytes(8));
    }

    internal int Short()
    {
        return BinaryPrimitives.ReadInt16LittleEndian(Bytes(2));
    }

    internal int Int()
    {
        return BinaryPrimitives.ReadInt32LittleEndian(Bytes(4));
    }

    internal long Long()
    {
        return BinaryPrimitives.ReadInt64LittleEndian(Bytes(8));
    }

    internal float Float()
    {
        return BinaryPrimitives.ReadSingleLittleEndian(Bytes(4));
    }

    internal string ReadNullTerminatedString()
    {
        var length = Data.AsSpan(Position).IndexOf((byte)0);
        var value = Encoding.UTF8.GetString(Bytes(length));
        Skip(1);
        return value;
    }
}
