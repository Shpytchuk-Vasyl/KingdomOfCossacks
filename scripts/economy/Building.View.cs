using System.Collections.Generic;
using Godot;
using KingdomOfCossacks.Battle;
using KingdomOfCossacks.Visual;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Вигляд будівлі: модель за рівнем і власником, риштування, кільце вибору, підпис, значок стану, прапор, смужка
/// облоги, коло дальності вежі. Позначки створюються, лише коли вперше потрібні, а риштування, підпис і прапор
/// звільняються, коли стають непотрібні: будівель у місті десятки, і заздалегідь сховані позначки (саме риштування —
/// 31 вузол) були б третиною всіх вузлів гри. Сітки й матеріали кільця вибору й прапора — спільні для всіх будівель.
/// </summary>
public partial class Building
{
	private UI.UnitBar? _siegeBar;

	private Node3D? _model;
	private (int Level, Team Faction, bool Rising, WallLinks Links) _modelKey;
	private bool _fromFile;
	private Spinner? _spinner;
	// Нова будівля зводиться з власної моделі: вище зрізу її ще не видно.
	private ConstructionReveal? _reveal;
	// Будівля в дереві й готова до показу (_Ready): до того UpdateVisual нічого не робить.
	private bool _viewReady;
	// Висота даху моделі: над нею — підпис, значок стану й прапор.
	private float _roofHeight;
	private Scaffold? _scaffold;
	// Поворот моделі навколо Y: берегові будівлі дивляться передом на воду (з карти, тож і після завантаження).
	private float _facing;
	private MeshInstance3D? _selection;
	private Label3D? _label;
	private Sprite3D? _status;
	private Sprite3D? _statusBack;
	private Node3D? _flag;
	private MeshInstance3D? _flagCloth;
	private const float StatusIconPixelSize = 0.0005f;
	/// <summary>На скільки метрів над верхом моделі висить значок стану (центр кружечка).</summary>
	private const float StatusAboveRoof = 0.35f;

	/// <summary>Біле коло 128 px для тла значка стану (фарбується через Modulate).</summary>
	private static readonly ImageTexture StatusDisc = MakeDisc(128);

	private static readonly StandardMaterial3D SelectionMaterial = new()
	{
		AlbedoColor = new Color(1f, 0.85f, 0.1f),
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
	};

	private static readonly CylinderMesh FlagPole = new() { TopRadius = 0.04f, BottomRadius = 0.04f, Height = 1.6f };
	private static readonly StandardMaterial3D FlagPoleMaterial = new() { AlbedoColor = new Color(0.3f, 0.2f, 0.1f) };
	private static readonly BoxMesh FlagClothMesh = new() { Size = new Vector3(0.7f, 0.45f, 0.04f) };
	// Полотнище кольору сторони: один матеріал на колір (лише пошук, без обходу).
	private static readonly Dictionary<Color, StandardMaterial3D> FlagClothMaterials = new();

