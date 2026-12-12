using System.Globalization;
using System.Numerics;

namespace PreviewRender;

/// <summary>
/// Minimal Wavefront OBJ reader: collects v/vn/vt and expands faces into a triangle soup so the
/// renderer can draw without an index buffer.
/// </summary>
internal static class ObjLoader
{
    internal readonly record struct Vertex(Vector3 Position, Vector3 Normal, Vector2 Uv);

    public static List<Vertex> Load(string path, out Vector3 min, out Vector3 max)
    {
        List<Vertex> vertices = [];
        List<Vector3> positions = [];
        List<Vector3> normals = [];
        List<Vector2> uvs = [];

        min = new Vector3(float.MaxValue);
        max = new Vector3(float.MinValue);

        foreach (string raw in File.ReadLines(path))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            switch (parts[0])
            {
                case "v" when parts.Length >= 4:
                {
                    Vector3 p = new(Parse(parts[1]), Parse(parts[2]), Parse(parts[3]));
                    positions.Add(p);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    break;
                }
                case "vn" when parts.Length >= 4:
                    normals.Add(new Vector3(Parse(parts[1]), Parse(parts[2]), Parse(parts[3])));
                    break;
                case "vt" when parts.Length >= 3:
                    uvs.Add(new Vector2(Parse(parts[1]), Parse(parts[2])));
                    break;
                case "f" when parts.Length >= 4:
                {
                    int n = parts.Length - 1;
                    for (int i = 1; i + 2 < parts.Length; i++)
                    {
                        vertices.Add(Resolve(parts[1]));
                        vertices.Add(Resolve(parts[i + 1]));
                        vertices.Add(Resolve(parts[i + 2]));
                        _ = n;
                    }
                    break;
                }
            }
        }

        return vertices;

        Vertex Resolve(string token)
        {
            string[] idx = token.Split('/');
            Vector3 p = positions[Index(idx[0], positions.Count)];
            Vector3 n = idx.Length > 2 && idx[2].Length > 0 ? normals[Index(idx[2], normals.Count)] : Vector3.UnitY;
            Vector2 t = idx.Length > 1 && idx[1].Length > 0 ? uvs[Index(idx[1], uvs.Count)] : Vector2.Zero;
            return new Vertex(p, n, t);
        }
    }

    private static int Index(string text, int count)
    {
        int value = int.Parse(text, CultureInfo.InvariantCulture);
        return value < 0 ? count + value : value - 1;
    }

    private static float Parse(string text) => float.Parse(text, CultureInfo.InvariantCulture);
}
