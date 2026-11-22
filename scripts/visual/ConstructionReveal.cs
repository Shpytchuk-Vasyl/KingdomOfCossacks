using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>
/// Будівля «виростає» з землі: матеріали її моделі підміняються шейдером shaders/construction.gdshader,
/// що показує лише частину нижче за зріз. Колір, текстура й normal map беруться з власного матеріалу моделі.
/// Матеріали нові для кожної будівлі — спільні матеріали GLB і LowPoly не змінюються.
/// </summary>
public sealed class ConstructionReveal
{
	public const string ShaderPath = "res://shaders/construction.gdshader";

	private static Shader? _shader;
	private static Shader Shader => _shader ??= GD.Load<Shader>(ShaderPath);

	private readonly List<ShaderMaterial> _materials = new();

	public ConstructionReveal(Node3D model)
	{
		var copies = new Dictionary<Material, ShaderMaterial>();
		ShaderMaterial? plain = null;
		ShaderMaterial Copy(Material? source)
		{
			if (source is null)
				return plain ??= Make(null);
			if (!copies.TryGetValue(source, out var copy))
				copies[source] = copy = Make(source);
			return copy;
		}

		foreach (var instance in model.FindChildren("*", nameof(MeshInstance3D), recursive: true, owned: false).OfType<MeshInstance3D>())
		{
			// Власні шейдери (вода в криниці) лишаються як є: вони низько й зводяться першими.
			if (instance.Mesh is null || instance.MaterialOverride is ShaderMaterial)
				continue;
			if (instance.MaterialOverride is { } single)
			{
				instance.MaterialOverride = Copy(single);
				continue;
			}
			for (int s = 0; s < instance.Mesh.GetSurfaceCount(); s++)
				instance.SetSurfaceOverrideMaterial(s, Copy(instance.GetActiveMaterial(s)));
		}
	}

	/// <summary>Висота зрізу у світових координатах: вище неї будівлю ще не зведено.</summary>
	public void SetCut(float worldY)
	{
		foreach (var material in _materials)
			material.SetShaderParameter("cut_height", worldY);
	}

	private ShaderMaterial Make(Material? source)
	{
		var material = new ShaderMaterial { Shader = Shader };
		if (source is BaseMaterial3D standard)
		{
			material.SetShaderParameter("albedo", standard.AlbedoColor);
			if (standard.AlbedoTexture is { } texture)
				material.SetShaderParameter("albedo_texture", texture);
			material.SetShaderParameter("use_vertex_color", standard.VertexColorUseAsAlbedo);
			if (standard.NormalEnabled && standard.NormalTexture is { } normal)
			{
				material.SetShaderParameter("use_normal_map", true);
				material.SetShaderParameter("normal_texture", normal);
				material.SetShaderParameter("normal_scale", standard.NormalScale);
			}
			material.SetShaderParameter("roughness", standard.Roughness);
			material.SetShaderParameter("uv1_scale", standard.Uv1Scale);
			material.SetShaderParameter("uv1_offset", standard.Uv1Offset);
		}
		_materials.Add(material);
		return material;
	}
}
