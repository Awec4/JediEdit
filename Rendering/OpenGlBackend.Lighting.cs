using System;
using System.Numerics;
using Avalonia.OpenGL;
using JediEdit.Services.Preview;
using static Avalonia.OpenGL.GlConsts;

namespace JediEdit.Rendering;

/// <summary>Rend2 stages under one directional light. A separate program keeps the other passes working on
/// drivers that reject it.</summary>
internal sealed partial class OpenGlBackend
{
    private delegate void DisableAttribute(int index);
    private DisableAttribute _disableAttribute = null!;
    private int _litProgram, _litBuffer;
    private PassUniforms _litUniforms;
    private int _eye, _light, _clockwise, _normalScale, _specularScale, _specularLayout, _wrapMaps;
    private Vector4[] _surfaceData = [];
    private bool _lightingReady;
    private string? _lightingFailure;

    // Matches the model vertex colours, which split the light the same way.
    private const string LightColour = "vec3(0.83, 0.9, 1.0)";

    private void PrepareLighting(in PreviewFrame frame)
    {
        _lightingReady = false;
        if (!frame.Material.IsLit) return;
        if (_litProgram == 0 && _lightingFailure == null)
        {
            try
            {
                CreateLightingProgram();
            }
            catch (InvalidOperationException ex)
            {
                if (_litProgram != 0) gl.DeleteProgram(_litProgram);
                _litProgram = 0;
                _lightingFailure = ex.Message;
            }
        }
        if (_litProgram == 0)
        {
            Warning = $"Rend2 lighting unavailable. Showing unlit materials. {_lightingFailure}";
            return;
        }

        var mesh = frame.Vertices.Span;
        var tangents = frame.Tangents.Span;
        if (_surfaceData.Length != 3 * mesh.Length) _surfaceData = new Vector4[3 * mesh.Length];
        for (int i = 0; i < mesh.Length; i++)
        {
            _surfaceData[3 * i] = Vector4.Transform(mesh[i].Position, frame.ModelTransform);
            _surfaceData[3 * i + 1] = new(Vector3.TransformNormal(mesh[i].Normal, frame.ModelTransform), 0);
            _surfaceData[3 * i + 2] = tangents.IsEmpty ? default : new(Vector3.TransformNormal(
                new(tangents[i].X, tangents[i].Y, tangents[i].Z), frame.ModelTransform), tangents[i].W);
        }
        if (_litBuffer == 0) _litBuffer = gl.GenBuffer();
        gl.BindBuffer(GL_ARRAY_BUFFER, _litBuffer);
        UploadVertices(_surfaceData);
        gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);

