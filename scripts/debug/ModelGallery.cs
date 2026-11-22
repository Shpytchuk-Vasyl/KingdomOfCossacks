using System.Linq;
using Godot;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Галерея моделей для вибору й перевірки: усі .gltf/.glb з теки сіткою, з назвою й кількістю трикутників.
/// Запуск: godot res://scenes/model_gallery.tscn -- --gallery=res://assets/models/... [--columns=6] [--scale=0.3] [--snap=файл.png]
/// --scale зменшує великі моделі (дерева KayKit Forest — 4–10 м), щоб не злипались у сітці; --filter=Tree_4 — лише файли з цим у назві.
/// </summary>
public partial class ModelGallery : Node3D
{
	private const float Spacing = 3.4f;

	public override void _Ready()
	{
		string folder = CommandLine.Value("--gallery") ?? "res://assets/models/generated";
		int columns = int.TryParse(CommandLine.Value("--columns"), out int c) ? c : 6;
		float scale = float.TryParse(CommandLine.Value("--scale"), System.Globalization.CultureInfo.InvariantCulture, out float s) ? s : 1f;
		Visual.SceneEnvironment.AddTo(this);

		using var dir = DirAccess.Open(folder);
		var files = dir.GetFiles()
			.Select(f => f.Replace(".import", "", System.StringComparison.Ordinal))
			.Where(f => f.EndsWith(".gltf", System.StringComparison.Ordinal) || f.EndsWith(".glb", System.StringComparison.Ordinal))
			.Where(f => f.Contains(CommandLine.Value("--filter") ?? "", System.StringComparison.Ordinal))
			.Distinct()
			.OrderBy(f => f)
			.ToList();

		int rows = (files.Count + columns - 1) / columns;
		for (int i = 0; i < files.Count; i++)
		{
			var scene = GD.Load<PackedScene>($"{folder}/{files[i]}");
			var model = scene.Instantiate<Node3D>();
			var spot = new Vector3((i % columns - (columns - 1) / 2f) * Spacing, 0, (i / columns - (rows - 1) / 2f) * Spacing);
			model.Position = spot;
			model.Scale = Vector3.One * scale;
			AddChild(model);
			AddChild(new Label3D
			{
				Text = $"{System.IO.Path.GetFileNameWithoutExtension(files[i])}\n{Triangles(model)} tris",
				Position = spot + new Vector3(0, -0.2f, Spacing * 0.38f),
				RotationDegrees = new Vector3(-90, 0, 0),
				FontSize = 36,
				OutlineSize = 10,
				PixelSize = 0.005f,
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
			});
		}

		// Під кутом, як камера гри, а не згори.
		var camera = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = Mathf.Max(columns * 0.62f, rows * 1.15f) * Spacing };
		AddChild(camera);
		camera.LookAtFromPosition(new Vector3(0, 9, 14), new Vector3(0, 0.6f, 0), Vector3.Up);
		GD.Print($"[галерея] {folder}: {files.Count} моделей");
	}

	private static int Triangles(Node node)
	{
		int total = node is MeshInstance3D { Mesh: { } mesh } ? mesh.GetFaces().Length / 3 : 0;
		return total + node.GetChildren().Sum(Triangles);
	}
}
