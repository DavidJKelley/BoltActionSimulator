using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace BoltAction.App.Film;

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
    /// <summary>From the table to the screen.</summary>
    public Matrix4x4 Matrix(float aspect) => Matrix4x4.CreateLookAt(Eye, Look, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(FieldOfView, aspect, 0.5f, 700);
}

/// <summary>
/// Draws the 3D film with the graphics card (Direct3D 11, part of Windows), into memory: the same pictures go to the window and into a video.
/// The calls are made directly, so that no package is needed. Without a graphics card Windows does the drawing itself, only slower.
/// </summary>
public sealed unsafe class Gpu : IDisposable
{
    private const int Shadow = 2048;
    private const string Shaders = """
        cbuffer C : register(b0) { row_major float4x4 View; row_major float4x4 Light; float4 Sun, SunColour, SkyLight, GroundLight, Fog, Zenith, Eye, Table, Right, Up; };
        Texture2D Ground : register(t0); Texture2D Beyond : register(t1); Texture2DArray Puffs : register(t2); Texture2D Shadows : register(t3);
        SamplerState Smooth : register(s0); SamplerState Mirror : register(s1); SamplerComparisonState Compare : register(s2);
        struct VIn { float3 at : A; float3 normal : B; float4 colour : C; float4 x : D; float4 y : E; float4 z : F; float4 tint : G; };
        struct VOut { float4 pos : SV_Position; float3 world : A; float3 normal : B; float4 colour : C; };
        VOut Solid(VIn v) {
            VOut o; float4 p = float4(v.at, 1), n = float4(v.normal, 0);
            o.world = float3(dot(v.x, p), dot(v.y, p), dot(v.z, p));
            o.normal = float3(dot(v.x, n), dot(v.y, n), dot(v.z, n));
            o.pos = mul(float4(o.world, 1), View);
            o.colour = float4(v.colour.rgb * lerp(float3(1, 1, 1), v.tint.rgb, v.colour.a), v.tint.a);
            return o;
        }
        float4 Cast(VIn v) : SV_Position { float4 p = float4(v.at, 1); return mul(float4(dot(v.x, p), dot(v.y, p), dot(v.z, p), 1), Light); }
        float Lit(float3 world) {
            float4 s = mul(float4(world, 1), Light); float2 uv = float2(s.x * 0.5 + 0.5, 0.5 - s.y * 0.5);
            if (any(uv < 0.002) || any(uv > 0.998)) return 1;
            float sum = 0;
            [unroll] for (int i = -1; i <= 1; i++) [unroll] for (int j = -1; j <= 1; j++) sum += Shadows.SampleCmpLevelZero(Compare, uv + float2(i, j) / 2048.0, s.z - 0.0012);
            return sum / 9;
        }
        float3 Haze(float3 c, float3 world) { float d = distance(world, Eye.xyz); return lerp(c, Fog.rgb, saturate((d - Eye.w) / Fog.w)); }
        float3 Shade(float3 c, float3 n, float3 world) {
            float sun = saturate(dot(n, Sun.xyz));
            float3 light = SunColour.rgb * sun * Lit(world + n * 0.04) + lerp(GroundLight.rgb, SkyLight.rgb, n.y * 0.5 + 0.5);
            return c * light;
        }
        float4 SolidP(VOut i) : SV_Target { float3 n = normalize(i.normal); return float4(Haze(lerp(Shade(i.colour.rgb, n, i.world), i.colour.rgb, i.colour.a), i.world), 1); }
        float4 GroundP(VOut i) : SV_Target {
            float2 uv = i.world.xz / Table.xy; float3 n = normalize(i.normal);
            float3 far = Beyond.Sample(Mirror, i.world.xz / float2(72, 48)).rgb;
            float3 near = Ground.Sample(Smooth, saturate(uv)).rgb;
            float2 d = max(-i.world.xz, i.world.xz - Table.xy); float outside = max(d.x, d.y);
            float3 c = lerp(near, far * 0.72, smoothstep(-0.05, 0.05, outside));
            c = lerp(c, float3(0.95, 0.85, 0.6), 0.55 * (1 - smoothstep(0.03, 0.11, abs(outside))));
            return float4(Haze(Shade(c, n, i.world), i.world), 1);
        }
        struct SkyOut { float4 pos : SV_Position; float2 at : A; };
        SkyOut Sky(uint id : SV_VertexID) { SkyOut o; o.at = float2((id << 1) & 2, id & 2) * 2 - 1; o.pos = float4(o.at, 1, 1); return o; }
        float4 SkyP(SkyOut i) : SV_Target {
            float3 ahead = cross(Up.xyz, Right.xyz); float3 d = normalize(ahead + Right.xyz * i.at.x * Right.w + Up.xyz * i.at.y * Up.w);
            float3 c = lerp(Fog.rgb, Zenith.rgb, saturate(d.y * 2.2));
            return float4(c + SunColour.rgb * 0.35 * pow(saturate(dot(d, Sun.xyz)), 24), 1);
        }
        struct SIn { float3 at : A; float size : B; float4 colour : C; float4 more : D; };
        struct SOut { float4 pos : SV_Position; float3 uv : A; float4 colour : B; float add : C; float3 world : D; };
        SOut Puff(SIn s, uint id : SV_VertexID) {
            SOut o; float2 c = float2((id & 1) * 2.0 - 1, (id >> 1) * 2.0 - 1); float sn, cs; sincos(s.more.y, sn, cs);
            float2 r = float2(c.x * cs - c.y * sn, c.x * sn + c.y * cs) * s.size * 0.5;
            o.world = s.at + Right.xyz * r.x + Up.xyz * r.y; o.pos = mul(float4(o.world, 1), View);
            o.uv = float3(c.x * 0.5 + 0.5, 0.5 - c.y * 0.5, s.more.x); o.colour = s.colour; o.add = s.more.z; return o;
        }
        float4 PuffP(SOut i) : SV_Target {
            float4 t = Puffs.Sample(Smooth, i.uv); float3 c = t.rgb * i.colour.rgb; float a = i.colour.a;
            float fade = 1 - saturate((distance(i.world, Eye.xyz) - Eye.w) / Fog.w); a *= fade * saturate(distance(i.world, Eye.xyz) / 6 - 0.4);
            return float4(c * a, t.a * a * (1 - i.add));
        }
        """;

