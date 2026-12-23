using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.OpenGL;
using JediEdit.Services.Preview;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed class OpenGlBackend(GlInterface gl, GlVersion version) : IGraphicsBackend
{
    private Vector4[] _data = [];
    private int _program, _buffer, _array;
    private int _texture, _mode;
    private TextureImage? _uploaded;

    public int Framebuffer { get; set; }
    public string Name { get; private set; } = "OpenGL";

    public void Initialize()
    {
        string? driver = gl.GetString(GL_VERSION);
        Name = driver is null ? "OpenGL" : driver.StartsWith("OpenGL", StringComparison.OrdinalIgnoreCase)
            ? driver : $"OpenGL {driver}";
        bool es = version.Type == GlProfileType.OpenGLES;
        bool modern = !es && version.Major >= 3;
        string header = es ? "#version 100\nprecision mediump float;\n"
            : modern ? "#version 130\n" : "#version 120\n";
        string input = modern ? "in" : "attribute";
        string varying = modern ? "out" : "varying";
        string output = modern ? "out vec4 pixel;" : "";
        string pixel = modern ? "pixel" : "gl_FragColor";

        _program = gl.CreateProgram();
        void Attach(int type, string body)
        {
            int shader = gl.CreateShader(type);
            try
            {
                Check(gl.CompileShaderAndGetError(shader, header + body));
                gl.AttachShader(_program, shader);
            }
            finally
            {
                gl.DeleteShader(shader);
            }
        }

        Attach(GL_VERTEX_SHADER, $$"""
            {{input}} vec4 position;
            {{input}} vec4 attributeData;
            {{varying}} vec4 data;
            void main() { gl_Position = position; data = attributeData; }
            """);
        Attach(GL_FRAGMENT_SHADER, $$"""
            {{(modern ? "in" : "varying")}} vec4 data;
            uniform sampler2D imageMap;
            uniform int mode;
            {{output}}
            void main() {
                vec2 uv = mode == 2 ? fract(data.xy) : data.xy;
                vec3 rgb = mode == 0 ? data.rgb : {{(modern ? "texture" : "texture2D")}}(imageMap, uv).rgb;
                {{pixel}} = vec4(rgb, 1.0);
            }
            """);
        gl.BindAttribLocationString(_program, 0, "position");
        gl.BindAttribLocationString(_program, 1, "attributeData");
        Check(gl.LinkProgramAndGetError(_program));
        _mode = gl.GetUniformLocationString(_program, "mode");
        gl.UseProgram(_program);
        gl.Uniform1i(gl.GetUniformLocationString(_program, "imageMap"), 0);
        gl.UseProgram(0);
        _texture = gl.GenTexture();
        if (gl.IsGenVertexArraysAvailable && gl.IsBindVertexArrayAvailable && gl.IsDeleteVertexArraysAvailable)
        {
            _array = gl.GenVertexArray();
        }
        _buffer = gl.GenBuffer();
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
        var mesh = frame.Vertices.Span;
        if (_data.Length != 2 * mesh.Length) _data = new Vector4[2 * mesh.Length];
        var transform = frame.ModelTransform * frame.ViewProjection;
        // Convert [0,w] to OpenGL clip depth [-w,w] after projection.
        for (int i = 0; i < mesh.Length; i++)
        {
            _data[2 * i] = Vector4.Transform(mesh[i].Position, transform);
            _data[2 * i].Z = 2 * _data[2 * i].Z - _data[2 * i].W;
            _data[2 * i + 1] = frame.Material.Pass == null
                ? new Vector4(mesh[i].Color, 1) : new Vector4(mesh[i].UV, 0, 1);
        }

        gl.BindFramebuffer(GL_FRAMEBUFFER, Framebuffer);
        gl.Viewport(0, 0, frame.Width, frame.Height);
        if (frame.Material.DepthTest) gl.Enable(GL_DEPTH_TEST);
        else gl.Disable(GL_DEPTH_TEST);
        if (frame.Material.CullBackFaces) gl.Enable(GL_CULL_FACE);
        else gl.Disable(GL_CULL_FACE);
        gl.DepthFunc(GL_LESS);
        gl.DepthMask(1);
        var bg = frame.Background;
        gl.ClearColor(bg.X, bg.Y, bg.Z, bg.W);
        gl.Clear(GL_COLOR_BUFFER_BIT | GL_DEPTH_BUFFER_BIT);
        gl.UseProgram(_program);
        gl.ActiveTexture(GL_TEXTURE0);
        gl.BindTexture(GL_TEXTURE_2D, _texture);
        if (frame.Material.Pass is { } pass) BindPass(pass);
        else gl.Uniform1i(_mode, 0);
        if (_array != 0) gl.BindVertexArray(_array);
        gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);
        var pin = GCHandle.Alloc(_data, GCHandleType.Pinned);
        try
        {
            gl.BufferData(GL_ARRAY_BUFFER, _data.Length * 16, pin.AddrOfPinnedObject(), GL_STATIC_DRAW);
        }
        finally
        {
            pin.Free();
        }

        gl.VertexAttribPointer(0, 4, GL_FLOAT, 0, 32, 0);
        gl.VertexAttribPointer(1, 4, GL_FLOAT, 0, 32, 16);
        gl.EnableVertexAttribArray(0);
        gl.EnableVertexAttribArray(1);
        gl.DrawArrays(GL_TRIANGLES, 0, mesh.Length);
        if (_array != 0) gl.BindVertexArray(0);
        gl.BindBuffer(GL_ARRAY_BUFFER, 0);
        gl.BindTexture(GL_TEXTURE_2D, 0);
        gl.UseProgram(0);
        gl.Disable(GL_DEPTH_TEST);
        gl.Disable(GL_CULL_FACE);
        int error = gl.GetError();
        if (error != GL_NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:X}");
    }

    private void BindPass(PreparedPass pass)
    {
        var image = pass.Image;
        if (!ReferenceEquals(_uploaded, image))
        {
            if (image.Width <= 0 || image.Height <= 0 ||
                checked(image.Width * image.Height * 4) != image.Rgba.Length)
                throw new InvalidOperationException("Invalid preview image dimensions.");
            if (!MemoryMarshal.TryGetArray(image.Rgba, out var bytes)) bytes = image.Rgba.ToArray();
            var pin = GCHandle.Alloc(bytes.Array, GCHandleType.Pinned);
            try
            {
                // S4 displays colour bytes directly in the viewport's encoded output.
                gl.TexImage2D(GL_TEXTURE_2D, 0, GL_RGBA, image.Width, image.Height, 0,
                    GL_RGBA, GL_UNSIGNED_BYTE, pin.AddrOfPinnedObject() + bytes.Offset);
            }
            finally
            {
                pin.Free();
            }
            gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR);
            gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
            _uploaded = image;
        }

        const int repeat = 0x2901;
        bool wrap = pass.Definition.Address == TextureAddress.Repeat;
        // GLES 2 requires clamp-to-edge on non-power-of-two textures.
        bool emulate = wrap && version.Type == GlProfileType.OpenGLES && version.Major < 3 &&
            (!int.IsPow2(image.Width) || !int.IsPow2(image.Height));
        int address = wrap && !emulate ? repeat : GL_CLAMP_TO_EDGE;
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, address);
        gl.TexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, address);
        gl.Uniform1i(_mode, emulate ? 2 : 1);
    }

    public void Dispose()
    {
        if (_texture != 0) gl.DeleteTexture(_texture);
        _texture = 0;
        _uploaded = null;
        if (_array != 0) gl.DeleteVertexArray(_array);
        if (_buffer != 0) gl.DeleteBuffer(_buffer);
        if (_program != 0) gl.DeleteProgram(_program);
        _array = _buffer = _program = 0;
    }
}
