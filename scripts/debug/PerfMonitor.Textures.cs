using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Перепис текстур (`--perf-textures=с`): з чого складається <c>tex_mb</c>. Точно — текстури матеріалів і вузлів, що
/// зараз у дереві (розмір з самої текстури: формат, mipmaps), і атласи шрифтів (кожна пара «розмір + обвідка» — свій
/// атлас літер, і він живе й у пам'яті процесора). Оцінкою — цілі рендеру, небо й атлас тіней: їх рушій у C# не
/// показує, тож рахуються з розміру кадру й налаштувань. Різниця з <c>tex_mb</c> — те, що скомпільоване раніше й досі
/// тримається (кеші моделей, закриті вікна), і похибка оцінок.
/// </summary>
public partial class PerfMonitor
{
	private float _texturesAt = -1f;

	/// <summary>Шрифти теми (ui/theme.tres); їхні атласи спільні для всіх розмірів і варіацій.</summary>
	private static readonly string[] FontPaths = ["res://assets/fonts/Rubik-Variable.ttf", "res://assets/fonts/Kurale-Regular.ttf"];

	private sealed class TextureUse
	{
		public required Texture2D Texture;
		public required string Where;
		public int Uses;
	}

	private void ReportTextures(double t)
	{
		var found = new OrderedDictionary<Rid, TextureUse>();
		var stack = new Stack<Node>();
		stack.Push(GetTree().Root);
		while (stack.Count > 0)
		{
			var node = stack.Pop();
			foreach (var child in node.GetChildren())
				stack.Push(child);
			CollectTextures(node, found);
		}

		var rows = new List<(long Bytes, string Category, string Text)>();
		foreach (var use in found.Values)
		{
			if (use.Texture is ViewportTexture)
				continue;
			var image = use.Texture.GetImage();
			if (image is null)
				continue;
			long bytes = image.GetDataSize();
			string path = use.Texture.ResourcePath;
			rows.Add((bytes, TextureCategory(path), string.Create(Inv,
				$"{bytes / 1048576.0:0.00} МБ {image.GetWidth()}x{image.GetHeight()} {image.GetFormat()}{(image.HasMipmaps() ? " mips" : "")} ×{use.Uses} {(path.Length > 0 ? path : use.Where)}")));
		}

		var fontLines = new List<string>();
		long fontBytes = 0;
		foreach (string path in FontPaths)
		{
			var font = GD.Load<FontFile>(path);
			long bytes = 0;
			int pages = 0;
			var sizes = new List<string>();
			for (int cache = 0; cache < font.GetCacheCount(); cache++)
			{
				foreach (var size in font.GetSizeCacheList(cache))
				{
					int count = font.GetTextureCount(cache, size);
					long sizeBytes = 0;
					for (int page = 0; page < count; page++)
						sizeBytes += font.GetTextureImage(cache, size, page)?.GetDataSize() ?? 0;
					pages += count;
					bytes += sizeBytes;
					sizes.Add(string.Create(Inv, $"{size.X}/{size.Y}:{sizeBytes / 1024}К"));
				}
			}
			fontBytes += bytes;
			fontLines.Add(string.Create(Inv,
				$"[perf-font] {path.GetFile()} {bytes / 1048576.0:0.00} МБ, атласів {pages}, кешів «розмір/обвідка» {sizes.Count}: {string.Join(' ', sizes)}"));
		}

		var estimates = EstimateRenderTextures();
		long counted = rows.Sum(r => r.Bytes) + fontBytes + estimates.Sum(e => e.Bytes);
		double texMb = Performance.GetMonitor(Performance.Monitor.RenderTextureMemUsed) / 1048576.0;
		Emit(string.Create(Inv, $"[perf-textures] t={t:0} tex_mb={texMb:0.0} пораховано={counted / 1048576.0:0.0} (шрифти {fontBytes / 1048576.0:0.0}, оцінки {estimates.Sum(e => e.Bytes) / 1048576.0:0.0})"));
		foreach (var group in rows.GroupBy(r => r.Category).OrderByDescending(g => g.Sum(r => r.Bytes)))
			Emit(string.Create(Inv, $"[perf-texture-group] {group.Key}: {group.Sum(r => r.Bytes) / 1048576.0:0.0} МБ, текстур {group.Count()}"));
		foreach (var (bytes, text) in estimates)
			Emit(string.Create(Inv, $"[perf-texture-estimate] {bytes / 1048576.0:0.0} МБ {text}"));
		foreach (string line in fontLines)
			Emit(line);
		foreach (var row in rows.OrderByDescending(r => r.Bytes).Take(40))
			Emit($"[perf-texture] {row.Text}");
	}

	private static string TextureCategory(string path) =>
		path.Length == 0 ? "з коду"
		: path.Contains("/models/", StringComparison.Ordinal) ? "моделі"
		: path.Contains("/fonts/", StringComparison.Ordinal) ? "шрифти"
		: path.StartsWith("res://assets/ui", StringComparison.Ordinal) || path.StartsWith("res://assets/advisor", StringComparison.Ordinal)
			|| path.StartsWith("res://assets/icons", StringComparison.Ordinal) ? "інтерфейс"
		: "інше";

