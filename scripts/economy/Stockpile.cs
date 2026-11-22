using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Запаси одного складу (Ратуші чи комори): свої товари й своя місткість на кожен товар.
/// Золота тут немає — воно в скарбниці міста (Stockpile).
/// </summary>
public sealed class Store
{
	private readonly Dictionary<ResourceType, int> _amounts = new();

	/// <summary>Скільки кожного товару вміщається (Ратуша — базова місткість, комора — її бонус).</summary>
	public int Cap { get; set; }

	/// <summary>Де стоїть склад: сюди ходять жителі.</summary>
	public Vector3 Position { get; set; }

	/// <summary>Склад лише для цього товару (стайня — коні); null — звичайний склад.</summary>
	public ResourceType? Only { get; set; }

	/// <summary>Товари, які звичайний склад не бере, бо для них є свої склади (коні — лише в стайні).</summary>
	public IReadOnlySet<ResourceType> Kept { get; set; } = new HashSet<ResourceType>();

	public bool Accepts(ResourceType resource) => Only is { } only ? resource == only : !Kept.Contains(resource);

	public int Get(ResourceType resource) => _amounts.GetValueOrDefault(resource);

	public IReadOnlyDictionary<ResourceType, int> Amounts => _amounts;

	public bool IsEmpty => _amounts.Values.All(v => v <= 0);

	/// <summary>Скільки ще цього товару влізе (переповнений після збереження склад — нуль).</summary>
	public int Free(ResourceType resource) => Accepts(resource) ? Math.Max(0, Cap - Get(resource)) : 0;

	/// <summary>Додає скільки влізе; повертає, скільки реально додано.</summary>
	public int Add(ResourceType resource, int amount)
	{
		int added = Math.Clamp(Free(resource), 0, Math.Max(0, amount));
		if (added > 0)
			_amounts[resource] = Get(resource) + added;
		return added;
	}

	/// <summary>Кладе понад місткість: те, що жителі несли, не має пропасти при збереженні.</summary>
	public void AddAll(ResourceType resource, int amount)
	{
		if (amount > 0)
			_amounts[resource] = Get(resource) + amount;
	}

	/// <summary>Забирає скільки є (до amount); повертає, скільки взято.</summary>
	public int Take(ResourceType resource, int amount)
	{
		int taken = Math.Clamp(Get(resource), 0, Math.Max(0, amount));
		if (taken > 0)
			_amounts[resource] = Get(resource) - taken;
		return taken;
	}

	public void Clear() => _amounts.Clear();

	/// <summary>Запаси зі збереження — як є, без обрізання місткістю.</summary>
	public void Restore(IReadOnlyDictionary<ResourceType, int> amounts)
	{
		_amounts.Clear();
		foreach (var (resource, amount) in amounts)
			_amounts[resource] = amount;
	}
}

/// <summary>
/// Запаси міста. Товари лежать по складах (Ратуша й комори, у кожного своя місткість), золото — у скарбниці
/// міста (до 9999). Гравець бачить суми по всіх складах; жителі ходять до конкретного складу: брати —
/// до найближчого, де товар є, класти — до найближчого, де є місце.
/// Миттєві оплати (купець, ринок) беруть зі складів по черзі: Ратуша, далі ближчі до неї.
/// Будівництво нічого не платить наперед: будівельники беруть матеріали зі складів по одному.
/// </summary>
public sealed class Stockpile
{
	private const int GoldCap = 9999;

	private readonly List<Store> _stores = new();
	// Товари, що прийшли, коли складу ще немає (старт до Ратуші): лягають на склад, щойно він з'явиться.
	private readonly Dictionary<ResourceType, int> _pending = new();
	private int _gold;

	/// <summary>Діючі склади в черзі оплати: Ратуша, далі ближчі до неї.</summary>
	public IReadOnlyList<Store> Stores => _stores;

	/// <summary>Загальна місткість на кожен товар — сума місткостей звичайних складів (без стаєнь).</summary>
	public int StorageCap => _stores.Where(s => s.Only is null).Sum(s => s.Cap);

	/// <summary>Скільки звичайних складів (Ратуша й комори, без стаєнь).</summary>
	public int GeneralStoreCount => _stores.Count(s => s.Only is null);

