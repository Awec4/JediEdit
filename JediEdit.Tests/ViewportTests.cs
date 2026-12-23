using System.Numerics;
using JediEdit.Rendering;

namespace JediEdit.Tests;

public sealed class ViewportTests
{
    private static Vector3 Project(OrbitCamera camera, Vector3 point, float aspect = 1)
    {
        var clip = Vector4.Transform(point, camera.ViewProjection(aspect));
        Assert.True(clip.W > 0);
        return new Vector3(clip.X, clip.Y, clip.Z) / clip.W;
    }

    [Fact]
    public void ResetRestoresViewAfterExtremeInput()
    {
        var camera = new OrbitCamera();
        var initial = camera.ViewProjection(1);
        camera.Orbit(80, 10000);
        Assert.NotEqual(initial, camera.ViewProjection(1));
        Assert.InRange(Project(camera, Vector3.Zero).Z, -1, 1);
        camera.Zoom(10000);
        Assert.InRange(camera.Distance, 1, 2);
        camera.Zoom(-10000);
        Assert.InRange(camera.Distance, 20, 50);
        camera.Pan(33, 27, 0);
        camera.Reset();
        Assert.Equal(initial, camera.ViewProjection(1));
    }

    [Theory]
    [InlineData(0, 400)]
    [InlineData(3, 800)]
    public void PanTracksLogicalPixelsAtDifferentZoomLevels(int zoom, int height)
    {
        var camera = new OrbitCamera();
        camera.Orbit(90, -50);
        camera.Zoom(zoom);
        camera.Pan(25, 50, height);
        var projected = Project(camera, Vector3.Zero, 2);
        Assert.Equal(25f, projected.X * height, 2);
        Assert.Equal(-50f, projected.Y * height / 2, 2);
    }

    [Fact]
    public void DefaultMeshFitsAndResizePreservesProportions()
    {
        var camera = new OrbitCamera();
        foreach (var vertex in PrototypeMesh.Create())
        {
            var square = Project(camera, vertex.Position);
            var wide = Project(camera, vertex.Position, 2);
            Assert.InRange(square.X, -1, 1);
            Assert.InRange(square.Y, -1, 1);
            Assert.InRange(square.Z, -1, 1);
            Assert.Equal(square.X, wide.X * 2, 5);
            Assert.Equal(square.Y, wide.Y, 5);
        }
        Assert.True(Project(camera, Vector3.UnitZ).Z < Project(camera, -Vector3.UnitZ).Z);
    }

    [Fact]
    public void EachSolidHasOutwardWindingAndNondegenerateFaces()
    {
        var mesh = PrototypeMesh.Create();
        int start = 0;
        foreach (int sides in new[] { 6, 5, 5, 24 })
        {
            int count = sides * 12;
            var center = mesh.Skip(start).Take(count).Aggregate(Vector3.Zero, (v, p) => v + p.Position) / count;
            for (int i = start; i < start + count; i += 3)
            {
                var a = mesh[i].Position;
                var normal = Vector3.Cross(mesh[i + 1].Position - a, mesh[i + 2].Position - a);
                Assert.True(Vector3.Dot(normal, a - center) > 0);
            }
            start += count;
        }
        Assert.Equal(mesh.Length, start);
    }
}
