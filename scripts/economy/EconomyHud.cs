using System.Linq;
using Godot;
using KingdomOfCossacks.UI;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Інтерфейс міста в дусі референсу: екран майже порожній, лише чотири кути
/// (день і погода · настрій і жителі · швидкість · меню) і смужка-підказка знизу.
/// Тап по землі — хрест дій під пальцем; з нього — картка будівництва, торгівля, військо, книга.
/// </summary>
public partial class EconomyHud : CanvasLayer, IBackHandler
{
	private const float CornerIcon = 34f;

	private Colony _colony = null!;
	private ColonyControls _controls = null!;
	private SafeAreaRoot _root = null!;
	private Label _message = null!;
	private float _messageTimer;

	private Label _day = null!;
	private TextureRect _weather = null!;
	private Button _merchant = null!;
	private Button _goals = null!;
	private TextureRect _mood = null!;
	private Label _moodValue = null!;
	private Control _idle = null!;
	private Label _idleValue = null!;
	private Control _homeless = null!;
	private Label _homelessValue = null!;
	private Label _population = null!;
	private Button _status = null!;
	private HBoxContainer _statusRow = null!;
	private Button _speed = null!;
	private Advisor _advisor = null!;
	private Control _bottomCorners = null!;
	private PanelContainer _hintBar = null!;
	private Label _hint = null!;
	private Button _hintConfirm = null!;
	private Button _hintCancel = null!;
	private Button _hintShowFight = null!;
	private Button _hintControl = null!;
	/// <summary>Бій, про який зараз смужка (кнопки «Показати бій» і «Керувати»).</summary>
	private Battle.Fight? _hintFight;

	/// <summary>Відкрите вікно (хрест, картка, книга…); одне за раз.</summary>
	private Control? _popup;
	private string? _popupHint;
	private ulong _explainUntilMs;
	private string _explain = "";

	/// <summary>Відкрита смуга будівництва: тап повз неї лише закриває її (ColonyControls), а не діє на карті.</summary>
	public bool IsBuildPickerOpen => _popup is BuildPicker;

	/// <summary>Будівля, чия панель зараз відкрита.</summary>
	private Building? _panelFor;

	public void Setup(Colony colony, ColonyControls controls)
	{
		_colony = colony;
		_controls = controls;
	}

	public override void _Ready()
	{
		// Над панелями цілей (шар 2) і джойстиками (3): вікна міста мають бути зверху.
		Layer = 4;
		AddToGroup(IBackHandler.Group);
		_root = new SafeAreaRoot();
		AddChild(_root);

		_message = new Label();
		_message.AddThemeFontSizeOverride("font_size", 20);
		_message.HorizontalAlignment = HorizontalAlignment.Center;
		_message.AutowrapMode = TextServer.AutowrapMode.WordSmart;
		_root.AddChild(_message);
		_message.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);
		_message.OffsetTop = 70;
		_message.OffsetLeft = 200;
		_message.OffsetRight = -200;

		BuildTopLeft();
		BuildTopRight();
		BuildBottom();
		_colony.Battlefield.FightEngaged += OnFightEngaged;
	}

	public override void _Process(double delta)
	{
		// Повідомлення зникає за реальним часом, а не ігровим.
		_messageTimer -= (float)(delta / Engine.TimeScale);
		if (_messageTimer <= 0)
			_message.Text = "";

		UpdateCorners();
		UpdateHint();
		UpdateBuildingPanel();
		// Поки гравець веде воїна, нижні кути лише заважають джойстикам.
		_bottomCorners.Visible = _colony.Battlefield.LocalControl.Controlled is null;
	}

	/// <summary>Навчання порадниці — для збереження місії.</summary>
	public Campaign.AdvisorSave AdvisorProgress() => _advisor.Progress();

	public void RestoreAdvisor(Campaign.AdvisorSave save) => _advisor.Restore(save);

	public void ShowMessage(string text, float seconds = 3f)
	{
		GD.Print($"[повідомлення] {text}");
		_message.Text = text;
		_messageTimer = seconds;
	}

	// ── Смужка-підказка ────────────────────────────────────────────────────────

	/// <summary>Пояснити щось у смужці на кілька секунд (чому дія недоступна).</summary>
	public void Explain(string text, float seconds = 4f)
	{
		_explain = text;
		_explainUntilMs = Time.GetTicksMsec() + (ulong)(seconds * 1000);
	}

	private void UpdateHint()
	{
		var placing = _controls.Placing;
		bool canPlace = _controls.CanPlaceHere(out string why);
		bool explaining = Time.GetTicksMsec() < _explainUntilMs;
		// Бій своїх — смужка каже, де він, і дає дві кнопки: глянути й узяти воїна (не треба влучати в цятку).
		_hintFight = explaining || _popupHint is not null || placing is not null ? null : _colony.Battlefield.FightOf(_colony.Team);
		string text = explaining ? _explain
			: _popupHint is { } popupHint ? popupHint
			: placing is not null && !canPlace ? $"{placing.Name}: {why}"
			: placing is not null ? Text.Tr("{0}: потягніть пальцем на місце й натисніть ✓", placing.Name)
			: _hintFight?.Site is Building site ? Text.Tr("Бій біля «{0}»!", site.LevelDef.Name)
			: _colony.HasStalledSites ? Text.Tr("Будівництво стоїть: усі жителі зайняті — зніміть когось із роботи")
			: _controls.Selected is { } selected && IsInstanceValid(selected) ? selected.LevelDef.Name
			: Text.Tr("Торкніться землі — меню дій");
		_hint.Text = text;
		_hintShowFight.Visible = _hintFight is not null;
		_hintControl.Visible = _hintFight is not null;
		_hintCancel.Visible = placing is not null && placing.Id != BuildingIds.GuildHall;
		_hintConfirm.Visible = placing is not null;
		// Тьмяна ✓ — тут не можна; натиск усе одно пояснить чому.
		_hintConfirm.Modulate = canPlace ? Widgets.Gold : new Color(1, 1, 1, 0.45f);
	}

	/// <summary>Почали битися свої — ріг і напис угорі, щоб бій не минув повз гравця, що дивиться деінде.</summary>
	private void OnFightEngaged(Building site)
	{
		var battlefield = _colony.Battlefield;
		if (battlefield.LocalControl.Controlled is not null || battlefield.FightAt(site) is not { } fight
			|| !fight.All.Any(u => u.Team == _colony.Team))
			return;
		Audio.AudioManager.Play(Audio.Sound.Horn);
		ShowMessage(Text.Tr("Бій біля «{0}»! Внизу — «Показати бій» і «Керувати»", site.LevelDef.Name), 5f);
	}

	/// <summary>«Показати бій»: камера летить до будівлі, за яку б'ються.</summary>
	private void ShowFight()
	{
		if (_hintFight is { } fight && _colony.Battlefield.Fights.Contains(fight))
			_colony.Camera.Target = fight.Site.GlobalPosition;
	}

	/// <summary>«Керувати»: найближчий до бою свій воїн — під керування гравця.</summary>
	private void ControlInFight()
	{
		if (_hintFight is not { } fight || !_colony.Battlefield.Fights.Contains(fight) || !_colony.Battlefield.LocalControl.TakeControlInFight(fight))
			Explain(Text.Tr("Своїх воїнів у цьому бою вже немає"));
	}

	private void ConfirmPlacing()
	{
		if (!_controls.CanPlaceHere(out string why))
		{
			Explain(why);
			return;
		}
		_controls.ConfirmPlacing();
	}
}
