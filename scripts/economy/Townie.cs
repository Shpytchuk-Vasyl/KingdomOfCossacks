using System;
using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Житель-чоловік. Без роботи тиняється біля дому; будівельник бере матеріали на найближчому складі,
/// де вони є (немає — майданчик чекає), несе на майданчик і будує; працівник бере сировину на найближчому складі, де вона є
/// (чого там бракує — на наступному), за потреби воду, працює й відносить продукт на найближчий склад
/// з місцем. Перед роботою може застрайкувати, якщо місто нещасливе.
/// </summary>
public partial class Townie : Walker
{
	private const float BuildTick = 0.5f;

	public Building? Home { get; set; }
	public Building? Job { get; private set; }
	public bool IsFree => Job is null;
	public bool IsStriking { get; private set; }
	/// <summary>
	/// Чому цей працівник зараз стоїть; Kind None — працює. Ставиться, коли крок не вдався (склад повний, бракує
	/// сировини…), і скидається на початку кожного кроку (Think): заблокований перевіряє умову знову за пару секунд, тож
	/// причина триває, лише поки умова справді є. Будівля показує першу з причин своїх працівників (Building.Warning).
	/// </summary>
	public Holdup Holdup { get; private set; }

	private ProductionDef? _production;
	// Матеріал, який будівельник узявся донести (ще на складі або вже в руках).
	private ResourceType? _deliveryItem;
	// Сировина, яку працівник уже взяв (може збирати з кількох складів по черзі).
	private readonly Dictionary<ResourceType, int> _inputs = new();
	private ResourceType? _carry;
	private int _carryAmount;
	private bool _hasInputs;
	private bool _hasWater;

	// Колір капсули — лише коли моделі з файлу немає.
	private StandardMaterial3D? _bodyMaterial;
	private Visual.CarryProp? _carryProp;
	// «Бунт!» над головою — лише на час бунту: жителів сотні, а Label3D тримає власну сітку тексту.
	private Label3D? _strikeLabel;
	// Модель з файлу; null — збирається кодом (капсула кольору роботи).
	private Visual.Actor? _actor;

	public override void _Ready()
	{
		_actor = Visual.ModelLibrary.Character("townie");
		if (_actor is not null)
			AddChild(_actor);
		else
		{
			_bodyMaterial = new StandardMaterial3D();
			AddChild(new MeshInstance3D
			{
				Mesh = new CapsuleMesh { Radius = 0.22f, Height = 1.1f },
				Position = Vector3.Up * 0.55f,
				MaterialOverride = _bodyMaterial,
			});
			Visual.LowPoly.Head(this, 1.2f, "straw");
		}

		_carryProp = AddCarry(_actor is not null);
		UpdateColor();
	}