	/// <summary>
	/// Оновлює перелік діючих складів. Склад, що випав із переліку (знесено чи захоплено), втрачає
	/// свої товари — як у референсі (товари захопленого World.OnSiteCaptured віддає тому, хто взяв).
	/// Товари, що чекали складу, лягають на нові склади.
	/// </summary>
	public void SetStores(IEnumerable<Store> stores)
	{
		var next = stores.ToList();
		foreach (var lost in _stores.Except(next))
			lost.Clear();
		_stores.Clear();
		_stores.AddRange(next);

		if (_stores.Count == 0 || _pending.Count == 0)
			return;
		var pending = _pending.ToList();
		_pending.Clear();
		foreach (var (resource, amount) in pending)
			Add(resource, amount);
	}

	public bool IsActive(Store? store) => store is not null && _stores.Contains(store);

	public int Get(ResourceType resource) =>
		resource == ResourceType.Gold ? _gold : _stores.Sum(s => s.Get(resource)) + _pending.GetValueOrDefault(resource);

	public int Cap(ResourceType resource) =>
		resource == ResourceType.Gold ? GoldCap : _stores.Where(s => s.Accepts(resource)).Sum(s => s.Cap);

	/// <summary>Чи є склад, що бере цей товар (коні — лише стайня); золото — завжди.</summary>
	public bool HasStoreFor(ResourceType resource) => resource == ResourceType.Gold || _stores.Exists(s => s.Accepts(resource));

	/// <summary>Нікуди класти: на жодному складі немає місця для цього товару.</summary>
	public bool IsFull(ResourceType resource) =>
		resource == ResourceType.Gold ? _gold >= GoldCap : _stores.Count > 0 && _stores.All(s => s.Free(resource) == 0);

	/// <summary>Додає скільки влізе на склади по черзі (Ратуша першою); повертає, скільки реально додано.</summary>
	public int Add(ResourceType resource, int amount)
	{
		if (resource == ResourceType.Gold)
		{
			int gold = Math.Clamp(GoldCap - _gold, 0, amount);
			_gold += gold;
			return gold;
		}
		// Складу ще немає (чи немає такого, що бере цей товар, — коні до першої стайні): чекає, поки з'явиться.
		if (!_stores.Exists(s => s.Accepts(resource)))
		{
			_pending[resource] = _pending.GetValueOrDefault(resource) + amount;
			return amount;
		}

		int added = 0;
		foreach (var store in _stores)
			added += store.Add(resource, amount - added);
		return added;
	}

	/// <summary>Кладе на конкретний склад (якщо він ще діє); золото — у скарбницю. Повертає, скільки покладено.</summary>
	public int Put(Store store, ResourceType resource, int amount) =>
		resource == ResourceType.Gold ? Add(resource, amount)
		: IsActive(store) ? store.Add(resource, amount)
		: 0;

	/// <summary>
	/// Бере з конкретного складу (якщо він ще діє); золото — зі скарбниці. Товар, що чекає свого складу
	/// (коні до першої стайні), видається на будь-якому. Повертає, скільки взято.
	/// </summary>
	public int Take(Store store, ResourceType resource, int amount)
	{
		if (resource == ResourceType.Gold)
		{
			int gold = Math.Clamp(_gold, 0, amount);
			_gold -= gold;
			return gold;
		}
		if (!IsActive(store))
			return 0;
		int taken = store.Take(resource, amount);
		int fromPending = Math.Clamp(_pending.GetValueOrDefault(resource), 0, Math.Max(0, amount - taken));
		if (fromPending > 0)
			_pending[resource] -= fromPending;
		return taken + fromPending;
	}

	/// <summary>
	/// Повертає на склади те, що житель ніс, коли справу скинули: на найближчі до нього склади з місцем.
	/// Що ніде не влізло — пропадає (як і коли склад повний).
	/// </summary>
	public void Return(Vector3 near, ResourceType resource, int amount)
	{
		if (resource == ResourceType.Gold || _stores.Count == 0)
		{
			Add(resource, amount);
			return;
		}
		while (amount > 0 && NearestWithSpace(near, resource) is { } store)
			amount -= store.Add(resource, amount);
	}

	public bool CanAfford(IReadOnlyDictionary<ResourceType, int> cost) =>
		cost.All(kv => Get(kv.Key) >= kv.Value);

	/// <summary>Чого бракує до ціни: «Камінь 2, Сталь 1» (порожньо, якщо всього досить).</summary>
	public string Missing(IReadOnlyDictionary<ResourceType, int> cost) =>
		string.Join(", ", cost.Where(kv => Get(kv.Key) < kv.Value).Select(kv => $"{ResourceInfo.DisplayName(kv.Key)} {kv.Value - Get(kv.Key)}"));

