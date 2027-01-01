using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using JediEdit.Models.Preview;

namespace JediEdit.Services.Preview;

internal sealed record ClipComparison(GlaAnimation Rig, AnimationClip Clip)
{
    public override string ToString() =>
        $"{Clip.Name} / start {Clip.Start}, {Clip.Count} frames, {Clip.Fps} fps, {Clip.Count / Math.Abs(Clip.Fps):G4}s, loop {Clip.LoopFrames}";

    private Md3Sample At(double time)
    {
        double frame = Clip.Start + (Clip.Fps < 0 ? 1 - time : time) * (Clip.Count - 1);
        return new((int)frame, (int)Math.Ceiling(frame), (float)(frame % 1));
    }

    internal string Compare(ClipComparison other)
    {
        var left = Rig.Bones;
        var right = other.Rig.Bones;
        var indices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < right.Length; i++)
            if (!indices.TryAdd(right[i].Name, i)) return "Ambiguous joint name " + right[i].Name;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var mapping = new int[left.Length];
        var errors = new List<string>();
        for (int i = 0; i < left.Length; i++)
        {
            if (!seen.Add(left[i].Name)) return "Ambiguous joint name " + left[i].Name;
            if (!indices.Remove(left[i].Name, out int j))
            {
                errors.Add("Missing " + left[i].Name);
                continue;
            }
            mapping[i] = j;
            string? a = left[i].Parent < 0 ? null : left[left[i].Parent].Name;
            string? b = right[j].Parent < 0 ? null : right[right[j].Parent].Name;
            if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) errors.Add("Reparented " + left[i].Name);
        }
        errors.AddRange(indices.Keys.Select(name => "Added " + name));
        if (errors.Count > 0) return string.Join(", ", errors);

        var first = new SkeletalPose(Rig);
        var second = new SkeletalPose(other.Rig);
        var x = new Matrix4x4[left.Length];
        var y = new Matrix4x4[right.Length];
        int steps = Math.Clamp(Math.Max(Clip.Count, other.Clip.Count) - 1, 1, 256);
        float largest = -1;
        string result = "";
        for (int k = 0; k <= steps; k++)
        {
            var a = At((double)k / steps);
            var b = other.At((double)k / steps);
            first.Evaluate(a, x);
            second.Evaluate(b, y);
            for (int i = 0; i < left.Length; i++)
            {
                int j = mapping[i];
                float distance = Vector3.Distance(Vector3.Transform(left[i].BindPose.Translation, x[i]),
                    Vector3.Transform(right[j].BindPose.Translation, y[j]));
                if (distance <= largest) continue;
                largest = distance;
                result = $"Peak sampled distance {distance:G5} at {left[i].Name}, frames {a.First + a.Fraction:G6} / {b.First + b.Fraction:G6}";
            }
        }
        return result;
    }
}