    /// <summary>What the shaders need to know, laid out as they expect it.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct Constants { public Matrix4x4 View, Light; public Vector4 Sun, SunColour, SkyLight, GroundLight, Fog, Zenith, Eye, Table, Right, Up; }
    [StructLayout(LayoutKind.Sequential)] private struct TextureDesc { public int Width, Height, Mips, Layers, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    [StructLayout(LayoutKind.Sequential)] private struct BufferDesc { public int Size, Usage, Bind, Cpu, Misc, Stride; }
    [StructLayout(LayoutKind.Sequential)] private struct Data { public void* At; public int Row, Slice; }
    [StructLayout(LayoutKind.Sequential)] private struct Element { public nint Name; public int Index, Format, Slot, Offset, PerInstance, Step; }
    [StructLayout(LayoutKind.Sequential)] private struct Viewport { public float X, Y, Width, Height, Near, Far; }
    [StructLayout(LayoutKind.Sequential)] private struct RasterDesc { public int Fill, Cull, Clockwise, Bias; public float BiasClamp, SlopeBias; public int DepthClip, Scissor, Multisample, Lines; }
    [StructLayout(LayoutKind.Sequential)] private struct SamplerDesc { public int Filter, U, V, W; public float Bias; public int Anisotropy, Compare; public Vector4 Border; public float Min, Max; }

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, int flags, int* levels, int count, int sdk, out nint device, out int level, out nint context);
    [DllImport("d3dcompiler_47.dll", CharSet = CharSet.Ansi)]
    private static extern int D3DCompile(byte[] source, nint size, string? name, nint defines, nint include, string entry, string target, int flags, int flags2, out nint code, out nint errors);

    private const int Float4 = 2, Float3 = 6, Float1 = 41, Bgra = 87, Rgba = 28, DepthTexture = 39, DepthView = 40, DepthRead = 41;

