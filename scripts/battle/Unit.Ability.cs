using System.Linq;
using Godot;
using KingdomOfCossacks.Audio;

namespace KingdomOfCossacks.Battle;

/// <summary>
/// Характерник: особливе вміння «морок» і шабля впритул. Морок — кілька секунд невидимий: вороги губять його
/// з прицілу й не беруть у пару, вежі не стріляють; удар чи постріл морок знімає. Кнопка дії в Контролі (Q на ПК),
/// а ШІ вмикає сам, коли в нього цілиться двоє й більше чи коли поранений. «Заговорений від куль» — у Bullet.
/// </summary>
public partial class Unit
{
	/// <summary>ШІ вмикає вміння, коли здоров'я менше за цю частку.</summary>
	private const float AiAbilityHealth = 0.6f;

	private float _abilityLeft;
	private float _abilityCooldown;

	/// <summary>Під мороком: вороги його не бачать.</summary>
	public bool IsHidden => _abilityLeft > 0f;

	public bool HasAbility => Stats.Ability is not null;

	/// <summary>Скільки секунд до наступного вміння (0 — готове).</summary>
	public float AbilityCooldownLeft => Mathf.Max(_abilityCooldown, 0f);

	public bool CanUseAbility => HasAbility && IsAlive && _abilityCooldown <= 0f;

	/// <summary>Вмикає вміння. false — немає чи ще не готове.</summary>
	public bool UseAbility()
	{
		if (!CanUseAbility)
			return false;
		_abilityCooldown = Stats.AbilityCooldown;
		if (Stats.Ability == "morok")
		{
			_abilityLeft = Stats.AbilitySeconds;
			_view.Ghost = true;
			_view.Cast();
			// Хто цілився в нього — губить ціль.
			foreach (var enemy in _battle.Units)
			{
				if (enemy.Target == this)
					enemy.Target = null;
			}
		}
		return true;
	}

	private void TickAbility(float dt)
	{
		_abilityCooldown -= dt;
		if (_abilityLeft <= 0f)
			return;
		_abilityLeft -= dt;
		if (_abilityLeft <= 0f)
			EndMorok();
	}

	/// <summary>Морок спадає: час вийшов або сам ударив чи вистрілив.</summary>
	private void EndMorok()
	{
		_abilityLeft = 0f;
		_view.Ghost = false;
	}

	/// <summary>ШІ: морок, коли в нього цілиться двоє й більше або він поранений.</summary>
	private void TryAiAbility()
	{
		if (!CanUseAbility || Target is null)
			return;
		int aiming = 0;
		var units = _battle.Units;
		for (int i = 0; i < units.Count; i++)
		{
			if (units[i].Target == this && units[i].Team != Team)
				aiming++;
		}
		if (aiming >= 2 || Hp < Stats.MaxHp * AiAbilityHealth)
			UseAbility();
	}

	/// <summary>
	/// ШІ під мороком не стріляє (постріл зняв би морок), а підкрадається впритул і рубає шаблею.
	/// Шаблі немає — просто чекає, поки морок спаде.
	/// </summary>
	private void EngageHidden(Unit target, float dt)
	{
		if (Stats.MeleeRange <= 0f)
			return;
		var toTarget = Flat(target.GlobalPosition - GlobalPosition);
		float distance = toTarget.Length();
		if (distance < 0.01f)
			return;
		var direction = toTarget / distance;
		TurnTowards(direction, dt);
		if (distance > Stats.MeleeRange + target.HitRadius)
		{
			if (!Move(direction, dt))
				ChaseByPath(target, dt);
			return;
		}
		if (_reload <= 0)
			Slash(target);
	}

	/// <summary>Чи достає шабля стрільця до цілі (характерник рубає впритул замість пострілу).</summary>
	private bool InSabreReach(Unit target) =>
		Stats.MeleeRange > 0f && FlatDistance(target.GlobalPosition) <= Stats.MeleeRange + target.HitRadius;

	/// <summary>Удар шаблею стрільця (характерник): шкода шаблі, а не кулі.</summary>
	private void Slash(Unit target)
	{
		StartReload(melee: true);
		AudioManager.Play(Sound.Sword, GlobalPosition);
		target.TakeDamage(Stats.MeleeDamage * DamageMultiplier * Stats.BonusAgainst(target.Stats));
	}

	/// <summary>Гравець ударив упритул: найближчий ворог у бік удару на відстані шаблі; нікого — null.</summary>
	private Unit? SabreTarget(Vector3 aim) => _battle.Units
		.Where(u => u.Team != Team && u.IsAlive && InSabreReach(u)
			&& Flat(u.GlobalPosition - GlobalPosition).Normalized().Dot(aim) > 0.3f)
		.OrderBy(u => FlatDistance(u.GlobalPosition))
		.FirstOrDefault();
}