        gl.UseProgram(_litProgram);
        _uniform4f(_eye, frame.Eye.X, frame.Eye.Y, frame.Eye.Z, 1);
        _uniform4f(_light, frame.Light.X, frame.Light.Y, frame.Light.Z, 0);
        gl.UseProgram(_program);
        _lightingReady = true;
    }

    private void BindLighting(PreparedLighting lighting, TextureAddress address, int first, bool clockwise)
    {
        gl.BindBuffer(GL_ARRAY_BUFFER, _litBuffer);
        for (int i = 0; i < 3; i++)
        {
            gl.VertexAttribPointer(3 + i, 4, GL_FLOAT, 0, 48, 48 * first + 16 * i);
            gl.EnableVertexAttribArray(3 + i);
        }
        gl.BindBuffer(GL_ARRAY_BUFFER, _buffer);

        bool wrapNormal = false, wrapSpecular = false;
        if (lighting.Normal != null)
        {
            gl.ActiveTexture(GL_TEXTURE0 + 1);
            wrapNormal = BindTexture(lighting.Normal, address);
        }
        if (lighting.Specular != null)
        {
            gl.ActiveTexture(GL_TEXTURE0 + 2);
            wrapSpecular = BindTexture(lighting.Specular, address);
        }
        gl.ActiveTexture(GL_TEXTURE0);
        _uniform4f(_normalScale, lighting.NormalScale.X, lighting.NormalScale.Y, lighting.Normal == null ? 0 : 1, 0);
        var scale = lighting.SpecularScale;
        _uniform4f(_specularScale, scale.X, scale.Y, scale.Z, scale.W);
        gl.Uniform1i(_specularLayout, (int)(lighting.Specular == null ? SpecularLayout.Constant : lighting.Layout));
        _uniform4f(_wrapMaps, wrapNormal ? 1 : 0, wrapSpecular ? 1 : 0, 0, 0);
        gl.Uniform1i(_clockwise, clockwise ? 1 : 0);
    }

    private void UnbindLighting()
    {
        for (int i = 3; i < 6; i++) _disableAttribute(i);
        gl.UseProgram(_program);
    }

    private void CreateLightingProgram()
    {
        var (es, modern) = Dialect;
        string input = modern ? "in" : "attribute";
        string varying = modern ? "out" : "varying";
        string received = modern ? "in" : "varying";
        string sample = modern ? "texture" : "texture2D";
        string pixel = modern ? "pixel" : "gl_FragColor";
        _litProgram = gl.CreateProgram();
        AttachShader(_litProgram, GL_VERTEX_SHADER, $$"""
            {{input}} vec4 position;
            {{input}} vec4 color;
            {{input}} vec2 texCoord;
            {{input}} vec4 worldPosition;
            {{input}} vec4 worldNormal;
            {{input}} vec4 worldTangent;
            {{varying}} vec4 paint;
            {{varying}} vec2 coords;
            {{varying}} vec3 place;
            {{varying}} vec3 facing;
            {{varying}} vec4 along;
            void main() {
                gl_Position = position;
                paint = color;
                coords = texCoord;
                place = worldPosition.xyz;
                facing = worldNormal.xyz;
                along = worldTangent;
            }
            """);
        AttachShader(_litProgram, GL_FRAGMENT_SHADER, $$"""
            {{(es ? "#ifdef GL_FRAGMENT_PRECISION_HIGH\nprecision highp float;\n#endif" : "")}}
            {{received}} vec4 paint;
            {{received}} vec2 coords;
            {{received}} vec3 place;
            {{received}} vec3 facing;
            {{received}} vec4 along;
            uniform sampler2D imageMap, normalMap, specularMap;
            uniform int mode, clockwise, specularLayout;
            uniform int rgbSource, alphaSource, alphaTest;
            uniform vec4 tint, eye, light, normalScale, specularScale, wrapMaps;
            {{(modern ? "out vec4 pixel;" : "")}}

            vec3 linear(vec3 c) {
                return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
            }

            void main() {
                vec4 c = {{sample}}(imageMap, (mode == 2 || mode == 5) ? fract(coords) : coords);
                if (mode >= 4) c.rgb = vec3(1.0);
                c.a *= tint.a;
                if (alphaSource == {{(int)ColourSource.Vertex}}) c.a *= paint.a;
                if (alphaSource == {{(int)ColourSource.InverseVertex}}) c.a *= 1.0 - paint.a;
                if ((alphaTest == {{(int)AlphaTest.GreaterZero}} && c.a <= 0.0) ||
                    (alphaTest == {{(int)AlphaTest.Less128}} && c.a >= 0.5) ||
                    (alphaTest == {{(int)AlphaTest.AtLeast128}} && c.a < 0.5) ||
                    (alphaTest == {{(int)AlphaTest.AtLeast192}} && c.a < 0.75)) discard;
                vec3 lightColour = {{LightColour}} * tint.rgb;
                if (rgbSource == {{(int)ColourSource.Vertex}}) lightColour *= paint.rgb;
                if (rgbSource == {{(int)ColourSource.InverseVertex}}) lightColour *= 1.0 - paint.rgb;

                vec3 N = normalize(facing);
                if (gl_FrontFacing == (clockwise == 1)) N = -N;
                if (normalScale.z > 0.5) {
                    vec3 n = {{sample}}(normalMap, wrapMaps.x > 0.5 ? fract(coords) : coords).rgb - 0.5;
                    n.xy *= normalScale.xy;
                    // Blue is ignored, because the renderer rebuilds it from the other two.
                    n.z = sqrt(clamp(0.25 - n.x * n.x - n.y * n.y, 0.0, 1.0));
                    N = normalize(n.x * along.xyz + n.y * along.w * cross(N, along.xyz) + n.z * N);
                }

                vec4 s = vec4(1.0);
                if (specularLayout != {{(int)SpecularLayout.Constant}})
                    s = {{sample}}(specularMap, wrapMaps.y > 0.5 ? fract(coords) : coords);
                vec3 specular;
                float roughness, occlusion = 1.0;
                if (specularLayout == {{(int)SpecularLayout.SpecularGloss}}) {
                    float total = s.r + s.g + s.b;
                    float ratio = total > 0.0 ? dot(linear(s.rgb), vec3(1.0)) / total : 0.0;
                    specular = s.rgb * ratio * specularScale.rgb;
                    roughness = mix(1.0, 0.01, s.a * (1.0 - specularScale.w));
                } else {
                    // Occlusion, roughness, metalness, specular.
                    if (specularLayout == {{(int)SpecularLayout.RoughnessMetalOcclusion}}) s = vec4(s.b, s.r, s.g, 1.0);
                    if (specularLayout == {{(int)SpecularLayout.MetalOcclusionRoughness}}) s = vec4(s.g, s.a, s.r, 1.0);
                    s *= specularScale.zwxy;
                    specular = mix(vec3(0.08) * s.w, c.rgb, s.z);
                    c.rgb *= 1.0 - s.z;
                    roughness = mix(0.01, 1.0, s.y);
                    occlusion = s.x;
                }

                vec3 L = light.xyz;
                vec3 E = normalize(eye.xyz - place);
                vec3 H = normalize(L + E + vec3(0.00001));
                float NE = abs(dot(N, E)) + 0.00001;
                float NL = clamp(dot(N, L), 0.0, 1.0);
                float NH = clamp(dot(N, H), 0.0, 1.0);
                float EH = clamp(dot(E, H), 0.0, 1.0);
                float fade = pow(1.0 - EH, 5.0);
                vec3 F = clamp(50.0 * specular.g, 0.0, 1.0) * fade + (1.0 - fade) * specular;
                float a2 = roughness * roughness;
                float d = (NH * a2 - NH) * NH + 1.0;
                float V = 0.5 / (NL * (NE * (1.0 - roughness) + roughness) + NE * (NL * (1.0 - roughness) + roughness));
                // Pi cancels between the light scale, the diffuse term and the GGX distribution.
                vec3 response = c.rgb + a2 / (d * d) * F * V;
                {{pixel}} = vec4(lightColour * (0.68 * NL * response + 0.32 * occlusion * c.rgb), c.a);
            }
            """);
        string[] attributes = ["position", "color", "texCoord", "worldPosition", "worldNormal", "worldTangent"];
        for (int i = 0; i < attributes.Length; i++) gl.BindAttribLocationString(_litProgram, i, attributes[i]);
        Check(gl.LinkProgramAndGetError(_litProgram));
        _litUniforms = PassUniforms.Find(gl, _litProgram);
        _eye = gl.GetUniformLocationString(_litProgram, "eye");
        _light = gl.GetUniformLocationString(_litProgram, "light");
        _clockwise = gl.GetUniformLocationString(_litProgram, "clockwise");
        _normalScale = gl.GetUniformLocationString(_litProgram, "normalScale");
        _specularScale = gl.GetUniformLocationString(_litProgram, "specularScale");
        _specularLayout = gl.GetUniformLocationString(_litProgram, "specularLayout");
        _wrapMaps = gl.GetUniformLocationString(_litProgram, "wrapMaps");
        gl.UseProgram(_litProgram);
        gl.Uniform1i(gl.GetUniformLocationString(_litProgram, "imageMap"), 0);
        gl.Uniform1i(gl.GetUniformLocationString(_litProgram, "normalMap"), 1);
        gl.Uniform1i(gl.GetUniformLocationString(_litProgram, "specularMap"), 2);
        gl.UseProgram(_program);
    }

    private void ReleaseLighting()
    {
        if (_litBuffer != 0) gl.DeleteBuffer(_litBuffer);
        if (_litProgram != 0) gl.DeleteProgram(_litProgram);
        _litBuffer = _litProgram = 0;
    }
}
