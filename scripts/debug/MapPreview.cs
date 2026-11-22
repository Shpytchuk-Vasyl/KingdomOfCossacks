using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Схема карти згори в PNG — щоб швидко глянути на місцевість місії (працює й з --headless). Запуск:
/// godot --headless res://scenes/game.tscn -- --mission=kyiv --map-preview=C:/шлях/kyiv.png
/// Трава, ліс, скелі й вода — кольорами (горби світліші), біле коло — місце Ратуші, червоні клітинки — коронний табір.
/// Зберігає й одразу виходить.
/// </summary>
public static class MapPreview
{
	private const int Pixels = 12;

	public static bool IsRequested() => CommandLine.Value("--map-preview") is not null;

	public static void SaveAndQuit(Colony colony)
	{
		var map = colony.Map;
		var image = Image.CreateEmpty(map.Width * Pixels, map.Height * Pixels, false, Image.Format.Rgb8);
		for (int x = 0; x < map.Width; x++)
			for (int y = 0; y < map.Height; y++)
			{
				var color = map.TerrainAt(new Vector2I(x, y)) switch
				{
					Terrain.Forest => new Color(0.18f, 0.42f, 0.16f),
					Terrain.Rock => new Color(0.55f, 0.53f, 0.5f),
					Terrain.Water => new Color(0.2f, 0.42f, 0.7f),
					_ => new Color(0.6f, 0.75f, 0.38f),
				};
				// Горби світліші, долини темніші: що вище, то світліше.
				float hill = Mathf.Clamp(map.HeightAt(map.TileCenter(new Vector2I(x, y))) / WorldMap.HillScale, -1f, 1f);
				image.FillRect(new Rect2I(x * Pixels, y * Pixels, Pixels, Pixels), hill >= 0f ? color.Lightened(hill * 0.6f) : color.Darkened(-hill * 0.8f));
			}

		foreach (var building in colony.Buildings)
		{
			if (building.Faction != Team.Royals)
				continue;
			var tile = map.WorldToTile(building.GlobalPosition);
			image.FillRect(new Rect2I(tile.X * Pixels + 2, tile.Y * Pixels + 2, Pixels - 4, Pixels - 4), building.IsWall ? new Color(0.5f, 0.1f, 0.1f) : new Color(0.85f, 0.15f, 0.15f));
		}

		// Місця Ратуш — кільця на стартах (у звичайній грі один посередині; у протистоянні — по одному на гравця).
		for (int i = 0; i < map.StartPoints.Count; i++)
		{
			var center = ((Vector2)map.StartTile(i) + Vector2.One * 0.5f) * Pixels;
			for (int x = 0; x < image.GetWidth(); x++)
				for (int y = 0; y < image.GetHeight(); y++)
				{
					float distance = new Vector2(x, y).DistanceTo(center);
					if (distance > Pixels * 1.2f && distance < Pixels * 1.6f)
						image.SetPixel(x, y, Colors.White);
				}
		}

		string path = CommandLine.Value("--map-preview")!;
		var error = image.SavePng(path);
		GD.Print($"[map-preview] {path}: {error}");
		colony.GetTree().Quit(error == Error.Ok ? 0 : 1);
	}
}
