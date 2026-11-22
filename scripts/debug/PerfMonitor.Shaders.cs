using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Debug;

/// <summary>
/// Перепис шейдерів сцени (`--perf-shaders=с`). Кожен окремий шейдер рушій компілює з усіма варіантами проходів і тримає
/// їхній SPIR-V у пам'яті (re-spirv: на телефоні ~5 МБ на шейдер), тож чим менше різних шейдерів, тим менше пам'яті.
/// Шейдер визначають не значення матеріалу (колір, шорсткість — це параметри), а ввімкнені можливості: матеріали
/// <see cref="BaseMaterial3D"/> з однаковим набором можливостей ділять один шейдер. Тому ключ групи — усе, чим матеріал
/// відрізняється від нового <see cref="StandardMaterial3D"/>; для Label3D і Sprite3D — прапорці, з яких рушій сам будує
/// їм матеріал. Лічить лише те, що зараз у дереві: скомпільоване раніше (закрите меню, звільнені моделі) рушій тримає й далі.
/// </summary>
public partial class PerfMonitor
{
	private float _shadersAt = -1f;

	private sealed class ShaderGroup
	{
		public int Uses;
		public string Example = "";
	}

	private static readonly StandardMaterial3D DefaultMaterial = new();

	private void ReportShaders(double t)
	{
		var groups = new OrderedDictionary<string, ShaderGroup>(StringComparer.Ordinal);
		var stack = new Stack<Node>();
		stack.Push(GetTree().Root);
		while (stack.Count > 0)
		{
			var node = stack.Pop();
			foreach (var child in node.GetChildren())
				stack.Push(child);
			CollectShaders(node, groups);
		}
		Emit($"[perf-shaders] t={t:0} shaders={groups.Count} uses={groups.Values.Sum(g => g.Uses)}");
		foreach (var (key, group) in groups.OrderByDescending(g => g.Value.Uses))
			Emit($"[perf-shader] uses={group.Uses} {key} | {group.Example}");
	}

	private static void CollectShaders(Node node, OrderedDictionary<string, ShaderGroup> groups)
	{
		switch (node)
		{
			case Label3D label:
				Count(groups, $"Label3D {LabelKey(label)}", node, null);
				return;
			case SpriteBase3D sprite:
				Count(groups, $"{sprite.GetClass()} {SpriteKey(sprite)}", node, null);
				return;
			case WorldEnvironment { Environment.Sky.SkyMaterial: { } sky }:
				CountMaterial(groups, sky, node);
				return;
			case CanvasItem { Material: { } canvas }:
				CountMaterial(groups, canvas, node);
				return;
		}
		if (node is not GeometryInstance3D geometry)
			return;
		if (geometry.MaterialOverlay is { } overlay)
			CountMaterial(groups, overlay, node);
		if (geometry.MaterialOverride is { } single)
		{
			CountMaterial(groups, single, node);
			return;
		}
		switch (node)
		{
			case MeshInstance3D { Mesh: { } mesh } instance:
				for (int s = 0; s < mesh.GetSurfaceCount(); s++)
					CountMaterial(groups, instance.GetActiveMaterial(s), node);
				break;
			case MultiMeshInstance3D { Multimesh.Mesh: { } shared }:
				for (int s = 0; s < shared.GetSurfaceCount(); s++)
					CountMaterial(groups, shared.SurfaceGetMaterial(s), node);
				break;
			case GpuParticles3D particles:
				CountMaterial(groups, particles.ProcessMaterial, node);
				for (int pass = 0; pass < particles.DrawPasses; pass++)
				{
					if (particles.GetDrawPassMesh(pass) is not { } passMesh)
						continue;
					for (int s = 0; s < passMesh.GetSurfaceCount(); s++)
						CountMaterial(groups, passMesh.SurfaceGetMaterial(s), node);
				}
				break;
			case CpuParticles3D { Mesh: { } particleMesh }:
				for (int s = 0; s < particleMesh.GetSurfaceCount(); s++)
					CountMaterial(groups, particleMesh.SurfaceGetMaterial(s), node);
				break;
		}
	}

	private static void CountMaterial(OrderedDictionary<string, ShaderGroup> groups, Material? material, Node node)
	{
		string key = material switch
		{
			null => "типовий матеріал рушія",
			ShaderMaterial { Shader: { } shader } => $"ShaderMaterial {(shader.ResourcePath.Length > 0 ? shader.ResourcePath : $"вбудований #{shader.GetInstanceId()}")}",
			BaseMaterial3D standard => $"{standard.GetClass()} {MaterialKey(standard)}",
			_ => material.GetClass(),
		};
		Count(groups, key, node, material);
		if (material?.NextPass is { } next)
			CountMaterial(groups, next, node);
	}

