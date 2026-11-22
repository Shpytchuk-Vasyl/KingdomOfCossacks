using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Visual;

/// <summary>Породи дерев українського лісу.</summary>
public enum TreeKind
{
	Oak,
	Birch,
	Pine,
	Spruce,
}

/// <summary>
/// Природа для карти: дерева, кущі, трава й квіти — low-poly сітки з кольорами у вершинах
/// (для MultiMesh, одна поверхня й один матеріал на всіх), а також матеріали землі й води.
/// Розміри в метрах; початок координат — біля землі. Відтінок листя кожного екземпляра —
/// у custom data MultiMesh (Tint), вітер гойдає крони (shaders/foliage.gdshader).
/// </summary>
public static class Nature
{
	private static readonly Color Bark = new(0.4f, 0.28f, 0.18f);
	private static readonly Color PineBark = new(0.56f, 0.34f, 0.2f);
	private static readonly Color BirchBark = new(0.92f, 0.9f, 0.85f);
	private static readonly Color OakLeaves = new(0.42f, 0.54f, 0.26f);
	private static readonly Color BirchLeaves = new(0.6f, 0.68f, 0.33f);
	private static readonly Color PineNeedles = new(0.3f, 0.43f, 0.27f);
	private static readonly Color SpruceNeedles = new(0.22f, 0.36f, 0.26f);
	private static readonly Color GrassBlade = new(0.46f, 0.6f, 0.25f);

	private static readonly Dictionary<string, ArrayMesh> Meshes = new();
	private static ShaderMaterial? _foliage;
	private static ImageTexture? _noise;
	private static ImageTexture? _ripples;

	/// <summary>Гойдання листя від вітру (uniform sway шейдера) — як у шейдері за замовчуванням.</summary>
	private const float Sway = 0.012f;

	public static ShaderMaterial Foliage
	{
		get
		{
			if (_foliage is null)
			{
				_foliage = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
				_foliage.SetShaderParameter("gust_noise", DetailNoise);
				SetSway(Settings.Graphics.SmoothAnimation);
			}
			return _foliage;
		}
	}

	/// <summary>Вітер гойдає крони й траву (графіка з плавними анімаціями) чи ні (низька графіка, Settings).</summary>
	public static void SetSway(bool enabled) => _foliage?.SetShaderParameter("sway", enabled ? Sway : 0f);

	/// <summary>Безшовний шум для плям трави, хвилястих меж і піни.</summary>
	public static ImageTexture DetailNoise => _noise ??= NoiseTexture(1, image => image);

	/// <summary>Карта нормалей для брижів на воді.</summary>
	private static ImageTexture Ripples => _ripples ??= NoiseTexture(2, image =>
	{
		image.BumpMapToNormalMap(6f);
		return image;
	});

	/// <summary>
	/// Дерево породи: з файлу за trees у models.json (форма KayKit Forest, наші кольори), а немає запису — з коду.
	/// Прапорець --code-trees — завжди з коду (порівняти вигляд і заміри --perf).
	/// </summary>
	public static ArrayMesh Tree(TreeKind kind) => Cached($"tree_{kind}", () =>
	{
		var (leaves, bark) = kind switch
		{
			TreeKind.Oak => (OakLeaves, Bark),
			TreeKind.Birch => (BirchLeaves, BirchBark),
			TreeKind.Pine => (PineNeedles, PineBark),
			_ => (SpruceNeedles, Bark),
		};
		if (!CommandLine.Has("--code-trees") && ModelLibrary.Def.Trees.TryGetValue(kind.ToString().ToLowerInvariant(), out var def)
			&& FromFile(def, leaves, bark) is { } mesh)
			return mesh;
		return kind switch
		{
			TreeKind.Oak => Oak(),
			TreeKind.Birch => Birch(),
			TreeKind.Pine => Pine(),
			_ => Spruce(),
		};
	});

	/// <summary>Частка висоти текстури KayKit Forest на одну смугу кольору: листя — перша, кора — друга.</summary>
	private const float PackBand = 0.25f;

