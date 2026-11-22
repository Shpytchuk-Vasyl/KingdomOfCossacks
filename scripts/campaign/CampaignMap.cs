using System.Collections.Generic;
using System.Linq;
using Godot;
using KingdomOfCossacks.Economy;

namespace KingdomOfCossacks.Campaign;

/// <summary>
/// Карта України між місіями (scenes/campaign_map.tscn). Звільнені регіони — сині, доступні (межують зі звільненими) — золоті,
/// закритих не видно зовсім (<see cref="IsOpen(RegionDef, CampaignState, CampaignDef)"/>): куди веде кампанія, гравець дізнається, лише коли туди відкриється
/// шлях. Торкання регіону показує лист гетьмана й цілі в панелі праворуч, а під ними одна кнопка «Грати»
/// з меню: «Продовжити» (є збережена місія), «Почати» / «Заново», «Нова кампанія». Незворотне — з підтвердженням
/// (<see cref="UI.ConfirmDialog"/>). Розкладка й вигляд — у сцені; код малює карту, ставить назви регіонів і веде меню.
/// </summary>
public partial class CampaignMap : Control, UI.IBackHandler
{
	private const float MinPanelWidth = 400f;
	private const float MaxPanelWidth = 520f;
	/// <summary>Частка ширини екрана під панель місії: лист гетьмана має читатися без гортання.</summary>
	private const float PanelShare = 0.36f;
	private const float Margin = 24f;
	private const float RegionRadius = 16f;
	/// <summary>Яка частка кнопки ✕ виступає за кут мальованої карти.</summary>
	private const float BackOverhang = 0.3f;
	/// <summary>Найменший відступ ✕ від верху безпечної зони; ліворуч карта й так стоїть упритул до неї — ✕ рівно з її краєм.</summary>
	private const float BackInset = 6f;
	private const float MenuGap = 6f;

	// Межі мальованої карти (assets/ui/campaign_map.png, 3:2) у градусах і поправка довготи на широті ~48,5°.
	// Ті самі числа, що в напрямній, з якої її малювали (__art/refs/map_guide.png), — інакше містечка на карті
	// й мітки регіонів (lonlat у campaign.json) розійдуться.
	private const float LonMin = 21.6f, LonMax = 40.918f, LatMin = 43.9f, LatMax = 52.4f;
	private const float LonScale = 0.66f;
	private const string MapTexture = "res://assets/ui/campaign_map.png";

	private static readonly Color Margins = new(0.17f, 0.14f, 0.1f);
	private static readonly Color ConqueredColor = new(0.25f, 0.45f, 0.9f);
	private static readonly Color AvailableColor = new(0.95f, 0.72f, 0.15f);
	private static readonly Color LockedColor = new(0.55f, 0.55f, 0.55f);

	private CampaignDef _campaign = null!;
	private CampaignState _state = null!;
	private EconomyBalance _balance = null!;
	private readonly Dictionary<RegionDef, Button> _buttons = new();
	private RegionDef? _selected;
	/// <summary>Збережена гра (будь-яка: місія кампанії, вільна гра чи тестова карта) або null.</summary>
	private MissionSave? _save;
	private Texture2D _map = null!;

	private Button _back = null!;
	private PanelContainer _panel = null!;
	private Label _title = null!;
	private Label _year = null!;
	private ScrollContainer _scroll = null!;
	private Label _details = null!;
	private Button _play = null!;
	private Control _menuLayer = null!;
	private PanelContainer _menu = null!;
	private Button _continue = null!;
	private Button _restart = null!;
	private UI.ConfirmDialog _confirm = null!;