	private static ImageTexture MakeDisc(int size)
	{
		var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
		float radius = size / 2f;
		for (int x = 0; x < size; x++)
		{
			for (int y = 0; y < size; y++)
			{
				float distance = new Vector2(x + 0.5f - radius, y + 0.5f - radius).Length();
				image.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp(radius - distance, 0f, 1f)));
			}
		}
		return ImageTexture.CreateFromImage(image);
	}

	/// <summary>Підпис над дахом (міцність споруди, відсоток будівництва); порожній — підпису немає зовсім.</summary>
	private void ShowLabel(string text)
	{
		if (text.Length == 0)
		{
			_label?.QueueFree();
			_label = null;
			return;
		}
		if (_label is null)
		{
			_label = new Label3D
			{
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 56,
				OutlineSize = 12,
				NoDepthTest = true,
				Position = Vector3.Up * (_roofHeight + 0.8f),
			};
			AddChild(_label);
		}
		_label.Text = text;
	}

	/// <summary>Значок стану над дахом; створюється з першим станом і далі лише ховається (стани змінюються часто).</summary>
	private void ShowStatus((string Icon, Color Color)? status)
	{
		if (status is { } shown && _status is null)
		{
			// Значок стану: однакового розміру на екрані за будь-якого віддалення камери,
			// на темному кружечку, щоб не губився на траві й даху.
			var position = Vector3.Up * (_roofHeight + StatusAboveRoof);
			_statusBack = new Sprite3D
			{
				Texture = StatusDisc,
				Modulate = new Color(0.12f, 0.07f, 0.04f, 0.85f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				Shaded = false,
				FixedSize = true,
				PixelSize = StatusIconPixelSize * 1.5f,
				RenderPriority = 9,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Position = position,
			};
			AddChild(_statusBack);
			_status = new Sprite3D
			{
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				NoDepthTest = true,
				Shaded = false,
				FixedSize = true,
				PixelSize = StatusIconPixelSize,
				TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmaps,
				RenderPriority = 10,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				Position = position,
			};
			AddChild(_status);
		}
		if (_status is null || _statusBack is null)
			return;
		if (status is { } icon)
		{
			_status.Texture = UI.Icons.Get(icon.Icon);
			_status.Modulate = icon.Color;
		}
		_statusBack.Visible = _status.Visible = status is not null;
	}

	/// <summary>Смужка облоги над дахом: наповнюється до захоплення, кольору того, хто бере (свої — зелена, Корона — червона).</summary>
	private void UpdateSiegeBar()
	{
		if (SiegeProgress <= 0f)
		{
			if (_siegeBar is not null)
				_siegeBar.Shown = false;
			return;
		}
		if (_siegeBar is null)
		{
			_siegeBar = new UI.UnitBar { Target = this, Height = LevelDef.Height + StatusAboveRoof + 0.9f, MaxHealth = 100 };
			AddChild(_siegeBar);
		}
		int percent = Mathf.RoundToInt(SiegeProgress * 100);
		_siegeBar.Shown = true;
		_siegeBar.Health = percent;
		_siegeBar.Caption = SiegeByWord ? Text.Tr("Словом {0}%", percent) : Text.Tr("Облога {0}%", percent);
		_siegeBar.Fill = Faction == Teams.Local ? UI.UnitBar.Enemy : UI.UnitBar.Own;
	}

	public void SetSelected(bool selected)
	{
		if (selected && _selection is null)
		{
			float footprint = _tileSize * 0.8f;
			_selection = new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = footprint * 0.75f, OuterRadius = footprint * 0.85f },
				Position = Vector3.Up * 0.05f,
				MaterialOverride = SelectionMaterial,
			};
			AddChild(_selection);
		}
		if (_selection is not null)
			_selection.Visible = selected;
		ShowRange(selected);
	}

	private MeshInstance3D? _rangeRing;

	/// <summary>Вибрана вежа показує, куди дістає: кільце на землі радіусом її пострілу. Будується при першому показі.</summary>
	private void ShowRange(bool visible)
	{
		if (LevelDef.Tower is not { } tower)
		{
			if (_rangeRing is not null)
				_rangeRing.Visible = false;
			return;
		}
		if (_rangeRing is null)
		{
			if (!visible)
				return;
			_rangeRing = new MeshInstance3D
			{
				Mesh = new TorusMesh { InnerRadius = 0.93f, OuterRadius = 1f, RingSegments = 64 },
				Position = Vector3.Up * 0.08f,
				MaterialOverride = new StandardMaterial3D
				{
					AlbedoColor = new Color(1f, 0.35f, 0.25f, 0.6f),
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
				},
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			};
			AddChild(_rangeRing);
		}
		_rangeRing.Scale = new Vector3(tower.Range, 1f, tower.Range);
		_rangeRing.Visible = visible;
	}

	private void UpdateVisual()
	{
		if (!_viewReady)
			return;

		bool building = State == BuildingState.Construction;
		// Нова будівля зводиться з власної моделі знизу вгору; при покращенні стара стоїть, а риштування навколо.
		bool rising = building && !IsUpgrading;

		// Модель перебудовується, лише коли змінився рівень, власник (колір), стіни поруч або будівництво скінчилось.
		// Вал фортеці йде по обрису (Trace), тож сусіди-стіни його не змінюють.
		var key = (Level, Faction, rising, Trace is null ? Links : WallLinks.None);
		if (_model is null || _modelKey != key)
		{
			_model?.QueueFree();
			_spinner = null;
			_model = Trace is null ? ModelLibrary.Building(Def.Id, Level, out _spinner) : null;
			_fromFile = _model is not null;
			_model ??= BuildingModels.Build(Def.Id, new Color(Def.ColorHex), Links, Trace);
			_reveal = rising ? new ConstructionReveal(_model) : null;
			_modelKey = key;
			if (_facing != 0)
				_model.Rotation = new Vector3(0, _facing, 0);
			AddChild(_model);
			FindSpots();
		}

		float height = _fromFile && _model.HasMeta("height") ? (float)_model.GetMeta("height") : LevelDef.Height;
		_roofHeight = height;
		if (_label is not null)
			_label.Position = Vector3.Up * (height + 0.8f);
		// Значок стану — одразу над дахом, а не високо в небі: так видно, чий він.
		if (_status is not null && _statusBack is not null)
			_status.Position = _statusBack.Position = Vector3.Up * (height + StatusAboveRoof);

		// Зріз піднімається з прогресом; одразу видно лише нижній вінець (фундамент).
		_reveal?.SetCut(_model.GlobalPosition.Y + height * (0.04f + 0.96f * Progress));
		UpdateScaffold(building, height);
		UpdateFlag(height);
	}

	/// <summary>Риштування стоїть, лише поки будівля зводиться чи покращується.</summary>
	private void UpdateScaffold(bool building, float height)
	{
		if (!building)
		{
			_scaffold?.QueueFree();
			_scaffold = null;
			return;
		}
		if (_scaffold is null)
		{
			_scaffold = Scaffold.Create();
			_scaffold.Rotation = new Vector3(0, _facing, 0);
			AddChild(_scaffold);
		}
		var size = _fromFile && _model!.HasMeta("size") ? (Vector3)_model.GetMeta("size") : new Vector3(_tileSize * 0.85f, height, _tileSize * 0.85f);
		_scaffold.Wrap(size with { Y = height }, Progress);
	}

	/// <summary>
	/// Прапор власника — над чужими (коронними й суперників), над своїми — ні; і лише на звичайних будівлях, які можна
	/// захопити: стіни, вежі й застави і так видно, чиї.
	/// </summary>
	private void UpdateFlag(float height)
	{
		if (Faction == Teams.Local || IsStructure || Def.RoyalOnly)
		{
			_flag?.QueueFree();
			_flag = null;
			_flagCloth = null;
			return;
		}
		if (_flag is null)
		{
			_flag = new Node3D();
			_flag.AddChild(new MeshInstance3D { Mesh = FlagPole, Position = Vector3.Up * 0.8f, MaterialOverride = FlagPoleMaterial });
			_flagCloth = new MeshInstance3D { Mesh = FlagClothMesh, Position = new Vector3(0.37f, 1.35f, 0) };
			_flag.AddChild(_flagCloth);
			AddChild(_flag);
		}
		_flag.Position = Vector3.Up * height;
		// Колір — сторони власника (червоний — Корона).
		var color = Faction.Color();
		if (!FlagClothMaterials.TryGetValue(color, out var cloth))
			FlagClothMaterials[color] = cloth = new StandardMaterial3D { AlbedoColor = color };
		_flagCloth!.MaterialOverride = cloth;
	}
}