	/// <summary>
	/// Дерево з файлу (KayKit Forest Nature Pack, CC0): форма звідти, кольори наші. Текстура набору — вертикальні градієнти
	/// смугами: листя — верхня чверть (v &lt; 0,25), кора — друга, а v усередині смуги — від світлого верху до темного низу.
	/// За v вершини фарбуються палітрою породи (листя — альфа 1: вітер і відтінок екземпляра, foliage.gdshader), сітка
	/// масштабується до def.Height і отримує LOD (meshoptimizer, вбудований у Godot): дальні квадрати лісу — простіші.
	/// </summary>
	private static ArrayMesh? FromFile(TreeDef def, Color leaves, Color bark)
	{
		var source = ModelLibrary.Mesh(def.Model);
		if (source is null || source.GetSurfaceCount() == 0)
			return null;
		var arrays = source.SurfaceGetArrays(0);
		var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
		var uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
		float scale = def.Height / Mathf.Max(source.GetAabb().End.Y, 0.01f);
		var colors = new Color[positions.Length];
		for (int i = 0; i < positions.Length; i++)
		{
			var p = positions[i];
			positions[i] = new Vector3(p.X * def.Width, p.Y, p.Z * def.Width) * scale;
			// Нормалі при розтягуванні вшир — оберненим масштабом, щоб світло лягало як на справжню форму.
			normals[i] = new Vector3(normals[i].X / def.Width, normals[i].Y, normals[i].Z / def.Width).Normalized();
			float v = uvs[i].Y;
			bool leaf = v < PackBand;
			float shade = Mathf.Clamp(Mathf.PosMod(v, PackBand) / PackBand, 0f, 1f);
			// Градієнт навколо кольору породи: у середньому дерево такого ж кольору, як дерево з коду.
			// Кора в наборі — здебільшого в темній половині смуги, тож її розмах менший.
			var color = leaf ? leaves : bark;
			float spread = leaf ? 0.15f : 0.1f;
			colors[i] = new Color(color.Lightened(spread).Lerp(color.Darkened(spread), shade), leaf ? 1f : 0f);
		}
		arrays[(int)Mesh.ArrayType.Vertex] = positions;
		arrays[(int)Mesh.ArrayType.Normal] = normals;
		arrays[(int)Mesh.ArrayType.Color] = colors;
		arrays[(int)Mesh.ArrayType.TexUV] = default;
		SoftenLeaves(arrays, LeafNormals.Canopy);

		var importer = new ImporterMesh();
		importer.AddSurface(Mesh.PrimitiveType.Triangles, arrays, material: Foliage);
		importer.GenerateLods(25f, 60f, new Godot.Collections.Array());
		return importer.GetMesh();
	}

	public static ArrayMesh Bush => Cached("bush", () =>
	{
		var mesh = new MeshBuilder();
		mesh.Blob(new Vector3(0, 0.35f, 0), new Vector3(0.5f, 0.38f, 0.5f), OakLeaves, 1);
		mesh.Blob(new Vector3(0.32f, 0.28f, 0.18f), new Vector3(0.34f, 0.28f, 0.34f), OakLeaves.Lightened(0.1f), 2);
		return mesh.Commit();
	});

	/// <summary>Кущик трави: тонкі листки з нахилом, видно з обох боків.</summary>
	public static ArrayMesh Tuft => Cached("tuft", () =>
	{
		var mesh = new MeshBuilder();
		Blades(mesh, 7, 0.38f, 11);
		return mesh.Commit(LeafNormals.Up);
	});

	/// <summary>Польові квіти: 0 — маки, 1 — ромашки, 2 — волошки.</summary>
	public static ArrayMesh Flowers(int kind) => Cached($"flowers_{kind}", () =>
	{
		var (petals, heart) = kind switch
		{
			0 => (new Color(0.86f, 0.14f, 0.1f), new Color(0.15f, 0.1f, 0.1f)),
			1 => (new Color(0.96f, 0.95f, 0.9f), new Color(0.95f, 0.78f, 0.2f)),
			_ => (new Color(0.32f, 0.45f, 0.92f), new Color(0.3f, 0.4f, 0.85f)),
		};
		var mesh = new MeshBuilder();
		Blades(mesh, 4, 0.28f, 20 + kind);
		for (int i = 0; i < 4; i++)
		{
			float angle = i * 1.9f + kind;
			var at = new Vector3(Mathf.Cos(angle) * 0.12f, 0.3f + i % 2 * 0.07f, Mathf.Sin(angle) * 0.12f);
			mesh.Stem(at, GrassBlade);
			mesh.Head(at, 0.075f, petals, heart);
		}
		return mesh.Commit(LeafNormals.Up);
	});