	public override void _Ready()
	{
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GetTree().Paused = false;
		GameSession.Instance.EnsureCampaignLoaded();
		_campaign = GameSession.Instance.Campaign!;
		_state = GameSession.Instance.State!;
		_balance = EconomyBalance.Load();
		_map = GD.Load<Texture2D>(MapTexture);
		_save = MissionSave.Load();
		TextureFilter = TextureFilterEnum.LinearWithMipmaps;

		var regions = GetNode<Control>("%Regions");
		foreach (var region in _campaign.Regions)
		{
			var button = new Button { Text = region.Name, FocusMode = FocusModeEnum.None };
			button.AddThemeFontSizeOverride("font_size", 15);
			var r = region;
			button.Pressed += () => Select(r);
			regions.AddChild(button);
			_buttons[region] = button;
		}

		_back = GetNode<Button>("%Back");
		_back.TooltipText = Text.Tr("Головне меню");
		_back.Pressed += GoBack;
		_panel = GetNode<PanelContainer>("%Panel");
		_title = GetNode<Label>("%Title");
		_year = GetNode<Label>("%Year");
		_scroll = GetNode<ScrollContainer>("%Scroll");
		_details = GetNode<Label>("%Details");
		_play = GetNode<Button>("%Play");
		_play.Text = Text.Tr("Грати");
		_play.Pressed += OpenPlayMenu;

		_menuLayer = GetNode<Control>("%PlayMenuLayer");
		_menuLayer.GuiInput += input =>
		{
			// Торкання поза меню — закрити, як у звичних випадних списках.
			if (input is InputEventMouseButton { Pressed: true } or InputEventScreenTouch { Pressed: true })
				_menuLayer.Hide();
		};
		_menu = GetNode<PanelContainer>("%PlayMenu");
		_continue = GetNode<Button>("%Continue");
		_continue.Text = Text.Tr("Продовжити");
		_continue.Pressed += () => Choose(ContinueMission);
		_restart = GetNode<Button>("%Restart");
		_restart.Pressed += () => Choose(StartOrRestart);
		var newCampaign = GetNode<Button>("%NewCampaign");
		newCampaign.Text = Text.Tr("Нова кампанія");
		newCampaign.Pressed += () => Choose(AskNewCampaign);
		_confirm = GetNode<UI.ConfirmDialog>("%Confirm");

		// Покинута місія — одразу її регіон, щоб «Продовжити» було під рукою.
		Select(_campaign.Regions.FirstOrDefault(IsSaved)
			?? _campaign.Regions.FirstOrDefault(r => _state.IsAvailable(r, _campaign))
			?? _campaign.Regions[0]);
		Resized += Layout;
		AddToGroup(UI.IBackHandler.Group);
		CallDeferred(MethodName.Layout);
	}

	public override void _Draw()
	{
		DrawRect(new Rect2(Vector2.Zero, Size), Margins);
		var topLeft = Project(new Vector2(LonMin, LatMax));
		DrawTextureRect(_map, new Rect2(topLeft, Project(new Vector2(LonMax, LatMin)) - topLeft), false);

		// Дороги між регіонами: золоті — куди вже можна йти, сині — між звільненими. До закритого дороги не видно.
		foreach (var region in _campaign.Regions.Where(IsOpen))
		{
			foreach (var other in _campaign.Regions.Where(o => string.CompareOrdinal(region.Id, o.Id) < 0 && IsOpen(o) && _campaign.AreNeighbors(region, o)))
			{
				bool both = _state.IsConquered(region.Id) && _state.IsConquered(other.Id);
				bool open = _state.IsConquered(region.Id) || _state.IsConquered(other.Id);
				var color = both ? ConqueredColor : open ? AvailableColor : new Color(0.4f, 0.4f, 0.4f, 0.6f);
				DrawLine(PointOf(region), PointOf(other), color, 3f, true);
			}
		}

		// Містечко намальоване на карті, тож мітка — кільце довкола нього, а не кружок поверх. Закритий — без кільця.
		foreach (var region in _campaign.Regions.Where(IsOpen))
		{
			var point = PointOf(region);
			if (region == _selected)
				DrawArc(point, RegionRadius + 6, 0, Mathf.Tau, 40, Colors.White, 4f, true);
			DrawArc(point, RegionRadius, 0, Mathf.Tau, 32, ColorOf(region), 4f, true);
			if (region.Final)
				DrawArc(point, RegionRadius + 9, 0, Mathf.Tau, 32, new Color(0.9f, 0.2f, 0.2f), 2.5f, true);
		}
	}

	/// <summary>Ширина панелі місії: більша на широкому екрані, щоб лист гетьмана читався без гортання.</summary>
	private float PanelWidth => Mathf.Clamp(Size.X * PanelShare, MinPanelWidth, MaxPanelWidth);

	/// <summary>Карта малюється лише в безпечній зоні, ліворуч від панелі.</summary>
	private Rect2 MapArea
	{
		get
		{
			var safe = UI.ScreenSetup.SafeInsets(GetViewport());
			float top = safe.Top + Margin / 2;
			return new Rect2(safe.Left, top,
				Mathf.Max(Size.X - safe.Left - safe.Right - PanelWidth - Margin, 100),
				Mathf.Max(Size.Y - top - safe.Bottom, 100));
		}
	}

	private Vector2 Project(Vector2 lonLat)
	{
		var area = MapArea;
		float width = (LonMax - LonMin) * LonScale;
		float height = LatMax - LatMin;
		float scale = Mathf.Min(area.Size.X / width, area.Size.Y / height);
		var offset = area.Position + (area.Size - new Vector2(width, height) * scale) / 2f;
		return offset + new Vector2((lonLat.X - LonMin) * LonScale, LatMax - lonLat.Y) * scale;
	}

