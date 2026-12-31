using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.OpenGL;
using JediEdit.Services.Preview;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed partial class OpenGlBackend(GlInterface gl, GlVersion version) : IGraphicsBackend
{
    private Vector4[] _data = [];
    private int _program, _buffer, _array;
    private PassUniforms _uniforms;

    private readonly record struct PassUniforms(int Mode, int Rgb, int Alpha, int Test, int Tint)
    {
        public static PassUniforms Find(GlInterface gl, int program) => new(
            gl.GetUniformLocationString(program, "mode"), gl.GetUniformLocationString(program, "rgbSource"),
            gl.GetUniformLocationString(program, "alphaSource"), gl.GetUniformLocationString(program, "alphaTest"),
            gl.GetUniformLocationString(program, "tint"));
    }

    private readonly Dictionary<TextureImage, int> _textures = new(ReferenceEqualityComparer.Instance);
    private PreparedMaterial? _resident;
    private ReadOnlyMemory<MaterialBatch> _residentBatches;
    private ReadOnlyMemory<PreparedMaterial> _residentLibrary;
    private const int Blend = 0x0BE2;
    private delegate void BlendFunc(int source, int destination);
    private delegate void CullFace(int face);
    private delegate void ColorMask(byte red, byte green, byte blue, byte alpha);
    private delegate void Uniform4f(int location, float x, float y, float z, float w);
    private BlendFunc _blendFunc = null!;
    private CullFace _cullFace = null!;
    private ColorMask _colorMask = null!;
    private Uniform4f _uniform4f = null!;

    private T Function<T>(string name) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(gl.GetProcAddress(name));

    public int Framebuffer { get; set; }
    public string Name { get; private set; } = "OpenGL";

    public void Initialize()
    {
        _blendFunc = Function<BlendFunc>("glBlendFunc");
        _cullFace = Function<CullFace>("glCullFace");
        _colorMask = Function<ColorMask>("glColorMask");
        _uniform4f = Function<Uniform4f>("glUniform4f");
        _disableAttribute = Function<DisableAttribute>("glDisableVertexAttribArray");
        string? driver = gl.GetString(GL_VERSION);
        Name = driver is null ? "OpenGL" : driver.StartsWith("OpenGL", StringComparison.OrdinalIgnoreCase)
            ? driver : $"OpenGL {driver}";
        bool modern = Dialect.Modern;
        string input = modern ? "in" : "attribute";
        string varying = modern ? "out" : "varying";
        string output = modern ? "out vec4 pixel;" : "";
        string sample = modern ? "texture" : "texture2D";
        string pixel = modern ? "pixel" : "gl_FragColor";

        _program = gl.CreateProgram();
        AttachShader(_program, GL_VERTEX_SHADER, $$"""
            {{input}} vec4 position;
            {{input}} vec4 color;
            {{input}} vec2 texCoord;
            {{varying}} vec4 paint;
            {{varying}} vec2 coords;
            void main() { gl_Position = position; paint = color; coords = texCoord; }
            """);
        AttachShader(_program, GL_FRAGMENT_SHADER, $$"""
            {{(modern ? "in" : "varying")}} vec4 paint;
            {{(modern ? "in" : "varying")}} vec2 coords;
            uniform sampler2D imageMap;
            uniform int mode;
            uniform int rgbSource, alphaSource, alphaTest;
            uniform vec4 tint, blur;
            {{output}}
            void main() {
                if (mode == 0) { {{pixel}} = paint; return; }
                if (mode == 3) {
                    // Bilinear filtering combines adjacent Gaussian taps.
                    vec2 d = blur.xy;
                    vec3 sum = {{sample}}(imageMap, coords).rgb * 0.227027;
                    sum += ({{sample}}(imageMap, coords + d * 1.384615).rgb +
                            {{sample}}(imageMap, coords - d * 1.384615).rgb) * 0.316216;
                    sum += ({{sample}}(imageMap, coords + d * 3.230769).rgb +
                            {{sample}}(imageMap, coords - d * 3.230769).rgb) * 0.070270;
                    {{pixel}} = vec4(sum * blur.z, 0.0);
                    return;
                }
                vec2 uv = (mode == 2 || mode == 5) ? fract(coords) : coords;
                vec4 c = {{sample}}(imageMap, uv);
                if (mode >= 4) c.rgb = vec3(1.0);
                c *= tint;
                if (rgbSource == {{(int)ColourSource.Vertex}}) c.rgb *= paint.rgb;
                if (rgbSource == {{(int)ColourSource.InverseVertex}}) c.rgb *= 1.0 - paint.rgb;
                if (alphaSource == {{(int)ColourSource.Vertex}}) c.a *= paint.a;
                if (alphaSource == {{(int)ColourSource.InverseVertex}}) c.a *= 1.0 - paint.a;
                if ((alphaTest == {{(int)AlphaTest.GreaterZero}} && c.a <= 0.0) ||
                    (alphaTest == {{(int)AlphaTest.Less128}} && c.a >= 0.5) ||
                    (alphaTest == {{(int)AlphaTest.AtLeast128}} && c.a < 0.5) ||
                    (alphaTest == {{(int)AlphaTest.AtLeast192}} && c.a < 0.75)) discard;
                {{pixel}} = c;
            }
            """);
        gl.BindAttribLocationString(_program, 0, "position");
        gl.BindAttribLocationString(_program, 1, "color");
        gl.BindAttribLocationString(_program, 2, "texCoord");
        Check(gl.LinkProgramAndGetError(_program));
        _uniforms = PassUniforms.Find(gl, _program);
        _blur = gl.GetUniformLocationString(_program, "blur");
        gl.UseProgram(_program);
        gl.Uniform1i(gl.GetUniformLocationString(_program, "imageMap"), 0);
        gl.UseProgram(0);
        if (gl.IsGenVertexArraysAvailable && gl.IsBindVertexArrayAvailable && gl.IsDeleteVertexArraysAvailable)
        {
            _array = gl.GenVertexArray();
        }
        _buffer = gl.GenBuffer();
    }

    private (bool Es, bool Modern) Dialect
    {
        get
        {
            bool es = version.Type == GlProfileType.OpenGLES;
            return (es, !es && version.Major >= 3);
        }
    }

    private void AttachShader(int program, int type, string body)
    {
        var (es, modern) = Dialect;
        string header = es ? "#version 100\nprecision mediump float;\n"
            : modern ? "#version 130\n" : "#version 120\n";
        int shader = gl.CreateShader(type);
        try
        {
            Check(gl.CompileShaderAndGetError(shader, header + body));
            gl.AttachShader(program, shader);
        }
        finally
        {
            gl.DeleteShader(shader);
        }
    }

    private static void Check(string? error)
    {
        if (!string.IsNullOrEmpty(error))
        {
            throw new InvalidOperationException(error);
        }
    }

    public void Draw(in PreviewFrame frame)
    {
        Warning = null;
        var mesh = frame.Vertices.Span;
        // Effects change their size with every frame, so keep the largest buffer.
        if (_data.Length < 3 * mesh.Length) _data = new Vector4[3 * mesh.Length];
        var transform = frame.ModelTransform * frame.ViewProjection;
        // Convert [0,w] to OpenGL clip depth [-w,w] after projection.
        for (int i = 0; i < mesh.Length; i++)
        {
            _data[3 * i] = Vector4.Transform(mesh[i].Position, transform);
            _data[3 * i].Z = 2 * _data[3 * i].Z - _data[3 * i].W;
            _data[3 * i + 1] = new Vector4(mesh[i].Color, mesh[i].Alpha);
            _data[3 * i + 2] = new Vector4(mesh[i].UV, 0, 1);
        }

        gl.BindFramebuffer(GL_FRAMEBUFFER, Framebuffer);
        gl.Viewport(0, 0, frame.Width, frame.Height);
        gl.Enable(GL_DEPTH_TEST);
        gl.Disable(Blend);
        SetFaces(frame.Material.Faces);
        gl.DepthFunc(GL_LESS);
        gl.DepthMask(1);
        if (_drawing.Picmip != frame.Drawing.Picmip)
        {
            foreach (var texture in _textures.Values) gl.DeleteTexture(texture);
            _textures.Clear();
        }
        _drawing = frame.Drawing;
        var bg = frame.Background;
        gl.ClearColor(bg.X, bg.Y, bg.Z, bg.W);
        gl.Clear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        gl.UseProgram(_program);
        gl.ActiveTexture(GL_TEXTURE0);
        if (_array != 0) gl.BindVertexArray(_array);
        gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);
        gl.VertexAttribPointer(0, 4, GL_FLOAT, 0, 48, 0);
        gl.VertexAttribPointer(1, 4, GL_FLOAT, 0, 48, 16);
        gl.VertexAttribPointer(2, 2, GL_FLOAT, 0, 48, 32);
        gl.EnableVertexAttribArray(0);
        gl.EnableVertexAttribArray(1);
        gl.EnableVertexAttribArray(2);
        RetainTextures(frame.Material);
        PrepareLighting(frame);
        if (frame.Material.Surface != null || !frame.Material.Batches.IsEmpty)
        {
            if (_drawing.Glow == GlowDisplay.Mask) DrawMaterials(frame, true);
            else if (DrawMaterials(frame, false) && _drawing.Glow != GlowDisplay.Off) DrawGlow(frame);
            // Keep destination alpha available for blending, then present an opaque Avalonia surface.
            _colorMask(0, 0, 0, 1);
            gl.Clear(GL_COLOR_BUFFER_BIT);
            _colorMask(1, 1, 1, 1);
        }
        else
        {
            UploadVertices(_data, 0, 3 * mesh.Length);
            gl.Uniform1i(_uniforms.Mode, 0);
            gl.DrawArrays(GL_TRIANGLES, 0, mesh.Length);
        }
        gl.DepthMask(1);
        gl.DepthFunc(GL_LESS);
        gl.Disable(Blend);
        _cullFace(GL_BACK);
        if (_array != 0) gl.BindVertexArray(0);
        gl.BindBuffer(GL_ARRAY_BUFFER, 0);
        gl.BindTexture(GL_TEXTURE_2D, 0);
        gl.UseProgram(0);
        gl.Disable(GL_DEPTH_TEST);
        gl.Disable(GL_CULL_FACE);
        int error = gl.GetError();
        if (error != GL_NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:X}");
    }

    private void SetFaces(VisibleFaces faces, bool clockwise = false)
    {
        if (faces == VisibleFaces.Both) gl.Disable(GL_CULL_FACE);
        else
        {
            gl.Enable(GL_CULL_FACE);
            const int front = 0x0404;
            _cullFace((faces == VisibleFaces.Front) != clockwise ? GL_BACK : front);
        }
    }

    private bool DrawMaterials(in PreviewFrame frame, bool glowMask)
    {
        if (frame.Material.Surface is { } surface)
        {
            DrawPasses(frame, surface, glowMask, 0, frame.Vertices.Length, false, frame.SampleTime);
            return surface.HasGlow;
        }
        bool glow = false;
        foreach (var batch in frame.Material.Batches.Span)
        {
            // MD3 and Ghoul2 triangles wind clockwise, unlike the generated preview shapes.
            SetFaces(batch.Material.Faces, clockwise: true);
            DrawPasses(frame, batch.Material, glowMask, batch.First, batch.Count, true, frame.SampleTime - batch.Start);
            glow |= batch.Material.HasGlow;
        }
        return glow;
    }

    private PreviewDrawing _drawing;

    private void DrawPasses(in PreviewFrame frame, PreparedMaterial surface, bool glowMask, int first, int count,
        bool clockwise, TimeSpan time)
    {
        var mesh = frame.Vertices.Span.Slice(first, count);
        bool uploadedBase = false;
        foreach (var pass in surface.Passes.Span)
        {
            var sample = pass.Sample(time);
            if (!sample.Modifiers.IsEmpty || !uploadedBase)
            {
                // Each pass starts from the same authored UVs, including after a seek.
                for (int i = 0; i < mesh.Length; i++)
                    _data[3 * (first + i) + 2] = new Vector4(sample.Transform(mesh[i].UV, mesh[i].Position), 0, 1);
                UploadVertices(_data, 3 * first, 3 * count);
                uploadedBase = sample.Modifiers.IsEmpty;
            }
            // Non-emitting layers still occlude. A multiply layer attenuates the existing mask.
            if (glowMask && !pass.EmitsGlow(sample.Image) && pass.Definition.Blend != BlendMode.Filter)
                sample = sample with { Tint = new Vector4(0, 0, 0, sample.Tint.W) };
            if (!glowMask && _drawing.Compensate && _drawing.Glow != GlowDisplay.Off && pass.EmitsGlow(sample.Image))
                sample = sample with { Tint = sample.Tint * new Vector4(.6f, .6f, .6f, 1) };
            var lighting = _lightingReady ? pass.Lighting : null;
            if (lighting != null) gl.UseProgram(_litProgram);
            BindPass(_drawing.Inspect(pass.Definition), sample, lighting != null ? _litUniforms : _uniforms);
            if (lighting != null) BindLighting(lighting, pass.Definition.Address, first, clockwise);
            gl.DrawArrays(GL_TRIANGLES, 0, mesh.Length);
            if (lighting != null) UnbindLighting();
        }
    }

    private void UploadVertices(Vector4[] vertices, int start = 0, int? count = null)
    {
        var pin = GCHandle.Alloc(vertices, GCHandleType.Pinned);
        try
        {
            const int streamDraw = 0x88E0;
            gl.BufferData(GL_ARRAY_BUFFER, (count ?? vertices.Length) * 16, pin.AddrOfPinnedObject() + start * 16, streamDraw);
        }
        finally
        {
            pin.Free();
        }
    }

    private void RetainTextures(PreviewMaterial material)
    {
        if (ReferenceEquals(material.Surface, _resident) && material.Library.Equals(_residentLibrary) &&
            (!material.Library.IsEmpty || material.Batches.Equals(_residentBatches))) return;
        var keep = new HashSet<TextureImage>(ReferenceEqualityComparer.Instance);
        void Retain(PreparedMaterial surface)
        {
            foreach (var pass in surface.Passes.Span)
            {
                keep.Add(pass.Image);
                foreach (var frame in pass.Frames.Span) keep.Add(frame);
                if (pass.Lighting?.Normal is { } normal) keep.Add(normal);
                if (pass.Lighting?.Specular is { } specular) keep.Add(specular);
            }
        }
        if (material.Surface != null) Retain(material.Surface);
        foreach (var batch in material.Batches.Span) Retain(batch.Material);
        foreach (var other in material.Library.Span) Retain(other);
        foreach (var image in _textures.Keys.Where(image => !keep.Contains(image)).ToArray())
        {
            gl.DeleteTexture(_textures[image]);
            _textures.Remove(image);
        }
        _resident = material.Surface;
        _residentBatches = material.Batches;
        _residentLibrary = material.Library;
    }

    private static int Factor(BlendFactor factor) => factor switch
    {
        BlendFactor.Zero => 0,
        BlendFactor.One => 1,
        BlendFactor.SourceColour => 0x0300,
        BlendFactor.InverseSourceColour => 0x0301,
        BlendFactor.SourceAlpha => 0x0302,
        BlendFactor.InverseSourceAlpha => 0x0303,
        BlendFactor.DestinationAlpha => 0x0304,
        BlendFactor.InverseDestinationAlpha => 0x0305,
        BlendFactor.DestinationColour => 0x0306,
        BlendFactor.InverseDestinationColour => 0x0307,
        BlendFactor.SourceAlphaSaturate => 0x0308,
        _ => throw new ArgumentOutOfRangeException(nameof(factor))
    };

    private void BindPass(MaterialPass state, PassSample sample, PassUniforms uniforms)
    {
        if (state.Blend == BlendMode.Opaque) gl.Disable(Blend);
        else
        {
            gl.Enable(Blend);
            _blendFunc(Factor(state.Blend.Source), Factor(state.Blend.Destination));
        }
        const int equal = 0x0202, lessOrEqual = 0x0203;
        if (state.Depth == DepthComparison.Disabled) gl.Disable(GL_DEPTH_TEST);
        else gl.Enable(GL_DEPTH_TEST);
        gl.DepthFunc(state.Depth == DepthComparison.Equal ? equal : lessOrEqual);
        gl.DepthMask(state.WriteDepth ? 1 : 0);
        gl.Uniform1i(uniforms.Rgb, (int)state.Rgb);
        gl.Uniform1i(uniforms.Alpha, (int)state.Alpha);
        gl.Uniform1i(uniforms.Test, (int)state.AlphaTest);
        _uniform4f(uniforms.Tint, sample.Tint.X, sample.Tint.Y, sample.Tint.Z, sample.Tint.W);
        int mode = BindTexture(sample.Image, state.Address) ? 2 : 1;
        gl.Uniform1i(uniforms.Mode, _drawing.White ? mode + 3 : mode);
    }

    /// <summary>Returns true when the shader has to wrap the coordinates itself.</summary>
    private bool BindTexture(TextureImage image, TextureAddress mode)
    {
        if (_textures.TryGetValue(image, out int texture))
            gl.BindTexture(GL_TEXTURE_2D, texture);
        else
        {
            texture = gl.GenTexture();
            _textures.Add(image, texture);
            gl.BindTexture(GL_TEXTURE_2D, texture);
            if (image.Width <= 0 || image.Height <= 0 ||
                checked(image.Width * image.Height * 4) != image.Rgba.Length)
                throw new InvalidOperationException("Invalid preview image dimensions.");
            var reduced = PreviewDrawing.Reduce(image, _drawing.Picmip);
            if (!MemoryMarshal.TryGetArray(reduced.Rgba, out var bytes)) bytes = reduced.Rgba.ToArray();
            var pin = GCHandle.Alloc(bytes.Array, GCHandleType.Pinned);
            try
            {
                gl.TexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, reduced.Width, reduced.Height, 0,
                    GL_RGBA, GL_UNSIGNED_BYTE, pin.AddrOfPinnedObject() + bytes.Offset);
            }
            finally
            {
                pin.Free();
            }
        }

        const int nearest = 0x2600;
        int filter = _drawing.Nearest ? nearest : GL_LINEAR;
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, filter);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, filter);
        const int repeat = 0x2901;
        bool wrap = mode == TextureAddress.Repeat;
        // GLES 2 requires clamp-to-edge on non-power-of-two textures.
        bool emulate = wrap && version.Type == GlProfileType.OpenGLES && version.Major < 3 &&
            (!int.IsPow2(Math.Max(1, image.Width >> _drawing.Picmip)) ||
             !int.IsPow2(Math.Max(1, image.Height >> _drawing.Picmip)));
        int address = wrap && !emulate ? repeat : GL_CLAMP_TO_EDGE;
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, address);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, address);
        return emulate;
    }

    public void Dispose()
    {
        ReleaseGlow();
        ReleaseLighting();
        foreach (int texture in _textures.Values) gl.DeleteTexture(texture);
        _textures.Clear();
        _resident = null;
        _residentBatches = default;
        _residentLibrary = default;
        if (_array != 0) gl.DeleteVertexArray(_array);
        if (_buffer != 0) gl.DeleteBuffer(_buffer);
        if (_program != 0) gl.DeleteProgram(_program);
        _array = _buffer = _program = 0;
    }
}