	/// <summary>Відтінок листя для екземпляра: трохи світліший чи темніший, жовтіший чи синіший.</summary>
	public static Color Tint(uint hash)
	{
		float brightness = 0.86f + hash % 27 / 100f;
		float warmth = ((int)(hash / 27 % 17) - 8) / 100f;
		return new Color(brightness * (1 + warmth), brightness, brightness * (1 - warmth));
	}

	/// <summary>
	/// Земля за картою місцевості mask (r — ліс, g — скеля, b — вода, альфа — висота; shaders/terrain_mask.gdshaderinc),
	/// яка покриває прямокутник від origin розміром size (метри, площина XZ). hillScale — розмах висот з альфа-каналу
	/// маски (0 — рівнина), hillBase — на скільки альфа 0 нижча за рівень води. vertexStep — крок вершин сітки землі
	/// (<see cref="VertexStep"/>): шейдер опускає дно лише у вершини, всі сусіди якої у воді.
	/// </summary>
	public static ShaderMaterial Ground(Image mask, Vector2 origin, Vector2 size, Vector2 vertexStep, float hillScale = 0f, float hillBase = 0f)
	{
		var material = TerrainMaterial("res://shaders/ground.gdshader", mask, origin, size);
		material.SetShaderParameter("vertex_step", vertexStep);
		material.SetShaderParameter("hill_scale", hillScale);
		material.SetShaderParameter("hill_base", hillBase);
		return material;
	}

	/// <summary>Відстань між сусідніми вершинами площини по x і z, м.</summary>
	public static Vector2 VertexStep(PlaneMesh plane) =>
		new(plane.Size.X / (plane.SubdivideWidth + 1), plane.Size.Y / (plane.SubdivideDepth + 1));

	public static ShaderMaterial Water(Image mask, Vector2 origin, Vector2 size)
	{
		var material = TerrainMaterial("res://shaders/water.gdshader", mask, origin, size);
		material.SetShaderParameter("ripples", Ripples);
		return material;
	}

	private static ShaderMaterial TerrainMaterial(string shader, Image mask, Vector2 origin, Vector2 size)
	{
		var material = new ShaderMaterial { Shader = GD.Load<Shader>(shader) };
		material.SetShaderParameter("terrain_mask", ImageTexture.CreateFromImage(mask));
		material.SetShaderParameter("detail_noise", DetailNoise);
		material.SetShaderParameter("mask_origin", origin);
		material.SetShaderParameter("mask_size", size);
		return material;
	}

	private static ImageTexture NoiseTexture(int seed, System.Func<Image, Image> process)
	{
		var noise = new FastNoiseLite { Seed = seed, Frequency = 0.02f };
		var image = process(noise.GetSeamlessImage(256, 256));
		image.GenerateMipmaps();
		return ImageTexture.CreateFromImage(image);
	}

	private static ArrayMesh Cached(string key, System.Func<ArrayMesh> build)
	{
		if (!Meshes.TryGetValue(key, out var mesh))
		{
			mesh = build();
			Meshes[key] = mesh;
		}
		return mesh;
	}

	/// <summary>Дуб: короткий товстий стовбур і широка крона з кількох грудок.</summary>
	private static ArrayMesh Oak()
	{
		var mesh = new MeshBuilder();
		mesh.Trunk(0.17f, 0.11f, 1.25f, Bark);
		mesh.Blob(new Vector3(0, 1.8f, 0), new Vector3(0.88f, 0.7f, 0.88f), OakLeaves, 1);
		mesh.Blob(new Vector3(0.5f, 1.5f, 0.25f), new Vector3(0.58f, 0.5f, 0.58f), OakLeaves.Darkened(0.08f), 2);
		mesh.Blob(new Vector3(-0.2f, 2.25f, -0.2f), new Vector3(0.55f, 0.42f, 0.55f), OakLeaves.Lightened(0.1f), 4);
		return mesh.Commit();
	}

	/// <summary>Береза: тонкий білий стовбур і висока світла крона.</summary>
	private static ArrayMesh Birch()
	{
		var mesh = new MeshBuilder();
		mesh.Trunk(0.09f, 0.05f, 2.4f, BirchBark);
		mesh.Blob(new Vector3(0, 2f, 0), new Vector3(0.52f, 0.82f, 0.52f), BirchLeaves, 1);
		mesh.Blob(new Vector3(0.2f, 2.6f, 0.05f), new Vector3(0.36f, 0.45f, 0.36f), BirchLeaves.Lightened(0.08f), 2);
		return mesh.Commit();
	}

