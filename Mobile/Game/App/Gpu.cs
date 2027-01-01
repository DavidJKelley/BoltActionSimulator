using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media.Imaging;
using BoltAction.Mobile;

namespace BoltAction.App.Film;

// The same types as in the Gpu.cs of the Windows game, which draws with Direct3D. Here the page draws with WebGL.

/// <summary>A corner of a model. An alpha of 255 in the colour takes on the colour of the instance, 0 keeps its own.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Vertex { public Vector3 At, Normal; public uint Colour; }

/// <summary>Where one copy of a model stands. Glow: 0 lit by the sun, 1 shines by itself.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Instance
{
    /// <summary>The first three rows of the transformation, and the colour with its glow.</summary>
    public Vector4 X, Y, Z, Tint;
    /// <summary>A copy of a model at a place, in a colour.</summary>
    public Instance(in Matrix4x4 m, Vector3 tint, float glow = 0) =>
        (X, Y, Z, Tint) = (new(m.M11, m.M21, m.M31, m.M41), new(m.M12, m.M22, m.M32, m.M42), new(m.M13, m.M23, m.M33, m.M43), new(tint, glow));
}

/// <summary>A picture that always faces the camera: smoke, dust or fire.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Sprite { public Vector3 At; public float Size; public Vector4 Colour; public float Picture, Turn, Add, Unused; }

/// <summary>A model in the shared buffers.</summary>
public sealed record Mesh(int FirstIndex, int Count, int FirstVertex);

/// <summary>What the camera sees and how the light falls.</summary>
public sealed class View
{
    /// <summary>Where the camera is, and what it looks at.</summary>
    public Vector3 Eye, Look;
    /// <summary>The angle the camera sees, in radians from top to bottom.</summary>
    public float FieldOfView = 0.7f;
    /// <summary>The direction to the sun, and the colours of its light, the sky and the ground.</summary>
    public Vector3 Sun = Vector3.Normalize(new(0.55f, 0.8f, 0.45f)), SunColour = new(1.05f, 0.98f, 0.86f), SkyLight = new(0.50f, 0.55f, 0.64f), GroundLight = new(0.30f, 0.27f, 0.22f), Fog = new(0.6f, 0.66f, 0.72f), Zenith = new(0.3f, 0.42f, 0.6f);
    /// <summary>The size of the table, and the distances over which mist hides the land.</summary>
    public float TableWidth, TableHeight, FogFrom = 70, FogTo = 230;
    /// <summary>The camera is planned for a wide picture. An upright one sees more above and below, so that what matters is not outside at the sides.</summary>
    public float Half(float aspect) => MathF.Tan(FieldOfView / 2) * Math.Max(1, 1.2f / aspect);
    /// <summary>From the table to the screen. Held upright, the phone sees a wider angle from top to bottom.</summary>
    public Matrix4x4 Matrix(float aspect) => Matrix4x4.CreateLookAt(Eye, Look, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(2 * MathF.Atan(Half(aspect)), aspect, 0.5f, 700);
}

/// <summary>Sends the models to the page once, and for every picture where their copies stand.</summary>
public sealed unsafe class Gpu : IDisposable
{
    /// <summary>The canvas on the page that shows the film. The window sets it before the film is made.</summary>
    internal static int Canvas;

    private readonly int _canvas = Canvas;
    private readonly List<string> _scene = [];
    private readonly List<BitmapSource> _pictures = [];
    private readonly Dictionary<Mesh, Instance[]> _sent = [];
    private int _epoch;

    private void Tell(string message) { _scene.Add(message); if (_epoch == Page.Epoch) Bridge.Send(message); }
    private static string Pack<T>(ReadOnlySpan<T> data) where T : unmanaged => "\"" + Convert.ToBase64String(MemoryMarshal.AsBytes(data)) + "\"";
    private string Picture(byte[] pixels, int width, int height)
    {
        if (System.Windows.Media.Imaging.Picture.Of(pixels) is not { } id) return $"[{width},{height},{Pack<byte>(pixels)}]";
        if (System.Windows.Media.Imaging.Picture.Find(id) is { } b) _pictures.Add(b);
        return id.ToString();
    }

