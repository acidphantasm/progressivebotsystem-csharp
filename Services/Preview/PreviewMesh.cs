using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace ProgressiveBotSystem.Services.Preview;

internal record MeshGroup(byte[] Indices, string? Texture, bool ShortIndices);

internal record SceneMesh(float[] Matrix, byte[] Positions, byte[] Uv, byte[] Normals, List<MeshGroup> Groups);

internal record SceneTexture(int Format, int Width, int Height, byte[] Data);

internal record PreviewItem(string Bundle, string Slot, string Name, int Parent, bool IsOptic = false);

internal static class PreviewMesh
{
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int UvChannel = 4;
    private const int WeightChannel = 12;
    private const int BoneIndexChannel = 13;

    internal static object Pack(SceneMesh mesh, CancellationToken token)
    {
        var vertices = MemoryMarshal.Cast<byte, Vector3>(mesh.Positions);
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var point in vertices)
        {
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        var step = (max - min) / ushort.MaxValue;
        var encoded = new ushort[vertices.Length * 3];
        for (var i = 0; i < vertices.Length; i++)
        {
            if ((i & 1023) == 0)
            {
                token.ThrowIfCancellationRequested();
            }
            for (var axis = 0; axis < 3; axis++)
            {
                encoded[i * 3 + axis] =
                    step[axis] == 0
                        ? (ushort)0
                        : (ushort)Math.Clamp(MathF.Round((vertices[i][axis] - min[axis]) / step[axis]), 0, ushort.MaxValue);
            }
        }
        var uv = MemoryMarshal.Cast<byte, float>(mesh.Uv);
        var half = new Half[uv.Length];
        for (var i = 0; i < uv.Length; i++)
        {
            if ((i & 1023) == 0)
            {
                token.ThrowIfCancellationRequested();
            }
            half[i] = (Half)uv[i];
        }
        return new
        {
            mesh.Matrix,
            Origin = new[] { min.X, min.Y, min.Z },
            Step = new[] { step.X, step.Y, step.Z },
            Positions = MemoryMarshal.AsBytes(encoded.AsSpan()).ToArray(),
            Uv = MemoryMarshal.AsBytes(half.AsSpan()).ToArray(),
            mesh.Normals,
            mesh.Groups,
        };
    }

    internal static Matrix4x4 Transform(Field node)
    {
        var rotation = node["m_LocalRotation"];
        return Matrix4x4.CreateScale(Vector(node["m_LocalScale"]))
            * Matrix4x4.CreateFromQuaternion(
                new Quaternion(rotation["x"].Float, rotation["y"].Float, rotation["z"].Float, rotation["w"].Float)
            )
            * Matrix4x4.CreateTranslation(Vector(node["m_LocalPosition"]));
    }

    internal static Vector3 Vector(Field field)
    {
        return new Vector3(field["x"].Float, field["y"].Float, field["z"].Float);
    }

    internal static float[] Rows(Matrix4x4 m)
    {
        return [m.M11, m.M21, m.M31, m.M41, m.M12, m.M22, m.M32, m.M42, m.M13, m.M23, m.M33, m.M43];
    }

    internal static Matrix4x4 Bind(Field m)
    {
        return new Matrix4x4(
            m["e00"].Float,
            m["e10"].Float,
            m["e20"].Float,
            m["e30"].Float,
            m["e01"].Float,
            m["e11"].Float,
            m["e21"].Float,
            m["e31"].Float,
            m["e02"].Float,
            m["e12"].Float,
            m["e22"].Float,
            m["e32"].Float,
            m["e03"].Float,
            m["e13"].Float,
            m["e23"].Float,
            m["e33"].Float
        );
    }

    private static int GetComponentWidth(int format)
    {
        return format switch
        {
            0 or 10 or 11 => 4,
            1 or 4 or 5 or 8 or 9 => 2,
            >= 2 and <= 7 => 1,
            _ => throw new InvalidDataException("Unknown Unity vertex format."),
        };
    }

    private static float ReadVertexComponent(ReadOnlySpan<byte> bytes, int format)
    {
        return format switch
        {
            0 => BinaryPrimitives.ReadSingleLittleEndian(bytes),
            1 => (float)BinaryPrimitives.ReadHalfLittleEndian(bytes),
            2 => bytes[0] / 255f,
            3 => Math.Max(-1f, (sbyte)bytes[0] / 127f),
            4 => BinaryPrimitives.ReadUInt16LittleEndian(bytes) / 65535f,
            5 => Math.Max(-1f, BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32767f),
            6 => bytes[0],
            7 => (sbyte)bytes[0],
            8 => BinaryPrimitives.ReadUInt16LittleEndian(bytes),
            9 => BinaryPrimitives.ReadInt16LittleEndian(bytes),
            10 => BinaryPrimitives.ReadUInt32LittleEndian(bytes),
            11 => BinaryPrimitives.ReadInt32LittleEndian(bytes),
            _ => throw new InvalidDataException("Unknown Unity vertex format."),
        };
    }

