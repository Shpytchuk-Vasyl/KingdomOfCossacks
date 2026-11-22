using System.Linq;
using Godot;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Показати місця біля будівлі (spots у models.json): двері — синій кружок, робочі місця — помаранчеві з номером і кліпом;
/// стрілка — куди житель дивиться. З сіткою — ще й клітинки 0,1 одиниці моделі (в них задано позиції), осі X червона, Z синя.
/// Для вітрини моделей (--spots, --spots-grid) і налагодження.
/// </summary>
public static class SpotGizmos
{
	private static readonly Color DoorColor = new(0.2f, 0.45f, 1f);
	private static readonly Color WorkColor = new(1f, 0.55f, 0.1f);

	/// <summary>Додати значки до root за маркерами в model (модель уже в дереві сцени).</summary>
	public static void Add(Node3D root, Node3D model, bool grid)
	{
		foreach (var marker in model.FindChildren("*", nameof(Marker3D), recursive: true, owned: false).OfType<Marker3D>())
		{
			string name = marker.Name.ToString();
			bool door = name == ModelLibrary.DoorMarker;
			if (!door && !name.StartsWith(ModelLibrary.WorkMarker, System.StringComparison.Ordinal))
				continue;
			string clip = marker.HasMeta("clip") ? (string)marker.GetMeta("clip") : "";
			root.AddChild(Gizmo(marker.GlobalTransform, door ? DoorColor : WorkColor,
				door ? "двері" : $"{name[ModelLibrary.WorkMarker.Length..]} {clip}"));
		}
		if (grid && model.FindChild(ModelLibrary.SpotsFrame, recursive: true, owned: false) is Node3D frame)
		{
			frame.AddChild(Grid());
			// Підписи осей: з якого боку +X і +Z рамки (вона повертається разом з моделлю, front_yaw).
			foreach (var (text, at) in new[] { ("+X", new Vector3(0.58f, 0.02f, 0)), ("+Z", new Vector3(0, 0.02f, 0.58f)) })
				frame.AddChild(new Label3D { Text = text, Position = at, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FontSize = 32, OutlineSize = 8, PixelSize = 0.002f });
		}
	}

	private static Node3D Gizmo(Transform3D at, Color color, string label)
	{
		var forward = at.Basis.Z with { Y = 0 };
		float yaw = Mathf.Atan2(forward.X, forward.Z);
		var node = new Node3D { Position = at.Origin, Rotation = new Vector3(0, yaw, 0) };
		var material = new StandardMaterial3D { AlbedoColor = color, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, RenderPriority = 5 };
		node.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.09f, Height = 0.02f }, Position = Vector3.Up * 0.03f, MaterialOverride = material });
		node.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.04f, 0.02f, 0.22f) }, Position = new Vector3(0, 0.03f, 0.15f), MaterialOverride = material });
		node.AddChild(new Label3D
		{
			Text = label,
			Position = Vector3.Up * 0.35f,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			NoDepthTest = true,
			FontSize = 32,
			OutlineSize = 8,
			PixelSize = 0.004f,
			Modulate = color.Lightened(0.4f),
		});
		return node;
	}

	/// <summary>Сітка −0,5…0,5 з кроком 0,1 у рамці місць (одиниці моделі від середини основи), трохи над землею.</summary>
	private static MeshInstance3D Grid()
	{
		var mesh = new ImmediateMesh();
		mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
		for (int i = -5; i <= 5; i++)
		{
			float t = i / 10f;
			var color = i == 0 ? new Color(0.9f, 0.1f, 0.1f) : new Color(1, 1, 1, 0.6f);
			mesh.SurfaceSetColor(i == 0 ? new Color(0.1f, 0.2f, 1f) : color);
			mesh.SurfaceAddVertex(new Vector3(t, 0.005f, -0.5f));
			mesh.SurfaceAddVertex(new Vector3(t, 0.005f, 0.5f));
			mesh.SurfaceSetColor(color);
			mesh.SurfaceAddVertex(new Vector3(-0.5f, 0.005f, t));
			mesh.SurfaceAddVertex(new Vector3(0.5f, 0.005f, t));
		}
		mesh.SurfaceEnd();
		return new MeshInstance3D
		{
			Mesh = mesh,
			MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, NoDepthTest = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
	}
}