	private Vector2 PointOf(RegionDef region) => Project(new Vector2(region.Lonlat[0], region.Lonlat[1]));

	private Color ColorOf(RegionDef region) =>
		_state.IsConquered(region.Id) ? ConqueredColor
		: _state.IsAvailable(region, _campaign) ? AvailableColor
		: LockedColor;

	/// <summary>
	/// Панель і ✕ — за розміром екрана. Назви регіонів не налазять одна на одну й на точки: кожна пробує стати
	/// під точкою, над нею, праворуч, ліворуч чи по діагоналі — і бере перше вільне місце (Київ, Біла Церква й Корсунь поруч).
	/// </summary>
	private void Layout()
	{
		_panel.OffsetLeft = -PanelWidth;
		// ✕ — на лівому верхньому куті самої мальованої карти: трохи виступає за край, як застібка,
		// але не за безпечну зону екрана (виріз, заокруглені кути).
		var safe = UI.ScreenSetup.SafeInsets(GetViewport());
		var corner = Project(new Vector2(LonMin, LatMax)) - _back.Size * BackOverhang;
		_back.Position = new Vector2(Mathf.Max(corner.X, safe.Left), Mathf.Max(corner.Y, safe.Top + BackInset));

		var points = _campaign.Regions.Where(IsOpen).Select(PointOf).ToList();
		var placed = new List<Rect2>();
		foreach (var (region, button) in _buttons)
		{
			// Назви закритого регіону теж не видно — і натиснути нема на що.
			button.Visible = IsOpen(region);
			if (!button.Visible)
				continue;
			button.Size = button.GetCombinedMinimumSize();
			var size = button.Size;
			var point = PointOf(region);
			float gap = RegionRadius + 4;
			var candidates = new[]
			{
				point + new Vector2(-size.X / 2, gap),
				point + new Vector2(-size.X / 2, -gap - size.Y),
				point + new Vector2(gap, -size.Y / 2),
				point + new Vector2(-gap - size.X, -size.Y / 2),
				point + new Vector2(gap * 0.7f, gap * 0.7f),
				point + new Vector2(-gap * 0.7f - size.X, gap * 0.7f),
				point + new Vector2(gap * 0.7f, -gap * 0.7f - size.Y),
				point + new Vector2(-gap * 0.7f - size.X, -gap * 0.7f - size.Y),
			};
			bool Free(Vector2 position)
			{
				var rect = new Rect2(position, size).Grow(2);
				return !placed.Any(r => r.Intersects(rect))
					&& !points.Any(p => rect.Grow(RegionRadius).HasPoint(p) && p != point);
			}
			var spot = candidates.FirstOrDefault(Free, candidates[0]);
			button.Position = spot;
			placed.Add(new Rect2(spot, size));
			button.Modulate = ColorOf(region).Lightened(0.35f);
		}
		QueueRedraw();
	}

	private void Select(RegionDef region)
	{
		_selected = region;
		_menuLayer.Hide();
		_title.Text = region.Name;
		_year.Text = region.Year;

		var mission = region.Mission;
		var lines = new List<string> { region.Briefing, "", Text.Tr("Цілі:") };
		lines.AddRange(mission.Goals.Select(g => "• " + g.Describe(_balance)));
		if (mission.TimeLimitDays > 0)
			lines.Add("• " + Text.TrN("Встигнути за {0} день", "Встигнути за {0} дні", mission.TimeLimitDays));
		lines.Add("");
		if (mission.Disabled.Count > 0)
			lines.Add(Text.Tr("Заборонено: {0}", string.Join(", ", mission.Disabled.Select(id => _balance.Get(id).Name))));
		lines.Add(mission.Royal is null ? Text.Tr("Ворог: немає")
			: mission.Royal.Palisade ? Text.Tr("Ворог: коронний табір за частоколом")
			: Text.Tr("Ворог: коронний табір"));
		int reinforcements = _state.RoyalReinforcements.GetValueOrDefault(region.Id);
		if (reinforcements > 0)
			lines.Add(Text.Tr("Корона посилила залогу: +{0}", reinforcements));
		if (region.Bonus.Count > 0)
			lines.Add(Text.Tr("Нагорода в кожній наступній місії: {0}", EconomyBalance.CostText(EconomyBalance.ParseCosts(region.Bonus))));
		if (region.Optional)
			lines.Add(Text.Tr("Необов'язкова місія"));
		if (region.Final)
			lines.Add(Text.Tr("Фінальна місія кампанії"));

		if (IsSaved(region))
			lines.Add(Text.Tr("Місію збережено на {0}-му дні — можна продовжити", _save!.Day));
		else if (!IsOpen(region))
			lines.Add(Text.Tr("Спершу звільніть сусідній регіон"));
		else if (!_state.IsConquered(region.Id) && !_state.IsAvailable(region, _campaign))
			lines.Add(Text.Tr("Відкрито для перевірки: регіон ще не звільнено"));
		_details.Text = string.Join("\n", lines);
		_scroll.ScrollVertical = 0;
		Layout();
	}