	private static void Count(OrderedDictionary<string, ShaderGroup> groups, string key, Node node, Material? material)
	{
		if (!groups.TryGetValue(key, out var group))
		{
			string source = material?.ResourcePath is { Length: > 0 } path ? path : node.Owner?.SceneFilePath is { Length: > 0 } scene ? scene : "";
			group = new ShaderGroup { Example = $"{node.GetParent()?.Name}/{node.Name} {source}".Trim() };
			groups[key] = group;
		}
		group.Uses++;
	}

	/// <summary>
	/// Те саме, з чого рушій складає ключ шейдера (BaseMaterial3D::MaterialKey), — що в ньому відрізняється від нового
	/// StandardMaterial3D: можливості, прапорці, режими, канал шорсткості, трафарет. Текстури в ключ не входять: це
	/// параметри шейдера, а без своєї текстури береться типова.
	/// </summary>
	internal static string MaterialKey(BaseMaterial3D material)
	{
		var parts = new List<string>();
		foreach (var feature in Enum.GetValues<BaseMaterial3D.Feature>().Where(f => f != BaseMaterial3D.Feature.Max))
		{
			if (material.GetFeature(feature) != DefaultMaterial.GetFeature(feature))
				parts.Add(material.GetFeature(feature) ? feature.ToString() : $"-{feature}");
		}
		foreach (var flag in Enum.GetValues<BaseMaterial3D.Flags>().Where(f => f != BaseMaterial3D.Flags.Max))
		{
			if (material.GetFlag(flag) != DefaultMaterial.GetFlag(flag))
				parts.Add(material.GetFlag(flag) ? flag.ToString() : $"-{flag}");
		}
		void Mode<T>(string name, T value, T fallback)
		{
			if (!EqualityComparer<T>.Default.Equals(value, fallback))
				parts.Add($"{name}={value}");
		}
		var d = DefaultMaterial;
		Mode("filter", material.TextureFilter, d.TextureFilter);
		Mode("detail_uv", material.DetailUVLayer, d.DetailUVLayer);
		Mode("transparency", material.Transparency, d.Transparency);
		Mode("alpha_aa", material.AlphaAntialiasingMode, d.AlphaAntialiasingMode);
		Mode("shading", material.ShadingMode, d.ShadingMode);
		Mode("blend", material.BlendMode, d.BlendMode);
		Mode("depth_draw", material.DepthDrawMode, d.DepthDrawMode);
		Mode("depth_test", material.DepthTest, d.DepthTest);
		Mode("cull", material.CullMode, d.CullMode);
		Mode("diffuse", material.DiffuseMode, d.DiffuseMode);
		Mode("specular", material.SpecularMode, d.SpecularMode);
		Mode("billboard", material.BillboardMode, d.BillboardMode);
		Mode("detail_blend", material.DetailBlendMode, d.DetailBlendMode);
		Mode("roughness_ch", material.RoughnessTextureChannel, d.RoughnessTextureChannel);
		Mode("emission_op", material.EmissionOperator, d.EmissionOperator);
		Mode("distance_fade", material.DistanceFadeMode, d.DistanceFadeMode);
		Mode("stencil", material.StencilMode, d.StencilMode);
		Mode("stencil_flags", material.StencilFlags, d.StencilFlags);
		Mode("stencil_compare", material.StencilCompare, d.StencilCompare);
		Mode("stencil_ref", material.StencilReference, d.StencilReference);
		Mode("deep_parallax", material.HeightmapDeepParallax, d.HeightmapDeepParallax);
		Mode("grow", material.Grow, d.Grow);
		Mode("proximity_fade", material.ProximityFadeEnabled, d.ProximityFadeEnabled);
		return parts.Count == 0 ? "(як новий)" : string.Join(' ', parts);
	}

	private static string LabelKey(Label3D label)
	{
		var parts = new List<string> { $"billboard={label.Billboard}", $"alpha_cut={label.AlphaCut}", $"filter={label.TextureFilter}" };
		foreach (var flag in Enum.GetValues<Label3D.DrawFlags>().Where(f => f != Label3D.DrawFlags.Max))
		{
			if (label.GetDrawFlag(flag))
				parts.Add(flag.ToString());
		}
		return string.Join(' ', parts);
	}

	private static string SpriteKey(SpriteBase3D sprite)
	{
		var parts = new List<string> { $"billboard={sprite.Billboard}", $"alpha_cut={sprite.AlphaCut}", $"filter={sprite.TextureFilter}" };
		foreach (var flag in Enum.GetValues<SpriteBase3D.DrawFlags>().Where(f => f != SpriteBase3D.DrawFlags.Max))
		{
			if (sprite.GetDrawFlag(flag))
				parts.Add(flag.ToString());
		}
		return string.Join(' ', parts);
	}
}