	/// <summary>Сосна: високий рудий стовбур і пласка крона вгорі.</summary>
	private static ArrayMesh Pine()
	{
		var mesh = new MeshBuilder();
		mesh.Trunk(0.11f, 0.07f, 2.7f, PineBark);
		mesh.Blob(new Vector3(0, 2.55f, 0), new Vector3(0.66f, 0.4f, 0.66f), PineNeedles, 1);
		mesh.Blob(new Vector3(0.22f, 2.95f, 0.1f), new Vector3(0.45f, 0.3f, 0.45f), PineNeedles.Lightened(0.06f), 2);
		return mesh.Commit();
	}

	/// <summary>Ялина: три яруси хвої конусами.</summary>
	private static ArrayMesh Spruce()
	{
		var mesh = new MeshBuilder();
		mesh.Trunk(0.12f, 0.1f, 0.6f, Bark);
		float[] bases = { 0.35f, 1.05f, 1.7f };
		float[] radii = { 0.85f, 0.66f, 0.44f };
		float[] heights = { 1.3f, 1.15f, 1.05f };
		for (int i = 0; i < 3; i++)
			mesh.Shape(new CylinderMesh { TopRadius = 0f, BottomRadius = radii[i], Height = heights[i], RadialSegments = 7, Rings = 1, CapTop = false },
				new Transform3D(Basis.Identity, Vector3.Up * (bases[i] + heights[i] / 2f)), SpruceNeedles.Lightened(i * 0.05f), true, 0.06f, i);
		return mesh.Commit();
	}

	/// <summary>Тонкі листки трави по колу з нахилом назовні.</summary>
	private static void Blades(MeshBuilder mesh, int count, float height, int seed)
	{
		for (int i = 0; i < count; i++)
		{
			uint hash = Hash(seed, i);
			float angle = i * Mathf.Tau / count + hash % 50 / 100f;
			var direction = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
			var side = new Vector3(-direction.Z, 0, direction.X) * 0.03f;
			var root = direction * 0.04f;
			var tip = root + direction * (0.1f + hash % 10 / 100f) + Vector3.Up * height * (0.7f + hash % 30 / 100f);
			mesh.Blade(root - side, root + side, tip, GrassBlade.Darkened(0.2f), GrassBlade.Lightened(0.2f));
		}
	}

	private static uint Hash(int a, int b) => (uint)(a * 73856093 ^ b * 19349663);

	/// <summary>Куди хилити нормалі листя (прийом з відео Coding Quests): крона — від її середини, трава — угору.</summary>
	private enum LeafNormals
	{
		/// <summary>Від середини крони (трохи вгору): грудки й яруси затінюються як одна кругла крона, а не кожна грань окремо.</summary>
		Canopy,
		/// <summary>Угору: листки трави світяться, як земля під ними, а не мерехтять гранями з обох боків.</summary>
		Up,
	}

	/// <summary>Наскільки нормаль листя повертається до напрямку крони (1 — цілком гладко, 0 — гострі грані як були).</summary>
	private const float LeafSoften = 0.7f;

	/// <summary>
	/// Нормалі листя (альфа кольору 1) хиляться до напрямку від середини крони (рамки всього листя, на чверть
	/// радіуса вище) чи вгору: low-poly грані лишаються видно, але крона світиться одним круглим об'ємом —
	/// світлий бік до сонця, тінь з протилежного. Рахується раз при побудові сітки, у грі не коштує нічого.
	/// </summary>
	private static void SoftenLeaves(Godot.Collections.Array arrays, LeafNormals leafNormals)
	{
		var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
		var normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
		var colors = arrays[(int)Mesh.ArrayType.Color].AsColorArray();
		Aabb? bounds = null;
		for (int i = 0; i < positions.Length; i++)
		{
			if (colors[i].A > 0.5f)
				bounds = bounds is { } box ? box.Expand(positions[i]) : new Aabb(positions[i], Vector3.Zero);
		}
		if (bounds is not { } canopy)
			return;
		var center = canopy.GetCenter() + Vector3.Up * 0.25f * canopy.Size.Length() / 2f;
		for (int i = 0; i < positions.Length; i++)
		{
			if (colors[i].A <= 0.5f)
				continue;
			var toward = leafNormals == LeafNormals.Up ? Vector3.Up : (positions[i] - center).Normalized();
			normals[i] = normals[i].Lerp(toward, LeafSoften).Normalized();
		}
		arrays[(int)Mesh.ArrayType.Normal] = normals;
	}