	private static void CollectTextures(Node node, OrderedDictionary<Rid, TextureUse> found)
	{
		void Add(Texture2D? texture)
		{
			if (texture is null || !texture.GetRid().IsValid)
				return;
			var rid = texture.GetRid();
			if (!found.TryGetValue(rid, out var use))
				found[rid] = use = new TextureUse { Texture = texture, Where = $"{node.GetParent()?.Name}/{node.Name}" };
			use.Uses++;
		}
		void AddMaterial(Material? material)
		{
			switch (material)
			{
				case BaseMaterial3D standard:
					foreach (var param in Enum.GetValues<BaseMaterial3D.TextureParam>().Where(p => p != BaseMaterial3D.TextureParam.Max))
						Add(standard.GetTexture(param));
					break;
				case ShaderMaterial { Shader: { } shader } custom:
					foreach (var uniform in shader.GetShaderUniformList())
					{
						if (custom.GetShaderParameter(uniform.AsGodotDictionary()["name"].AsString()).AsGodotObject() is Texture2D texture)
							Add(texture);
					}
					break;
			}
			if (material?.NextPass is { } next)
				AddMaterial(next);
		}

		switch (node)
		{
			case SpriteBase3D sprite:
				if (sprite is Sprite3D { Texture: { } spriteTexture })
					Add(spriteTexture);
				break;
			case MeshInstance3D { Mesh: { } mesh } instance:
				AddMaterial(instance.MaterialOverride);
				for (int s = 0; s < mesh.GetSurfaceCount(); s++)
					AddMaterial(instance.GetActiveMaterial(s));
				break;
			case MultiMeshInstance3D { Multimesh.Mesh: { } shared } multi:
				AddMaterial(multi.MaterialOverride);
				for (int s = 0; s < shared.GetSurfaceCount(); s++)
					AddMaterial(shared.SurfaceGetMaterial(s));
				break;
			case TextureRect rect:
				Add(rect.Texture);
				break;
			case TextureButton button:
				Add(button.TextureNormal);
				Add(button.TexturePressed);
				Add(button.TextureHover);
				Add(button.TextureDisabled);
				break;
			case NinePatchRect patch:
				Add(patch.Texture);
				break;
			case Sprite2D sprite2D:
				Add(sprite2D.Texture);
				break;
			case Button { Icon: { } icon }:
				Add(icon);
				break;
		}
		if (node is GeometryInstance3D geometry)
			AddMaterial(geometry.MaterialOverlay);
		if (node is CanvasItem canvas)
			AddMaterial(canvas.Material);
	}

	/// <summary>Цілі рендеру, небо й атлас тіней — з розміру кадру й налаштувань (формати як у рендерера Mobile).</summary>
	private List<(long Bytes, string Text)> EstimateRenderTextures()
	{
		var result = new List<(long, string)>();
		var root = GetTree().Root;
		var size = root.Size;
		result.Add(((long)size.X * size.Y * 4, string.Create(Inv, $"кадр 2D головного вікна {size.X}x{size.Y} RGBA8")));
		float scale = root.Scaling3DScale;
		long w = (long)(size.X * scale), h = (long)(size.Y * scale);
		int samples = root.Msaa3D switch
		{
			Viewport.Msaa.Msaa2X => 2,
			Viewport.Msaa.Msaa4X => 4,
			Viewport.Msaa.Msaa8X => 8,
			_ => 1,
		};
		// Колір RGB10A2 і глибина 32 біти; з MSAA — ще буфери зразків, а розв'язані колір і глибина лишаються.
		long frame3D = w * h * 8 * (samples > 1 ? samples + 1 : 1);
		result.Add((frame3D, string.Create(Inv, $"кадр 3D {w}x{h} (масштаб {scale:0.00}), MSAA ×{samples}: колір і глибина")));
		foreach (var sub in root.FindChildren("*", nameof(SubViewport), recursive: true, owned: false).OfType<SubViewport>())
			result.Add(((long)sub.Size.X * sub.Size.Y * 8, string.Create(Inv, $"SubViewport {sub.Name} {sub.Size.X}x{sub.Size.Y}")));
		var sky = root.FindChildren("*", nameof(WorldEnvironment), recursive: true, owned: false).OfType<WorldEnvironment>()
			.Select(e => e.Environment?.Sky).FirstOrDefault(s => s is not null);
		if (sky is not null)
		{
			int side = int.Parse(sky.RadianceSize.ToString().Replace("Size", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
			result.Add(((long)side * side * 6 * 8 * 4 / 3, string.Create(Inv, $"небо: кубічна карта відбиття {side}² × 6, RGBA16F з mipmaps")));
		}
		if (root.FindChildren("*", nameof(DirectionalLight3D), recursive: true, owned: false).OfType<DirectionalLight3D>().Any(l => l.ShadowEnabled && l.Visible))
		{
			int shadow = ProjectSettings.GetSettingWithOverride("rendering/lights_and_shadows/directional_shadow/size").AsInt32();
			result.Add(((long)shadow * shadow * 2, string.Create(Inv, $"атлас тіней сонця {shadow}² × 16 біт")));
		}
		return result;
	}
}
