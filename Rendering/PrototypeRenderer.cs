using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.OpenGL;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

internal sealed class PrototypeRenderer
{
    private readonly PrototypeMesh.Vertex[] _mesh = PrototypeMesh.Create();
    private readonly Vector4[] _data;
    private int _program, _buffer, _array;

    public PrototypeRenderer() => _data = new Vector4[_mesh.Length * 2];

    public void Initialize(GlInterface gl, GlVersion version)
    {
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

    public void Draw(GlInterface gl, int framebuffer, int width, int height, OrbitCamera camera)
    {
        var transform = camera.ViewProjection((float)width / height);
        for (int i = 0; i < _mesh.Length; i++)
        {
            _data[2 * i] = Vector4.Transform(_mesh[i].Position, transform);
            _data[2 * i + 1] = new Vector4(_mesh[i].Color, 1);
        }

        gl.BindFramebuffer(GL_FRAMEBUFFER, framebuffer);
        gl.Viewport(0, 0, width, height);
        gl.Enable(GL_DEPTH_TEST);
        gl.Enable(GL_CULL_FACE);
        gl.DepthFunc(GL_LESS);
        gl.DepthMask(1);
        gl.ClearColor(0.045f, 0.065f, 0.105f, 1);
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
        gl.DrawArrays(GL_TRIANGLES, 0, _mesh.Length);
        if (_array != 0) gl.BindVertexArray(0);
        gl.BindBuffer(GL_ARRAY_BUFFER, 0);
        gl.UseProgram(0);
        gl.Disable(GL_DEPTH_TEST);
        gl.Disable(GL_CULL_FACE);
        int error = gl.GetError();
        if (error != GL_NO_ERROR) throw new InvalidOperationException($"OpenGL error 0x{error:X}");
    }

    public void Release(GlInterface gl)
    {
        if (_array != 0) gl.DeleteVertexArray(_array);
        if (_buffer != 0) gl.DeleteBuffer(_buffer);
        if (_program != 0) gl.DeleteProgram(_program);
    }
}