	private bool IsSaved(RegionDef region) => _save is { Kind: MissionKind.Campaign } save && save.MissionId == region.Id;

	/// <summary>
	/// Чи можна грати місію: доступна, уже звільнена (зіграти ще раз) або все відкрито перемикачем
	/// <see cref="CampaignDef.UnlockAll"/>. Лише такий регіон і видно на карті: кільце, назва, дороги.
	/// </summary>
	public static bool IsOpen(RegionDef region, CampaignState state, CampaignDef campaign) =>
		state.IsAvailable(region, campaign) || state.IsConquered(region.Id) || CampaignDef.UnlockAll;

	private bool IsOpen(RegionDef region) => IsOpen(region, _state, _campaign);

	/// <summary>Меню «Грати» над кнопкою, такої ж ширини; пункти — за станом вибраного регіону.</summary>
	private void OpenPlayMenu()
	{
		if (_selected is null)
			return;
		bool saved = IsSaved(_selected);
		_continue.Visible = saved;
		_restart.Text = saved ? Text.Tr("Заново")
			: _state.IsConquered(_selected.Id) ? Text.Tr("Зіграти ще раз")
			: Text.Tr("Почати");
		_restart.Disabled = !saved && !IsOpen(_selected);

		_menuLayer.Show();
		_menu.Size = new Vector2(_play.Size.X, 0);
		_menu.Size = new Vector2(_play.Size.X, _menu.GetCombinedMinimumSize().Y);
		_menu.Position = _play.GlobalPosition - _menuLayer.GlobalPosition - new Vector2(0, _menu.Size.Y + MenuGap);
	}

	private void Choose(System.Action action)
	{
		_menuLayer.Hide();
		action();
	}

	private void ContinueMission()
	{
		if (_selected is null || !IsSaved(_selected))
			return;
		if (GameSession.Instance.ContinueSavedMission(_save!))
			UI.LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
		else
		{
			// Місії з таким id більше немає — збереження відкинуто.
			_save = null;
			Select(_selected);
		}
	}

	/// <summary>«Заново» стирає збережений поступ цієї місії, «Почати» — замінює збережену іншу гру; обидва — з підтвердженням.</summary>
	private void StartOrRestart()
	{
		if (_selected is null)
			return;
		var region = _selected;
		if (IsSaved(region))
		{
			_confirm.Ask(Text.Tr("Почати заново?"),
				Text.Tr("Місія «{0}» почнеться з першого дня. Збережений поступ (день {1}) буде втрачено.", region.Name, _save!.Day),
				Text.Tr("Заново"),
				() =>
				{
					GameSession.Instance.RestartMission(region);
					UI.LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
				});
			return;
		}
		if (_save is not null)
		{
			_confirm.Ask(Text.Tr("Почати місію?"),
				Text.Tr("Збережена гра «{0}» (день {1}) пропаде: зберігається лише одна гра.", _save.Title, _save.Day),
				Text.Tr("Почати"),
				() => StartMission(region));
			return;
		}
		StartMission(region);
	}

	private void StartMission(RegionDef region)
	{
		GameSession.Instance.StartMission(region);
		UI.LoadingScreen.ChangeScene(GetTree(), GameSession.GameScene);
	}

	private void AskNewCampaign()
	{
		string message = Text.Tr("Кампанія почнеться спочатку: звільнені регіони, наука й нагороди пропадуть.");
		if (_save is { Kind: MissionKind.Campaign } save)
			message += "\n" + Text.Tr("Збережена місія «{0}» (день {1}) теж.", save.Title, save.Day);
		_confirm.Ask(Text.Tr("Нова кампанія?"), message, Text.Tr("Почати спочатку"), () =>
		{
			GameSession.Instance.StartNewCampaign();
			GetTree().ReloadCurrentScene();
		});
	}

	/// <summary>«Назад»: спершу закрити підтвердження чи меню «Грати», потім — у головне меню.</summary>
	public void GoBack()
	{
		if (_confirm.Visible)
			_confirm.Close();
		else if (_menuLayer.Visible)
			_menuLayer.Hide();
		else
			GetTree().ChangeSceneToFile(GameSession.MainMenuScene);
	}
}
