using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.OpenGL;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed class OpenGlBackend(GlInterface gl, GlVersion version) : IGraphicsBackend
{
    private Vector4[] _data = [];
    private int _program, _buffer, _array;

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
            {{input}} vec4 color;
            {{varying}} vec4 tint;
            void main() { gl_Position = position; tint = color; }
            """);
        Attach(GL_FRAGMENT_SHADER, $$"""
            {{(modern ? "in" : "varying")}} vec4 tint;
            {{output}}
            void main() { {{pixel}} = tint; }
            """);
        gl.BindAttribLocationString(_program, 0, "position");
        gl.BindAttribLocationString(_program, 1, "color");
        Check(gl.LinkProgramAndGetError(_program));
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
            _data[2 * i + 1] = new Vector4(mesh[i].Color, 1);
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
        gl.UseProgram(0);
        gl.Disable(GL_DEPTH_TEST);
        gl.Disable(GL_CULL_FACE);
        int error = gl.GetError();
        if (error != GL_NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:X}");
    }

    public void Dispose()
    {
        if (_array != 0) gl.DeleteVertexArray(_array);
        if (_buffer != 0) gl.DeleteBuffer(_buffer);
        if (_program != 0) gl.DeleteProgram(_program);
        _array = _buffer = _program = 0;
    }
}