    /// <summary>The pictures of smoke, fire and flashes.</summary>
    public void SetPuffs(int size, byte[][] pictures) => Tell($"[\"gp\",{_canvas},{size},[{string.Join(",", pictures.Select(p => Picture(p, size, size)))}]]");
    /// <summary>The pictures of the table and of the land around it.</summary>
    public void SetGround(int width, int height, byte[] table, int beyondWidth, int beyondHeight, byte[] beyond) =>
        Tell($"[\"gg\",{_canvas},{Picture(table, width, height)},{Picture(beyond, beyondWidth, beyondHeight)}]");
    /// <summary>The corners and triangles of every model.</summary>
    public void SetModels(Vertex[] vertices, int[] indices) => Tell($"[\"gm\",{_canvas},{Pack<Vertex>(vertices)},{Pack<int>(indices)}]");

    /// <summary>Sends one picture of the film to the page, where film.js draws it.</summary>
    public void Draw(View view, int width, int height, Mesh ground, IReadOnlyList<(Mesh Mesh, List<Instance> Copies)> models, List<Sprite> sprites, byte* pixels, int stride)
    {
        if (_epoch != Page.Epoch)
        {
            _epoch = Page.Epoch;
            _sent.Clear();
            foreach (var p in _pictures) p.Send();
            foreach (var m in _scene) Bridge.Send(m);
        }
        float aspect = width / (float)height, half = view.Half(aspect);
        Vector3 ahead = Vector3.Normalize(view.Look - view.Eye), right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), up = Vector3.Cross(right, ahead);
        // The sun's view of the whole table
        Vector3 middle = new(view.TableWidth / 2, 0, view.TableHeight / 2);
        var reach = MathF.Sqrt(view.TableWidth * view.TableWidth + view.TableHeight * view.TableHeight) + 10;
        var light = Matrix4x4.CreateLookAt(middle + view.Sun * 80, middle, Vector3.UnitY) * Matrix4x4.CreateOrthographic(reach, reach, 1, 180);
        var numbers = new float[72];
        var matrices = MemoryMarshal.Cast<float, Matrix4x4>(numbers.AsSpan(0, 32));
        (matrices[0], matrices[1]) = (view.Matrix(aspect), light);
        var rest = MemoryMarshal.Cast<float, Vector4>(numbers.AsSpan(32));
        (rest[0], rest[1], rest[2], rest[3], rest[4]) = (new(view.Sun, 0), new(view.SunColour, 0), new(view.SkyLight, 0), new(view.GroundLight, 0), new(view.Fog, view.FogTo - view.FogFrom));
        (rest[5], rest[6], rest[7], rest[8], rest[9]) = (new(view.Zenith, 0), new(view.Eye, view.FogFrom), new(view.TableWidth, view.TableHeight, 0, 0), new(right, half * aspect), new(up, half));

        // The country does not move: of every model only the copies after the first one that changed are sent
        var b = new StringBuilder();
        foreach (var (mesh, copies) in models)
        {
            var now = CollectionsMarshal.AsSpan(copies);
            var before = _sent.GetValueOrDefault(mesh) ?? [];
            var same = 0;
            while (same < now.Length && same < before.Length && MemoryMarshal.AsBytes(now.Slice(same, 1)).SequenceEqual(MemoryMarshal.AsBytes(before.AsSpan(same, 1)))) same++;
            if (b.Length > 0) b.Append(',');
            b.Append($"[{mesh.FirstIndex},{mesh.Count},{mesh.FirstVertex},{now.Length},{same}");
            if (same < now.Length) b.Append(',').Append(Pack<Instance>(now[same..]));
            b.Append(']');
            if (same < now.Length || before.Length != now.Length) _sent[mesh] = now.ToArray();
        }
        Bridge.Send($"[\"gd\",{_canvas},{Pack<float>(numbers)},[{ground.FirstIndex},{ground.Count},{ground.FirstVertex}],[{b}],{Pack<Sprite>(CollectionsMarshal.AsSpan(sprites))}]");
    }

    /// <summary>Gives everything back.</summary>
    public void Dispose() => Bridge.Send($"[\"gx\",{_canvas}]");
}