	/// <summary>Чого бракує найбільше (у частках від потрібного) — його значок над будівлею; null — усього вистачає.</summary>
	public ResourceType? FirstMissing(IReadOnlyDictionary<ResourceType, int> cost)
	{
		ResourceType? worst = null;
		float worstShare = 1f;
		foreach (var (resource, amount) in cost)
		{
			float share = amount <= 0 ? 1f : Math.Min(Get(resource), amount) / (float)amount;
			if (share < worstShare)
			{
				worst = resource;
				worstShare = share;
			}
		}
		return worst;
	}

	/// <summary>Бере скільки є (до amount) зі складів по черзі, як оплата; повертає, скільки взято.</summary>
	public int TakeUpTo(ResourceType resource, int amount)
	{
		int taken = Math.Min(amount, Get(resource));
		if (taken > 0)
			Pay(new Dictionary<ResourceType, int> { [resource] = taken });
		return taken;
	}

	/// <summary>Миттєва оплата: бере зі складів по черзі — Ратуша, далі ближчі до неї. Перевіряти CanAfford — до виклику.</summary>
	public void Pay(IReadOnlyDictionary<ResourceType, int> cost)
	{
		foreach (var (resource, amount) in cost)
		{
			if (resource == ResourceType.Gold)
			{
				_gold -= amount;
				continue;
			}

			int fromPending = Math.Min(amount, _pending.GetValueOrDefault(resource));
			if (fromPending > 0)
				_pending[resource] -= fromPending;
			int left = amount - fromPending;
			foreach (var store in _stores)
				left -= store.Take(resource, left);
		}
	}

	public Store? Nearest(Vector3 position) => _stores.MinBy(s => s.Position.DistanceSquaredTo(position));

	/// <summary>Найближчий склад, де цей товар є.</summary>
	public Store? NearestWith(Vector3 position, ResourceType resource) =>
		_stores.Where(s => s.Get(resource) > 0).MinBy(s => s.Position.DistanceSquaredTo(position));

	/// <summary>Найближчий склад, куди цей товар ще влазить.</summary>
	public Store? NearestWithSpace(Vector3 position, ResourceType resource) =>
		_stores.Where(s => s.Free(resource) > 0).MinBy(s => s.Position.DistanceSquaredTo(position));

	/// <summary>
	/// Куди йти по сировину: найближчий склад, де є все потрібне; якщо такого немає — найближчий, де є
	/// хоч щось (решту житель візьме на наступному складі). Золото — зі скарбниці, тож не важить.
	/// </summary>
	public Store? NearestFor(Vector3 position, IReadOnlyDictionary<ResourceType, int> needs)
	{
		var goods = needs.Where(kv => kv.Key != ResourceType.Gold && kv.Value > 0).ToList();
		if (goods.Count == 0)
			return Nearest(position);
		int Have(Store s, ResourceType r) => s.Get(r) + _pending.GetValueOrDefault(r);
		return _stores.Where(s => goods.All(kv => Have(s, kv.Key) >= kv.Value)).MinBy(s => s.Position.DistanceSquaredTo(position))
			?? _stores.Where(s => goods.Any(kv => Have(s, kv.Key) > 0)).MinBy(s => s.Position.DistanceSquaredTo(position));
	}

	/// <summary>Перед відновленням збереження: порожньо, жодного складу.</summary>
	public void Clear()
	{
		foreach (var store in _stores)
			store.Clear();
		_stores.Clear();
		_pending.Clear();
		_gold = 0;
	}

	/// <summary>
	/// Скарбниця зі збереження: золото. Інші товари тут — зі збереження старого формату (один спільний
	/// склад) — кладуться в перший склад (Ратушу) понад місткість, щоб нічого не пропало.
	/// Склади вже мають бути задані (SetStores), їхні власні запаси відновлює кожна будівля.
	/// </summary>
	public void Restore(IReadOnlyDictionary<ResourceType, int> amounts)
	{
		_pending.Clear();
		_gold = amounts.GetValueOrDefault(ResourceType.Gold);
		foreach (var (resource, amount) in amounts.Where(kv => kv.Key != ResourceType.Gold && kv.Value > 0))
		{
			if (_stores.Find(s => s.Accepts(resource)) is { } store)
				store.AddAll(resource, amount);
			else
				_pending[resource] = _pending.GetValueOrDefault(resource) + amount;
		}
	}

	/// <summary>Скарбниця для збереження: золото й товари, що ще чекають складу.</summary>
	public SortedDictionary<ResourceType, int> Treasury()
	{
		var treasury = new SortedDictionary<ResourceType, int>(_pending.Where(kv => kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value));
		if (_gold != 0)
			treasury[ResourceType.Gold] = _gold;
		return treasury;
	}
}