    internal static SceneMesh Decode(
        Field mesh,
        byte[] vertices,
        Matrix4x4 matrix,
        Matrix4x4?[] palette,
        List<string?> textures,
        CancellationToken token
    )
    {
        var data = mesh["m_VertexData"];
        var count = data["m_VertexCount"].Int;
        var channels = data["m_Channels"]
            .Items.Select(channel =>
                (
                    Stream: channel["stream"].Int,
                    Offset: channel["offset"].Int,
                    Format: channel["format"].Int,
                    Size: channel["dimension"].Int & 15
                )
            )
            .ToArray();
        var strides = new int[channels.Max(channel => channel.Stream) + 1];
        foreach (var channel in channels.Where(channel => channel.Size > 0))
        {
            strides[channel.Stream] = Math.Max(strides[channel.Stream], channel.Offset + GetComponentWidth(channel.Format) * channel.Size);
        }
        var starts = new int[strides.Length];
        for (var stream = 1; stream < starts.Length; stream++)
        {
            starts[stream] = checked(starts[stream - 1] + strides[stream - 1] * count + 15) & ~15;
        }
        float ReadComponent(int channelIndex, int vertex, int component)
        {
            var channel = channels[channelIndex];
            return ReadVertexComponent(
                vertices.AsSpan(
                    starts[channel.Stream]
                        + vertex * strides[channel.Stream]
                        + channel.Offset
                        + component * GetComponentWidth(channel.Format)
                ),
                channel.Format
            );
        }
        var positions = new Vector3[count];
        var uv = channels.Length > UvChannel && channels[UvChannel].Size >= 2 ? new Vector2[count] : [];
        var skin =
            palette.Length > 0
            && channels.Length > BoneIndexChannel
            && channels[WeightChannel].Size > 0
            && channels[BoneIndexChannel].Size > 0;
        var normals = skin && channels[NormalChannel].Size >= 3 ? new byte[count * 3] : [];
        var normalMatrices =
            normals.Length == 0
                ? []
                : palette
                    .Select(p =>
                        p.HasValue && Matrix4x4.Invert(p.Value, out var inverse) ? Matrix4x4.Transpose(inverse) : Matrix4x4.Identity
                    )
                    .ToArray();
        for (var i = 0; i < count; i++)
        {
            if ((i & 1023) == 0)
            {
                token.ThrowIfCancellationRequested();
            }
            var point = new Vector3(
                ReadComponent(PositionChannel, i, 0),
                ReadComponent(PositionChannel, i, 1),
                ReadComponent(PositionChannel, i, 2)
            );
            if (skin)
            {
                var sum = Vector3.Zero;
                var normal =
                    normals.Length > 0
                        ? new Vector3(
                            ReadComponent(NormalChannel, i, 0),
                            ReadComponent(NormalChannel, i, 1),
                            ReadComponent(NormalChannel, i, 2)
                        )
                        : Vector3.Zero;
                var blendedNormal = Vector3.Zero;
                float total = 0;
                for (var j = 0; j < Math.Min(channels[WeightChannel].Size, channels[BoneIndexChannel].Size); j++)
                {
                    var weight = ReadComponent(WeightChannel, i, j);
                    var bone = (int)ReadComponent(BoneIndexChannel, i, j);
                    if (weight > 0 && (uint)bone < palette.Length && palette[bone] is { } pose)
                    {
                        sum += Vector3.Transform(point, pose) * weight;
                        if (normals.Length > 0)
                        {
                            blendedNormal += Vector3.TransformNormal(normal, normalMatrices[bone]) * weight;
                        }
                        total += weight;
                    }
                }
                if (total <= 0)
                {
                    throw new InvalidDataException("Missing skin bone.");
                }
                point = sum / total;
                if (normals.Length > 0 && blendedNormal.LengthSquared() > 0)
                {
                    blendedNormal = Vector3.Normalize(blendedNormal);
                    for (var axis = 0; axis < 3; axis++)
                    {
                        normals[i * 3 + axis] = unchecked((byte)(sbyte)MathF.Round(blendedNormal[axis] * 127));
                    }
                }
            }
            positions[i] = point;
            if (uv.Length > 0)
            {
                uv[i] = new Vector2(ReadComponent(UvChannel, i, 0), ReadComponent(UvChannel, i, 1));
            }
        }
        var groups = new List<MeshGroup>();
        var indices = mesh["m_IndexBuffer"].Bytes;
        var shortIndices = mesh["m_IndexFormat"].Int == 0;
        var indexWidth = shortIndices ? 2 : 4;
        foreach (var sub in mesh["m_SubMeshes"].Items)
        {
            if (sub["topology"].Int != 0 || sub["baseVertex"].Int != 0)
            {
                throw new InvalidDataException("Unsupported submesh layout.");
            }
            var bytes = indices.AsSpan(sub["firstByte"].Int, checked(sub["indexCount"].Int * indexWidth)).ToArray();
            groups.Add(new MeshGroup(bytes, textures.ElementAtOrDefault(groups.Count), shortIndices));
        }
        return new SceneMesh(
            Rows(skin ? Matrix4x4.Identity : matrix),
            MemoryMarshal.AsBytes(positions.AsSpan()).ToArray(),
            MemoryMarshal.AsBytes(uv.AsSpan()).ToArray(),
            normals,
            groups
        );
    }
}