    private readonly nint _device, _context;
    private readonly List<nint> _owned = [];
    private readonly nint _solidV, _castV, _skyV, _puffV, _solidP, _groundP, _skyP, _puffP, _solidLayout, _puffLayout, _constants, _shadowTexture, _shadowDepth, _shadowView, _noDepth, _readDepth, _writeDepth, _blend, _raster, _shadowRaster;
    private readonly nint* _samplers;
    private nint _vertices, _indices, _instances, _sprites, _ground, _beyond, _puffs;
    private int _instanceRoom, _spriteRoom;
    // The picture being drawn
    private nint _colour, _colourTarget, _depth, _depthTarget, _flat, _read;
    private int _width, _height, _samples = 4;

    private static void* Method(nint o, int n) => (*(void***)o)[n];
    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);
    private static void Release(ref nint o) { if (o != 0) ((delegate* unmanaged<nint, uint>)Method(o, 2))(o); o = 0; }
    private nint Own(nint o) { _owned.Add(o); return o; }

    /// <summary>Opens the graphics card, or Windows' own software for it when there is none.</summary>
    public Gpu()
    {
        const int bgraSupport = 0x20;
        var hr = D3D11CreateDevice(0, 1, 0, bgraSupport, null, 0, 7, out _device, out var level, out _context);
        if (hr < 0 || level < 0xA000)
        {
            if (hr >= 0) { Release(ref _context); Release(ref _device); }
            Check(D3D11CreateDevice(0, 5, 0, bgraSupport, null, 0, 7, out _device, out _, out _context));
        }
        nint Code(string entry, string target)
        {
            var text = Encoding.ASCII.GetBytes(Shaders);
            if (D3DCompile(text, text.Length, null, 0, 0, entry, target, 1 << 15, 0, out var code, out var errors) < 0)
                throw new InvalidOperationException(errors == 0 ? "The 3D view cannot be prepared." : Marshal.PtrToStringAnsi((nint)Bytes(errors)));
            Release(ref errors);
            return code;
        }
        static void* Bytes(nint blob) => ((delegate* unmanaged<nint, void*>)Method(blob, 3))(blob);
        static nint Length(nint blob) => ((delegate* unmanaged<nint, nint>)Method(blob, 4))(blob);
        nint Made(nint code, int method)
        {
            nint made;
            Check(((delegate* unmanaged<nint, void*, nint, nint, nint*, int>)Method(_device, method))(_device, Bytes(code), Length(code), 0, &made));
            return Own(made);
        }
        nint Pixel(string entry) { var c = Code(entry, "ps_4_0"); var made = Made(c, 15); Release(ref c); return made; }
        nint Layout(nint code, params (int Format, int Slot, int PerInstance)[] parts)
        {
            var names = Enumerable.Range(0, parts.Length).Select(i => Marshal.StringToHGlobalAnsi(((char)('A' + i)).ToString())).ToArray();
            var list = stackalloc Element[parts.Length];
            for (var i = 0; i < parts.Length; i++) list[i] = new() { Name = names[i], Format = parts[i].Format, Slot = parts[i].Slot, Offset = -1, PerInstance = parts[i].PerInstance, Step = parts[i].PerInstance };
            nint made;
            Check(((delegate* unmanaged<nint, Element*, int, void*, nint, nint*, int>)Method(_device, 11))(_device, list, parts.Length, Bytes(code), Length(code), &made));
            foreach (var n in names) Marshal.FreeHGlobal(n);
            return Own(made);
        }
        var solid = Code("Solid", "vs_4_0");
        _solidV = Made(solid, 12);
        _solidLayout = Layout(solid, (Float3, 0, 0), (Float3, 0, 0), (Rgba, 0, 0), (Float4, 1, 1), (Float4, 1, 1), (Float4, 1, 1), (Float4, 1, 1));
        Release(ref solid);
        var cast = Code("Cast", "vs_4_0"); _castV = Made(cast, 12); Release(ref cast);
        var sky = Code("Sky", "vs_4_0"); _skyV = Made(sky, 12); Release(ref sky);
        var puff = Code("Puff", "vs_4_0");
        _puffV = Made(puff, 12);
        _puffLayout = Layout(puff, (Float3, 0, 1), (Float1, 0, 1), (Float4, 0, 1), (Float4, 0, 1));
        Release(ref puff);
        (_solidP, _groundP, _skyP, _puffP) = (Pixel("SolidP"), Pixel("GroundP"), Pixel("SkyP"), Pixel("PuffP"));

        _constants = Own(Buffer(null, sizeof(Constants), 4, true));

        // Shadows
        var s = new TextureDesc { Width = Shadow, Height = Shadow, Mips = 1, Layers = 1, Format = DepthTexture, Samples = 1, Bind = 0x40 | 8 };
        _shadowTexture = Own(Texture(s, null));
        var depth = stackalloc int[6] { DepthView, 3, 0, 0, 0, 0 };
        nint o;
        Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(_device, 10))(_device, _shadowTexture, depth, &o)); _shadowDepth = Own(o);
        var read = stackalloc int[6] { DepthRead, 4, 0, 1, 0, 0 };
        Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(_device, 7))(_device, _shadowTexture, read, &o)); _shadowView = Own(o);

        // States. Depth: tested and written, only tested, neither
        nint Depth(int on, int write)
        {
            var d = stackalloc int[13]; // the stencil part is off
            (d[0], d[1], d[2]) = (on, write, 4);
            for (var i = 5; i < 13; i++) d[i] = i % 4 == 0 ? 8 : 1;
            nint made;
            Check(((delegate* unmanaged<nint, void*, nint*, int>)Method(_device, 21))(_device, d, &made));
            return Own(made);
        }
        (_writeDepth, _readDepth, _noDepth) = (Depth(1, 1), Depth(1, 0), Depth(0, 0));
        var b = stackalloc int[2 + 8 * 8];
        (b[2], b[3], b[4], b[5], b[6], b[7], b[8], b[9]) = (1, 2, 6, 1, 2, 6, 1, 15);
        Check(((delegate* unmanaged<nint, void*, nint*, int>)Method(_device, 20))(_device, b, &o)); _blend = Own(o);
        nint Raster(int bias, float slope)
        {
            var d = new RasterDesc { Fill = 3, Cull = 1, Bias = bias, SlopeBias = slope, DepthClip = 1, Multisample = 1 };
            nint made;
            Check(((delegate* unmanaged<nint, void*, nint*, int>)Method(_device, 22))(_device, &d, &made));
            return Own(made);
        }
        (_raster, _shadowRaster) = (Raster(0, 0), Raster(0, 1.5f));
        nint Sampler(int filter, int edge, int compare)
        {
            var d = new SamplerDesc { Filter = filter, U = edge, V = edge, W = edge, Anisotropy = 8, Compare = compare, Max = float.MaxValue };
            nint made;
            Check(((delegate* unmanaged<nint, void*, nint*, int>)Method(_device, 23))(_device, &d, &made));
            return Own(made);
        }
        _samplers = (nint*)NativeMemory.Alloc(3, (nuint)sizeof(nint));
        (_samplers[0], _samplers[1], _samplers[2]) = (Sampler(0x55, 3, 1), Sampler(0x55, 2, 1), Sampler(0x94, 3, 4));
    }

    private nint Buffer(void* data, int size, int bind, bool dynamic)
    {
        var d = new BufferDesc { Size = size, Usage = dynamic ? 2 : 1, Bind = bind, Cpu = dynamic ? 0x10000 : 0 };
        var from = new Data { At = data };
        nint made;
        Check(((delegate* unmanaged<nint, BufferDesc*, Data*, nint*, int>)Method(_device, 3))(_device, &d, data is null ? null : &from, &made));
        return made;
    }

    private nint Texture(TextureDesc d, Data* data)
    {
        nint made;
        Check(((delegate* unmanaged<nint, TextureDesc*, Data*, nint*, int>)Method(_device, 5))(_device, &d, data, &made));
        return made;
    }

    /// <summary>A picture the shaders can read, with smaller copies for when it is far away.</summary>
    private nint Picture(int width, int height, params byte[][] layers)
    {
        var mips = 1 + BitOperations.Log2((uint)Math.Max(width, height));
        var texture = Texture(new() { Width = width, Height = height, Mips = mips, Layers = layers.Length, Format = Bgra, Samples = 1, Bind = 8 | 32, Misc = 1 }, null);
        for (var i = 0; i < layers.Length; i++)
            fixed (byte* p = layers[i])
                ((delegate* unmanaged<nint, nint, int, void*, void*, int, int, void>)Method(_context, 48))(_context, texture, i * mips, null, p, width * 4, 0);
        nint view;
        Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(_device, 7))(_device, texture, null, &view));
        ((delegate* unmanaged<nint, nint, void>)Method(_context, 54))(_context, view);
        Release(ref texture);
        return view;
    }

    /// <summary>The pictures of smoke, fire and flashes.</summary>
    public void SetPuffs(int size, byte[][] pictures) { Release(ref _puffs); _puffs = Picture(size, size, pictures); }
    /// <summary>The pictures of the table and of the land around it.</summary>
    public void SetGround(int width, int height, byte[] table, int beyondWidth, int beyondHeight, byte[] beyond)
    {
        Release(ref _ground); Release(ref _beyond);
        (_ground, _beyond) = (Picture(width, height, table), Picture(beyondWidth, beyondHeight, beyond));
    }

    /// <summary>The corners and triangles of every model.</summary>
    public void SetModels(Vertex[] vertices, int[] indices)
    {
        Release(ref _vertices); Release(ref _indices);
        fixed (Vertex* v = vertices) _vertices = Buffer(v, vertices.Length * sizeof(Vertex), 1, false);
        fixed (int* i = indices) _indices = Buffer(i, indices.Length * 4, 2, false);
    }

    /// <summary>Makes the pictures that are drawn into, in a new size.</summary>
    private void Resize(int width, int height)
    {
        if (width == _width && height == _height) return;
        Release(ref _colourTarget); Release(ref _colour); Release(ref _depthTarget); Release(ref _depth); Release(ref _flat); Release(ref _read);
        (_width, _height) = (width, height);
        var d = new TextureDesc { Width = width, Height = height, Mips = 1, Layers = 1, Format = Bgra, Samples = _samples, Bind = 32 };
        try { _colour = Texture(d, null); }
        catch (Exception) when (_samples > 1) { _samples = 1; d.Samples = 1; _colour = Texture(d, null); }
        nint o;
        Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(_device, 9))(_device, _colour, null, &o)); _colourTarget = o;
        d.Format = DepthView; d.Bind = 64;
        _depth = Texture(d, null);
        Check(((delegate* unmanaged<nint, nint, void*, nint*, int>)Method(_device, 10))(_device, _depth, null, &o)); _depthTarget = o;
        _flat = Texture(new() { Width = width, Height = height, Mips = 1, Layers = 1, Format = Bgra, Samples = 1, Bind = 32 }, null);
        _read = Texture(new() { Width = width, Height = height, Mips = 1, Layers = 1, Format = Bgra, Samples = 1, Usage = 3, Cpu = 0x20000 }, null);
    }

    private void Fill<T>(ref nint buffer, ref int room, ReadOnlySpan<T> data) where T : unmanaged
    {
        if (data.Length > room)
        {
            Release(ref buffer);
            room = data.Length * 3 / 2 + 64;
            buffer = Buffer(null, room * sizeof(T), 1, true);
        }
        if (data.Length == 0) return;
        Data to;
        Check(((delegate* unmanaged<nint, nint, int, int, int, Data*, int>)Method(_context, 14))(_context, buffer, 0, 4, 0, &to));
        data.CopyTo(new Span<T>(to.At, data.Length));
        ((delegate* unmanaged<nint, nint, int, void>)Method(_context, 15))(_context, buffer, 0);
    }

    /// <summary>Draws one picture as BGRA pixels, the top row first.</summary>
    public void Draw(View view, int width, int height, Mesh ground, IReadOnlyList<(Mesh Mesh, List<Instance> Copies)> models, List<Sprite> sprites, byte* pixels, int stride)
    {
        Resize(width, height);
        var c = _context;
        float aspect = width / (float)height, half = MathF.Tan(view.FieldOfView / 2);
        Vector3 ahead = Vector3.Normalize(view.Look - view.Eye), right = Vector3.Normalize(Vector3.Cross(ahead, Vector3.UnitY)), up = Vector3.Cross(right, ahead);
        // The sun's view of the whole table
        Vector3 middle = new(view.TableWidth / 2, 0, view.TableHeight / 2);
        var reach = MathF.Sqrt(view.TableWidth * view.TableWidth + view.TableHeight * view.TableHeight) + 10;
        var light = Matrix4x4.CreateLookAt(middle + view.Sun * 80, middle, Vector3.UnitY) * Matrix4x4.CreateOrthographic(reach, reach, 1, 180);
        var constants = new Constants
        {
            View = view.Matrix(aspect), Light = light, Sun = new(view.Sun, 0), SunColour = new(view.SunColour, 0), SkyLight = new(view.SkyLight, 0), GroundLight = new(view.GroundLight, 0),
            Fog = new(view.Fog, view.FogTo - view.FogFrom), Zenith = new(view.Zenith, 0), Eye = new(view.Eye, view.FogFrom), Table = new(view.TableWidth, view.TableHeight, 0, 0), Right = new(right, half * aspect), Up = new(up, half)
        };
        Data to;
        Check(((delegate* unmanaged<nint, nint, int, int, int, Data*, int>)Method(c, 14))(c, _constants, 0, 4, 0, &to));
        *(Constants*)to.At = constants;
        ((delegate* unmanaged<nint, nint, int, void>)Method(c, 15))(c, _constants, 0);

        var copies = new List<Instance> { new(Matrix4x4.Identity, Vector3.One) };
        foreach (var m in models) copies.AddRange(m.Copies);
        Fill(ref _instances, ref _instanceRoom, CollectionsMarshal.AsSpan(copies));
        Fill(ref _sprites, ref _spriteRoom, CollectionsMarshal.AsSpan(sprites));

        void Shader(nint vertex, nint pixel)
        {
            ((delegate* unmanaged<nint, nint, void*, int, void>)Method(c, 11))(c, vertex, null, 0);
            ((delegate* unmanaged<nint, nint, void*, int, void>)Method(c, 9))(c, pixel, null, 0);
        }
        void Depth(nint state) => ((delegate* unmanaged<nint, nint, int, void>)Method(c, 36))(c, state, 0);
        void Raster(nint state) => ((delegate* unmanaged<nint, nint, void>)Method(c, 43))(c, state);
        void Port(int w, int h) { var p = new Viewport { Width = w, Height = h, Far = 1 }; ((delegate* unmanaged<nint, int, void*, void>)Method(c, 44))(c, 1, &p); }
        void Target(nint colour, nint depth) => ((delegate* unmanaged<nint, int, nint*, nint, void>)Method(c, 33))(c, colour == 0 ? 0 : 1, &colour, depth);
        void Clear(nint depth) => ((delegate* unmanaged<nint, nint, int, float, byte, void>)Method(c, 53))(c, depth, 1, 1, 0);
        void Read(nint shadows) { var list = stackalloc nint[4] { _ground, _beyond, _puffs, shadows }; ((delegate* unmanaged<nint, int, int, nint*, void>)Method(c, 8))(c, 0, 4, list); }
        void Blend(nint state) => ((delegate* unmanaged<nint, nint, void*, uint, void>)Method(c, 35))(c, state, null, uint.MaxValue);
        void Layout(nint layout, int kind)
        {
            ((delegate* unmanaged<nint, nint, void>)Method(c, 17))(c, layout);
            ((delegate* unmanaged<nint, int, void>)Method(c, 24))(c, kind);
        }
        void Part(Mesh m, int count, int first) { if (count > 0) ((delegate* unmanaged<nint, int, int, int, int, int, void>)Method(c, 20))(c, m.Count, count, m.FirstIndex, m.FirstVertex, first); }
        void Models()
        {
            var first = 1;
            foreach (var m in models) { Part(m.Mesh, m.Copies.Count, first); first += m.Copies.Count; }
        }

        var own = _constants;
        ((delegate* unmanaged<nint, int, int, nint*, void>)Method(c, 7))(c, 0, 1, &own);
        ((delegate* unmanaged<nint, int, int, nint*, void>)Method(c, 16))(c, 0, 1, &own);
        ((delegate* unmanaged<nint, int, int, nint*, void>)Method(c, 10))(c, 0, 3, _samplers);
        var streams = stackalloc nint[2] { _vertices, _instances };
        var strides = stackalloc int[2] { sizeof(Vertex), sizeof(Instance) };
        var offsets = stackalloc int[2] { 0, 0 };
        ((delegate* unmanaged<nint, int, int, nint*, int*, int*, void>)Method(c, 18))(c, 0, 2, streams, strides, offsets);
        ((delegate* unmanaged<nint, nint, int, int, void>)Method(c, 19))(c, _indices, 42, 0);
        Layout(_solidLayout, 4);
        Blend(0);

        // What the sun reaches
        Read(0);
        Target(0, _shadowDepth);
        Clear(_shadowDepth);
        Port(Shadow, Shadow);
        Raster(_shadowRaster);
        Depth(_writeDepth);
        Shader(_castV, 0);
        Part(ground, 1, 0);
        Models();

        // The picture
        Target(_colourTarget, _depthTarget);
        Clear(_depthTarget);
        Port(width, height);
        Raster(_raster);
        Read(_shadowView);
        Depth(_noDepth);
        Layout(0, 4);
        Shader(_skyV, _skyP);
        ((delegate* unmanaged<nint, int, int, void>)Method(c, 13))(c, 3, 0);
        Layout(_solidLayout, 4);
        Depth(_writeDepth);
        Shader(_solidV, _groundP);
        Part(ground, 1, 0);
        Shader(_solidV, _solidP);
        Models();
        if (sprites.Count > 0)
        {
            Layout(_puffLayout, 5);
            streams[0] = _sprites; strides[0] = sizeof(Sprite);
            ((delegate* unmanaged<nint, int, int, nint*, int*, int*, void>)Method(c, 18))(c, 0, 1, streams, strides, offsets);
            Depth(_readDepth);
            Blend(_blend);
            Shader(_puffV, _puffP);
            ((delegate* unmanaged<nint, int, int, int, int, void>)Method(c, 21))(c, 4, sprites.Count, 0, 0);
        }

        // Back to memory
        if (_samples > 1) ((delegate* unmanaged<nint, nint, int, nint, int, int, void>)Method(c, 57))(c, _flat, 0, _colour, 0, Bgra);
        ((delegate* unmanaged<nint, nint, nint, void>)Method(c, 47))(c, _read, _samples > 1 ? _flat : _colour);
        Check(((delegate* unmanaged<nint, nint, int, int, int, Data*, int>)Method(c, 14))(c, _read, 0, 1, 0, &to));
        for (var y = 0; y < height; y++) System.Buffer.MemoryCopy((byte*)to.At + (long)y * to.Row, pixels + (long)y * stride, stride, width * 4);
        ((delegate* unmanaged<nint, nint, int, void>)Method(c, 15))(c, _read, 0);
    }

    /// <summary>Gives everything back.</summary>
    public void Dispose()
    {
        foreach (var o in new[] { _vertices, _indices, _instances, _sprites, _ground, _beyond, _puffs, _colourTarget, _colour, _depthTarget, _depth, _flat, _read }.Concat(_owned)) { var r = o; Release(ref r); }
        _owned.Clear();
        (_vertices, _indices, _instances, _sprites, _ground, _beyond, _puffs, _colourTarget, _colour, _depthTarget, _depth, _flat, _read) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        NativeMemory.Free(_samplers);
        nint context = _context, device = _device;
        Release(ref context); Release(ref device);
    }
}
