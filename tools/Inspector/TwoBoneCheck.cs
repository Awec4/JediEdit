using System.Numerics;
using JediEdit.Services.Preview;

internal static class TwoBoneCheck
{
    internal static string Measure(string model, string animation, string timing)
    {
        var mesh = GlmReader.ReadLod(Read(model), 0, strict: true);
        var rig = GlaReader.Read(Read(animation));
        var clips = AnimationClip.Parse(System.Text.Encoding.UTF8.GetString(Read(timing)), rig.FrameCount);
        if (mesh.BoneCount != 2 || rig.Bones.Length != 2 || rig.Bones[1].Parent != 0 ||
            rig.FrameCount != 2 || mesh.Surfaces.Length != 1 || mesh.Surfaces[0].Vertices.Length != 3 ||
            mesh.Surfaces[0].Indices.Distinct().Count() != 3 || mesh.Surfaces[0].Indices.Length != 3 ||
            clips.Length != 1 || clips[0] != new AnimationClip("TEST_TURN", 0, 2, -1, 20))
            throw new InvalidDataException("Expected two bones, one triangle and two TEST_TURN frames at 20 Hz.");

        if (mesh.GlaPath != "models/players/twobone/twobone.gla" ||
            rig.Bones[0].Name != "model_root" || rig.Bones[1].Name != "hand")
            throw new InvalidDataException("Unexpected skeleton reference or joint order.");

        Vector3[] bind = [Vector3.Zero, new(2, 0, 0), new(1, 0, 1)];
        Vector3[] posed = [Vector3.Zero, new(1, 1, 0), new(1, 0, 1)];
        var matrices = new Matrix4x4[2];
        var pose = new SkeletalPose(rig);
        var surface = mesh.Surfaces[0];
        // Exporters may change vertex order. Establish correspondence once at bind time.
        var indices = bind.Select(expected => Array.FindIndex(surface.Vertices.ToArray(),
            v => Vector3.Distance(expected, v.Position) < .001f)).ToArray();
        if (indices.Contains(-1)) throw new InvalidDataException("Unexpected bind positions or axis conversion.");
        for (int i = 0; i < indices.Length; i++)
        {
            // The point on the rotation axis can pass both poses even with the wrong joint.
            var weights = surface.Weights[indices[i]];
            if (weights.Length != 1 || weights[0].BoneIndex != (i == 0 ? 0 : 1) || weights[0].Weight != 1)
                throw new InvalidDataException($"Unexpected joint or weight on vertex {i}.");
        }
        var report = new List<string>();
        for (int frame = 0; frame < 2; frame++)
        {
            pose.Evaluate(new(frame, frame, 0), matrices);
            for (int i = 0; i < 3; i++)
            {
                var actual = SkeletalPose.Skin(surface, indices[i], matrices).Position;
                var expected = frame == 0 ? bind[i] : posed[i];
                if (!(Vector3.Distance(actual, expected) < .001f))
                    throw new InvalidDataException($"Frame {frame}, vertex {i} expected {expected}, measured {actual}.");
                report.Add($"{frame * 1000 / clips[0].Fps} ms / vertex {i} / {actual}");
            }
        }
        return string.Join(Environment.NewLine, report);
    }

    private static byte[] Read(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length > 1024 * 1024) throw new InvalidDataException("Fixture exceeds 1 MiB.");
        byte[] data = new byte[input.Length];
        input.ReadExactly(data);
        return data;
    }
}
