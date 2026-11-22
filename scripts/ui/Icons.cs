using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.UI;

/// <summary>
/// Значки з assets/icons (game-icons.net, CC BY 3.0 — автори в assets/icons/CREDITS.md).
/// Білі на прозорому: колір задається через Modulate або SelfModulate.
/// </summary>
public static class Icons
{
	public const string Folder = "res://assets/icons/";

	private static readonly Dictionary<string, Texture2D> Cache = new();

	/// <summary>Значок за назвою файлу без розширення: "gold", "happiness", "cossack"…</summary>
	public static Texture2D Get(string id)
	{
		if (!Cache.TryGetValue(id, out var texture))
			Cache[id] = texture = GD.Load<Texture2D>($"{Folder}{id}.svg");
		return texture;
	}

	public static string IdOf(ResourceType resource) => resource.ToString().ToLowerInvariant();

	/// <summary>Значок воїна за типом з military.units; королівські — корона.</summary>
	public static string IdOfUnit(string unitTypeId) => unitTypeId switch
	{
		"gunner" or "royal_gunner" => "cannon",
		"cossack" or "cavalry" or "chaika" or "kobzar" or "kharakternyk" => unitTypeId,
		_ => "crown",
	};

	/// <summary>Квадратний значок потрібного розміру, що зберігає пропорції.</summary>
	public static TextureRect Make(string id, float size, Color? color = null) => new()
	{
		Texture = Get(id),
		ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
		StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
		CustomMinimumSize = new Vector2(size, size),
		SelfModulate = color ?? Colors.White,
		MouseFilter = Control.MouseFilterEnum.Ignore,
	};
}
