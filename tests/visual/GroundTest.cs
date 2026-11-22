using System.Linq;
using GdUnit4;
using Godot;
using KingdomOfCossacks.Visual;
using static GdUnit4.Assertions;

namespace KingdomOfCossacks.Tests;

/// <summary>
/// Шейдер землі (shaders/ground.gdshader) опускає дно лише у вершини, всі сусіди якої у воді, а сусідів шукає за
/// кроком <see cref="Nature.VertexStep"/>. Крок мусить падати саме на вершини площини: інакше між сухою й мокрою
/// вершиною знову з'явиться схил без води над ним — сіра смуга дна за берегом.
/// </summary>
[TestSuite]
[RequireGodotRuntime]
public class GroundTest
{
	[TestCase]
	public void VertexStepLandsOnNeighbourVertices()
	{
		var plane = new PlaneMesh { Size = new Vector2(12f, 8f), SubdivideWidth = 5, SubdivideDepth = 7 };
		var step = Nature.VertexStep(plane);
		var vertices = plane.GetMeshArrays()[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		float[] xs = vertices.Select(v => v.X).Distinct().Order().ToArray();
		float[] zs = vertices.Select(v => v.Z).Distinct().Order().ToArray();

		AssertThat(xs.Length).IsEqual(plane.SubdivideWidth + 2);
		AssertThat(zs.Length).IsEqual(plane.SubdivideDepth + 2);
		for (int i = 1; i < xs.Length; i++)
			AssertThat(xs[i] - xs[i - 1]).IsEqualApprox(step.X, 1e-4f);
		for (int i = 1; i < zs.Length; i++)
			AssertThat(zs[i] - zs[i - 1]).IsEqualApprox(step.Y, 1e-4f);
	}
}