	/// <summary>Бунт почався чи скінчився: напис «Бунт!» є лише на цей час.</summary>
	internal void SetStriking(bool striking)
	{
		IsStriking = striking;
		if (striking && _strikeLabel is null)
		{
			_strikeLabel = new Label3D
			{
				Text = Text.Tr("Бунт!"),
				Position = Vector3.Up * (_actor is null ? 1.9f : 1.2f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 40,
				OutlineSize = 10,
				Modulate = new Color(1f, 0.35f, 0.3f),
				NoDepthTest = true,
			};
			AddChild(_strikeLabel);
		}
		else if (!striking && _strikeLabel is not null)
		{
			_strikeLabel.QueueFree();
			_strikeLabel = null;
		}
	}

	/// <summary>
	/// Скільки секунд майданчики не беруть цього вільного жителя самі: гравець зняв його з будівництва, коли
	/// інших вільних рук не було, — хай гравець встигне поставити його, куди треба. Сам гравець може призначити одразу.
	/// </summary>
	public float BuildHoldLeft { get; private set; }

	public bool IsFreeForBuilding => IsFree && BuildHoldLeft <= 0f;

	public void HoldFromBuilding(float seconds) => BuildHoldLeft = seconds;

	/// <summary>Скільки секунд після бунту житель ще не бунтує знову.</summary>
	private float _strikeRestLeft;

	public override void Tick(double delta)
	{
		if (Sim.Stalled || Removed)
			return;
		if (BuildHoldLeft > 0f)
			BuildHoldLeft -= Sim.Delta(delta);
		if (_strikeRestLeft > 0f)
			_strikeRestLeft -= Sim.Delta(delta);
		base.Tick(delta);
	}

	public void AssignJob(Building? job)
	{
		BuildHoldLeft = 0f;
		ResetTask();
		Job = job;
		_production = null;
		UpdateColor();
	}

	protected override void Think()
	{
		Pose("idle");
		Holdup = default;
		if (Job is null)
			Wander();
		else if (Job.State == BuildingState.Construction)
			ThinkBuilder(Job);
		else if (Job.LevelDef.Productions.Count > 0)
			ThinkWorker(Job);
		else
			Wait(1f, null);
	}

	private void Wander()
	{
		var anchor = Home ?? Colony.GuildHall;
		if (anchor is null)
		{
			Wait(1f, null);
			return;
		}

		var offset = new Vector3((float)GD.RandRange(-3.0, 3.0), 0, (float)GD.RandRange(-3.0, 3.0));
		var destination = Colony.Map.Ground(anchor.GlobalPosition + offset);
		if (!Colony.Map.IsWalkable(Colony.Map.WorldToTile(destination)))
		{
			Wait(0.5f, null);
			return;
		}

		GoTo(destination, () => Wait((float)GD.RandRange(1.0, 3.0), null));
	}

	/// <summary>
	/// Що житель зараз тримає і куди воно має повернутися, якщо справу скинуть: недонесений матеріал —
	/// у чергу майданчика, сировина й здобуте — на склад. Нічого не змінює (так рахує й збереження).
	/// </summary>
	public void CollectHoldings(Action<ResourceType, int> toStock, Action<Building, ResourceType> toSite)
	{
		if (_deliveryItem is { } item && Job?.State == BuildingState.Construction)
		{
			// Матеріал знову в черзі майданчика, а взятий зі складу — назад на склад.
			toSite(Job, item);
			if (_carry is not null)
				toStock(item, 1);
		}
		else if (_inputs.Count > 0)
		{
			foreach (var (resource, amount) in _inputs)
				toStock(resource, amount);
		}
		else if (_carry is { } goods && _carryAmount > 0)
			toStock(goods, _carryAmount);
	}

	private void ResetTask()
	{
		ClearTask();
		Holdup = default;
		SetStriking(false);

		CollectHoldings((resource, amount) => Colony.Stock.Return(GlobalPosition, resource, amount), (site, item) => site.ReturnDeliveryItem(item));
		_deliveryItem = null;
		_inputs.Clear();
		_hasInputs = false;
		_hasWater = false;
		SetCarry(null, 0);
	}

	private void SetCarry(ResourceType? resource, int amount)
	{
		_carry = resource;
		_carryAmount = amount;
		if (_carryProp is null)
			return;

		_carryProp.Carry(resource is { } r ? UI.Icons.IdOf(r) : null);
		if (_actor is not null)
			_actor.Moving = resource is null ? "walk" : "carry";
	}

	/// <summary>Кліп, поки житель стоїть: робота (рубає, копає) чи спочинок.</summary>
	private void Pose(string clip)
	{
		if (_actor is not null)
			_actor.Still = clip;
	}

	private void UpdateColor()
	{
		if (_bodyMaterial is null)
			return;

		_bodyMaterial.AlbedoColor = Job switch
		{
			null => new Color(0.7f, 0.7f, 0.7f),
			{ State: BuildingState.Construction } => new Color(1f, 0.6f, 0.1f),
			_ => new Color(Job.Def.ColorHex).Lightened(0.2f),
		};
	}
}
