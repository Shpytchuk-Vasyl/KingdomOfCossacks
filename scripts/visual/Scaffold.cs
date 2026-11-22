using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Дерев'яне риштування навколо будівлі, що зводиться або покращується. Колоди й дошки — у сцені
/// scenes/buildings/scaffold.tscn, складені в коробці 1 × 1 × 1 (низ на землі, центр посередині);
/// тут коробка розтягується під розмір будівлі, а під кінець будівництва риштування тане.
/// </summary>
public partial class Scaffold : Node3D
{
	public const string ScenePath = "res://scenes/buildings/scaffold.tscn";

	/// <summary>На скільки риштування виступає за будівлю з кожного боку, м.</summary>
	[Export] public float Margin { get; set; } = 0.12f;

	/// <summary>На скільки стояки вищі за будівлю, м.</summary>
	[Export] public float Overhead { get; set; } = 0.1f;

	/// <summary>З якого прогресу (0–1) риштування починає зникати; на 1 — зникло зовсім.</summary>
	[Export(PropertyHint.Range, "0,1,0.01")] public float FadeFrom { get; set; } = 0.85f;

	private List<GeometryInstance3D> _parts = new();

	public static Scaffold Create() => GD.Load<PackedScene>(ScenePath).Instantiate<Scaffold>();

	public override void _Ready() =>
		_parts = FindChildren("*", nameof(GeometryInstance3D), recursive: true, owned: false).OfType<GeometryInstance3D>().ToList();

	/// <summary>Обгорнути будівлю розміром size (ширина X, висота Y, глибина Z) за прогресу будівництва 0–1.</summary>
	public void Wrap(Vector3 size, float progress)
	{
		Scale = new Vector3(size.X + 2f * Margin, size.Y + Overhead, size.Z + 2f * Margin);
		float fade = FadeFrom >= 1f ? 0f : Mathf.Clamp((progress - FadeFrom) / (1f - FadeFrom), 0f, 1f);
		foreach (var part in _parts)
			part.Transparency = fade;
	}
}
