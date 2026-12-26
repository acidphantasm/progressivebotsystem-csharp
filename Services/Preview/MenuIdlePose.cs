using System.Numerics;
using System.Text;

namespace ProgressiveBotSystem.Services.Preview;

internal sealed class MenuIdlePose
{
    private readonly Dictionary<uint, Channels> _curves = [];

    internal MenuIdlePose(UnityAssets file, string name, CancellationToken token)
    {
        var clip = file.Objects.Values.First(asset => asset.Class == 74 && asset.ReadName() == name).Read(token);
        var data = clip["m_MuscleClip"]["m_Clip"]["data"];
        var streamed = data["m_StreamedClip"];
        var dense = data["m_DenseClip"];
        var constants = data["m_ConstantClip"]["data"].Items;
        var streamCount = streamed["curveCount"].Int;
        var denseCount = dense["m_CurveCount"].Int;
        var samples = new float[streamCount + denseCount + constants.Length];
        var words = streamed["data"].Items;
        // The initialization frame and time-zero keys define the first idle frame.
        for (var i = 0; i < words.Length; )
        {
            var time = BitConverter.Int32BitsToSingle(words[i++].Int);
            if (time > 0)
            {
                break;
            }
            var count = words[i++].Int;
            for (var j = 0; j < count; j++, i += 5)
            {
                samples[words[i].Int] = BitConverter.Int32BitsToSingle(words[i + 4].Int);
            }
        }
        for (var i = 0; i < denseCount; i++)
        {
            samples[streamCount + i] = dense["m_SampleArray"].Items[i].Float;
        }
        for (var i = 0; i < constants.Length; i++)
        {
            samples[streamCount + denseCount + i] = constants[i].Float;
        }
        var offset = 0;
        foreach (var binding in clip["m_ClipBindingConstant"]["genericBindings"].Items)
        {
            if (binding["typeID"].Int != 4)
            {
                offset++;
                continue;
            }
            var hash = unchecked((uint)binding["path"].Int);
            if (!_curves.TryGetValue(hash, out var curve))
            {
                _curves[hash] = curve = new Channels();
            }
            var value = new Vector3(samples[offset], samples[offset + 1], samples[offset + 2]);
            offset += 3;
            switch (binding["attribute"].Int)
            {
                case 1:
                    curve.Position = value;
                    break;
                case 2:
                    curve.Rotation = Quaternion.Normalize(new Quaternion(value, samples[offset++]));
                    break;
                case 3:
                    curve.Scale = value;
                    break;
                case 4:
                    value *= MathF.PI / 180;
                    curve.Rotation = Quaternion.CreateFromRotationMatrix(
                        Matrix4x4.CreateRotationX(value.X) * Matrix4x4.CreateRotationY(value.Y) * Matrix4x4.CreateRotationZ(value.Z)
                    );
                    break;
                default:
                    throw new InvalidDataException("Unknown menu animation channel.");
            }
        }
        if (offset != samples.Length)
        {
            throw new InvalidDataException("Menu animation binding count mismatch.");
        }
    }

    internal Matrix4x4 Apply(string path, Matrix4x4 local)
    {
        if (!_curves.TryGetValue(GetPathHash(path), out var curve))
        {
            return local;
        }
        Matrix4x4.Decompose(local, out var scale, out var rotation, out var translation);
        return Matrix4x4.CreateScale(curve.Scale ?? scale)
            * Matrix4x4.CreateFromQuaternion(curve.Rotation ?? rotation)
            * Matrix4x4.CreateTranslation(curve.Position ?? translation);
    }

    private static uint GetPathHash(string path)
    {
        var crc = uint.MaxValue;
        foreach (var b in Encoding.UTF8.GetBytes(path))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = crc >> 1 ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
        }
        return ~crc;
    }

    private sealed class Channels
    {
        internal Vector3? Position;
        internal Quaternion? Rotation;
        internal Vector3? Scale;
    }
}
