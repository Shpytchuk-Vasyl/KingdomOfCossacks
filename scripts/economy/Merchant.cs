using System.Collections.Generic;
using Godot;

namespace KingdomOfCossacks.Economy;

/// <summary>
/// Мандрівний купець. Приїздить раз на кілька днів і привозить обмежений запас товарів
/// та обмежений попит. Ціни фіксовані, однакові на купівлю й продаж; кожна угода — 1 одиниця.
/// </summary>
public sealed class Merchant
{
	private readonly MerchantDef _def;
	private readonly Dictionary<ResourceType, int> _supply = new();
	private readonly Dictionary<ResourceType, int> _demand = new();
	private float _nextArrivalDay;
	private float _leaveDay;

	public Merchant(MerchantDef def)
	{
		_def = def;
		_nextArrivalDay = def.FirstDay;
	}

	public bool IsPresent { get; private set; }
	public float NextArrivalDay => _nextArrivalDay;
	public float LeaveDay => _leaveDay;
	public IEnumerable<ResourceType> Goods => _def.ParsedGoods.Keys;

	public int Price(ResourceType resource) => _def.ParsedGoods[resource].Price;
	public int Supply(ResourceType resource) => _supply.GetValueOrDefault(resource);
	public int Demand(ResourceType resource) => _demand.GetValueOrDefault(resource);

	/// <summary>Повертає true, якщо купець щойно приїхав або поїхав. volume — обсяг торгівлі за рівнем Ратуші: у стільки разів більше привозить і купує.</summary>
	public bool Update(float day, float volume = 1f)
	{
		if (!IsPresent && day >= _nextArrivalDay)
		{
			IsPresent = true;
			_leaveDay = day + _def.StayDays;
			Restock(volume);
			return true;
		}

		if (IsPresent && day >= _leaveDay)
		{
			IsPresent = false;
			_nextArrivalDay = day + (float)GD.RandRange(_def.IntervalMin, _def.IntervalMax);
			return true;
		}
		return false;
	}

	public bool TryBuy(Stockpile stock, ResourceType resource, out string reason)
	{
		int price = Price(resource);
		reason = Supply(resource) <= 0 ? Text.Tr("Купець більше не має цього товару")
			: stock.Get(ResourceType.Gold) < price ? Text.Tr("Не вистачає золота")
			: !stock.HasStoreFor(resource) ? Text.Tr("Немає де тримати: коням потрібна стайня")
			: stock.IsFull(resource) ? Text.Tr("Склад повний")
			: "";
		if (reason != "")
			return false;

		if (_supply[resource] < Unlimited)
			_supply[resource]--;
		stock.Pay(new Dictionary<ResourceType, int> { [ResourceType.Gold] = price });
		stock.Add(resource, 1);
		return true;
	}

	public bool TrySell(Stockpile stock, ResourceType resource, out string reason)
	{
		reason = Demand(resource) <= 0 ? Text.Tr("Купцеві це більше не потрібно")
			: stock.Get(resource) <= 0 ? Text.Tr("Немає на складі")
			: "";
		if (reason != "")
			return false;

		if (_demand[resource] < Unlimited)
			_demand[resource]--;
		stock.Pay(new Dictionary<ResourceType, int> { [resource] = 1 });
		stock.Add(ResourceType.Gold, Price(resource));
		return true;
	}

	public Campaign.MerchantSave Save() => new()
	{
		IsPresent = IsPresent,
		NextArrivalDay = _nextArrivalDay,
		LeaveDay = _leaveDay,
		Supply = new SortedDictionary<ResourceType, int>(_supply),
		Demand = new SortedDictionary<ResourceType, int>(_demand),
	};

	public void Restore(Campaign.MerchantSave save)
	{
		IsPresent = save.IsPresent;
		_nextArrivalDay = save.NextArrivalDay;
		_leaveDay = save.LeaveDay;
		_supply.Clear();
		_demand.Clear();
		foreach (var (resource, amount) in save.Supply)
			_supply[resource] = amount;
		foreach (var (resource, amount) in save.Demand)
			_demand[resource] = amount;
	}

	/// <summary>Стільки «одиниць» означає «без обмежень» (питний мед купець бере скільки завгодно) — supply чи demand −1 у балансі.</summary>
	public const int Unlimited = 9999;

	private void Restock(float volume)
	{
		foreach (var (resource, good) in _def.ParsedGoods)
		{
			int supply = Mathf.RoundToInt(good.Supply * volume), demand = Mathf.RoundToInt(good.Demand * volume);
			_supply[resource] = good.Supply < 0 ? Unlimited : supply == 0 ? 0 : GD.RandRange((supply + 1) / 2, supply);
			_demand[resource] = good.Demand < 0 ? Unlimited : demand == 0 ? 0 : GD.RandRange((demand + 1) / 2, demand);
		}
	}
}
