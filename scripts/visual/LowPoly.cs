using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Прості low-poly деталі (коробки, циліндри, конуси, піраміди, кулі) з кешованими матеріалами — з них складаються
/// моделі з коду: частокіл, брама, вал і жителі, коли файлу моделі немає.
/// </summary>
public static class LowPoly
{
	public static readonly Color Whitewash = new(0.93f, 0.91f, 0.84f);
	public static readonly Color Thatch = new(0.78f, 0.62f, 0.32f);
	public static readonly Color Wood = new(0.55f, 0.37f, 0.2f);
	public static readonly Color DarkWood = new(0.33f, 0.22f, 0.12f);
	public static readonly Color Red = new(0.78f, 0.15f, 0.12f);
	public static readonly Color Iron = new(0.2f, 0.2f, 0.22f);
	public static readonly Color Skin = new(0.92f, 0.76f, 0.62f);

	private static readonly Dictionary<Color, StandardMaterial3D> Materials = new();

	public static StandardMaterial3D Material(Color color)
	{
		if (!Materials.TryGetValue(color, out var material))
		{
			material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f };
			Materials[color] = material;
		}
		return material;
	}

	public static MeshInstance3D Box(Node3D parent, Vector3 size, Vector3 position, Color color, float yawDegrees = 0f) =>
		Add(parent, new BoxMesh { Size = size }, position, color, new Vector3(0, yawDegrees, 0));

	public static MeshInstance3D Cylinder(Node3D parent, float topRadius, float bottomRadius, float height, Vector3 position,
		Color color, int segments = 8, Vector3? rotationDegrees = null) =>
		Add(parent, new CylinderMesh
		{
			TopRadius = topRadius,
			BottomRadius = bottomRadius,
			Height = height,
			RadialSegments = segments,
			Rings = 1,
		}, position, color, rotationDegrees ?? Vector3.Zero);

	/// <summary>Конус; position — центр основи.</summary>
	public static MeshInstance3D Cone(Node3D parent, float radius, float height, Vector3 position, Color color, int segments = 8) =>
		Cylinder(parent, 0f, radius, height, position + Vector3.Up * height / 2f, color, segments);

	/// <summary>Чотирисхилий дах-піраміда; position — центр основи.</summary>
	public static MeshInstance3D Pyramid(Node3D parent, float halfWidth, float height, Vector3 position, Color color) =>
		Cylinder(parent, 0f, halfWidth * 1.41f, height, position + Vector3.Up * height / 2f, color, 4, new Vector3(0, 45, 0));

	public static MeshInstance3D Sphere(Node3D parent, float radius, Vector3 position, Color color) =>
		Add(parent, new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 8, Rings = 4 }, position, color, Vector3.Zero);

	/// <summary>Голова з убором для жителів (запасна фігура без моделі): hat — "straw" (бриль), "scarf" (хустка) або null.</summary>
	public static void Head(Node3D parent, float y, string? hat)
	{
		if (hat == "scarf")
		{
			Sphere(parent, 0.21f, new Vector3(0, y, 0), Skin);
			Sphere(parent, 0.23f, new Vector3(0, y + 0.04f, -0.03f), Red);
			return;
		}

		Sphere(parent, 0.2f, new Vector3(0, y, 0), Skin);
		if (hat == "straw")
		{
			Cylinder(parent, 0.34f, 0.34f, 0.03f, new Vector3(0, y + 0.14f, 0), Thatch, 10);
			Cylinder(parent, 0.15f, 0.18f, 0.14f, new Vector3(0, y + 0.22f, 0), Thatch);
		}
	}

	private static MeshInstance3D Add(Node3D parent, Mesh mesh, Vector3 position, Color color, Vector3 rotationDegrees)
	{
		var instance = new MeshInstance3D
		{
			Mesh = mesh,
			Position = position,
			RotationDegrees = rotationDegrees,
			MaterialOverride = Material(color),
		};
		parent.AddChild(instance);
		return instance;
	}
}