	/// <summary>Збирає сітку з примітивів: кольори у вершинах, гострі грані (кожен трикутник окремо).</summary>
	private sealed class MeshBuilder
	{
		private readonly List<(Vector3 Position, Color Color)> _vertices = new();

		public void Trunk(float bottom, float top, float height, Color color) =>
			Shape(new CylinderMesh { TopRadius = top, BottomRadius = bottom, Height = height, RadialSegments = 5, Rings = 1, CapBottom = false },
				new Transform3D(Basis.Identity, Vector3.Up * height / 2f), color, false);

		/// <summary>Грудка листя: куля з горбатою поверхнею.</summary>
		public void Blob(Vector3 center, Vector3 radii, Color color, int seed) =>
			Shape(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 6, Rings = 3 },
				new Transform3D(Basis.FromScale(radii), center), color, true, 0.16f, seed);

		public void Stem(Vector3 top, Color color) =>
			Blade(new Vector3(top.X - 0.01f, 0, top.Z), new Vector3(top.X + 0.01f, 0, top.Z), top, color, color);

		/// <summary>Квітка зверху: п'ять пелюсток віялом від серединки (колір переходить від серединки до країв).</summary>
		public void Head(Vector3 at, float radius, Color petals, Color heart)
		{
			for (int i = 0; i < 5; i++)
			{
				float a = i * Mathf.Tau / 5f, b = (i + 1) * Mathf.Tau / 5f;
				Vertex(at, heart, false);
				Vertex(at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * radius, petals, false);
				Vertex(at + new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * radius, petals, false);
			}
		}

		/// <summary>Трикутник-листок з обох боків; колір від кореня до кінчика.</summary>
		public void Blade(Vector3 left, Vector3 right, Vector3 tip, Color rootColor, Color tipColor)
		{
			foreach (var (a, b) in new[] { (left, right), (right, left) })
			{
				Vertex(a, rootColor, true);
				Vertex(tip, tipColor, true);
				Vertex(b, rootColor, true);
			}
		}

		/// <summary>
		/// Додає примітив. leaf — фарбується відтінком екземпляра й гойдається.
		/// jitter — наскільки зсунути вершини (детерміновано від положення, тож шви не розходяться).
		/// </summary>
		public void Shape(PrimitiveMesh shape, Transform3D at, Color color, bool leaf, float jitter = 0f, int seed = 0)
		{
			var arrays = shape.GetMeshArrays();
			var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
			var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
			foreach (int index in indices)
			{
				var vertex = vertices[index];
				if (jitter > 0f)
					vertex += Jitter(vertex, seed) * jitter;
				Vertex(at * vertex, color, leaf);
			}
		}

		public ArrayMesh Commit(LeafNormals leafNormals = LeafNormals.Canopy)
		{
			using var tool = new SurfaceTool();
			tool.Begin(Mesh.PrimitiveType.Triangles);
			// Без згладжування: нормаль на кожну грань, як у решти low-poly моделей.
			tool.SetSmoothGroup(uint.MaxValue);
			foreach (var (position, color) in _vertices)
			{
				tool.SetColor(color);
				tool.AddVertex(position);
			}
			tool.GenerateNormals();
			var arrays = tool.CommitToArrays();
			SoftenLeaves(arrays, leafNormals);
			var mesh = new ArrayMesh();
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
			mesh.SurfaceSetMaterial(0, Foliage);
			return mesh;
		}

		private void Vertex(Vector3 position, Color color, bool leaf) => _vertices.Add((position, new Color(color, leaf ? 1f : 0f)));

		private static Vector3 Jitter(Vector3 vertex, int seed)
		{
			uint hash = (uint)(Mathf.RoundToInt(vertex.X * 1000) * 73856093 ^ Mathf.RoundToInt(vertex.Y * 1000) * 19349663
				^ Mathf.RoundToInt(vertex.Z * 1000) * 83492791 ^ seed * 2654435761u);
			return new Vector3(hash % 101 / 50f - 1f, hash / 101 % 101 / 50f - 1f, hash / 10201 % 101 / 50f - 1f);
		}
	}
}
