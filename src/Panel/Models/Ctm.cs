using System.Buffers.Binary;

namespace ArnoSc.Panel;

/// <summary>Reads the points and triangles of an OpenCTM file packed with its MG2 method, the format
/// of the RSI website's ship holograms. Normals, texture maps and other attributes are skipped.
/// Written from the OpenCTM format's specification (compressMG2.c in OpenCTM 1.0.3).</summary>
public static class Ctm
{
    public sealed record Mesh(float[] Points, int[] Triangles, float[] Min, float[] Max);

    public static Mesh Read(byte[] file)
    {
        int at = 0;
        uint U32()
        {
            uint v = BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(at, 4));
            at += 4;
            return v;
        }
        float F32() => BitConverter.Int32BitsToSingle((int)U32());
        void Expect(string tag)
        {
            if (at + 4 > file.Length || System.Text.Encoding.ASCII.GetString(file, at, 4) != tag)
                throw new FormatException($"Expected {tag.TrimEnd('\0')} in the model file.");
            at += 4;
        }

        Expect("OCTM");
        if (U32() != 5)
            throw new FormatException("Unknown OpenCTM version.");
        Expect("MG2\0");
        int points = checked((int)U32()), triangles = checked((int)U32());
        U32(); // texture maps
        U32(); // attribute maps
        U32(); // flags
        int comment = checked((int)U32());
        at += comment;

        Expect("MG2H");
        float precision = F32();
        F32(); // normal precision
        float[] min = [F32(), F32(), F32()], max = [F32(), F32(), F32()];
        uint[] division = [U32(), U32(), U32()];
        if (division.Any(d => d == 0) || points <= 0 || triangles <= 0 || points > 20_000_000 || triangles > 40_000_000)
            throw new FormatException("Bad model header.");

        int[] Integers(int count, int size)
        {
            int packed = checked((int)U32());
            int properties = at, start = at + 5;
            if (start + packed > file.Length)
                throw new FormatException("The model file ends early.");
            at = start + packed;
            int n = checked(count * size);
            var raw = Lzma.Unpack(file, properties, start, checked(n * 4));
            // Stored a byte at a time, most significant first, each component apart.
            var values = new int[n];
            for (int i = 0; i < count; i++)
                for (int k = 0; k < size; k++)
                {
                    int j = i + k * count;
                    values[i * size + k] = raw[j] << 24 | raw[j + n] << 16 | raw[j + 2 * n] << 8 | raw[j + 3 * n];
                }
            return values;
        }

        Expect("VERT");
        var offsets = Integers(points, 3);
        Expect("GIDX");
        var cells = Integers(points, 1);
        Expect("INDX");
        var indices = Integers(triangles, 3);

        for (int i = 1; i < points; i++)
            cells[i] += cells[i - 1];
        for (int i = 0; i < triangles; i++)
        {
            if (i >= 1)
                indices[i * 3] += indices[(i - 1) * 3];
            indices[i * 3 + 2] += indices[i * 3];
            if (i >= 1 && indices[i * 3] == indices[(i - 1) * 3])
                indices[i * 3 + 1] += indices[(i - 1) * 3 + 1];
            else
                indices[i * 3 + 1] += indices[i * 3];
        }
        foreach (int index in indices)
            if ((uint)index >= (uint)points)
                throw new FormatException("Bad triangle in the model file.");

        // Each point is an offset from the corner of its grid cell; x runs on from the last point in the same cell.
        float[] cell = [(max[0] - min[0]) / division[0], (max[1] - min[1]) / division[1], (max[2] - min[2]) / division[2]];
        long plane = (long)division[0] * division[1];
        var result = new float[points * 3];
        int lastCell = int.MaxValue, lastX = 0;
        for (int i = 0; i < points; i++)
        {
            long g = (uint)cells[i];
            long z = g / plane, rest = g - z * plane, y = rest / division[0], x = rest - y * division[0];
            int dx = offsets[i * 3];
            if (cells[i] == lastCell)
                dx += lastX;
            result[i * 3] = precision * dx + x * cell[0] + min[0];
            result[i * 3 + 1] = precision * offsets[i * 3 + 1] + y * cell[1] + min[1];
            result[i * 3 + 2] = precision * offsets[i * 3 + 2] + z * cell[2] + min[2];
            (lastCell, lastX) = (cells[i], dx);
        }
        return new Mesh(result, indices, min, max);
    }
}
