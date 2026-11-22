# Новий воїн

Як додати новий тип воїна, свого чи коронного: характеристики, хто його навчає, сцена з моделлю й анімаціями,
списки інтерфейсу, поведінка в бою, штучний суперник і тексти. Зразок — характерник `kharakternyk`: свій воїн
з особливим умінням, навчається в Курені, сідає в чайку.

## Перед початком

Прочитай [Військо](../game-design/military.md) (ролі, хто кого б'є) і [Код бою](../architecture/battle.md).

Виріши:

- **id** — англійською, `snake_case`. Він пишеться в збереження (`UnitSave.Type`) і є назвою файлу сцени, тож
  пізніше його не міняють;
- **чий** воїн: наш (навчає будівля гравця) чи коронний (наймає застава);
- **роль**: `soldier` (б'ється) чи `kobzar` (не стріляє, підтримує своїх і переконує ворогів);
- суша чи вода, стрілець, рубака чи гармата; чи сідає в чайку; чи має вміння;
- чи вистачить наявних полів, чи потрібна нова поведінка в коді (крок 7).

## Кроки

1. **Характеристики.** `data/balance/economy.json` → `military.units.<id>`:

   ```jsonc
   "kharakternyk": { "name": "Характерник", "role": "soldier", "max_hp": 175, "damage": 30, "range": 6, "reload_time": 2, "move_speed": 2.3, "bullet_speed": 18, "ai_spread_degrees": 4,
                "structure_multiplier": 0.5, "boat_slots": 1, "bullet_ward": 0.5, "melee_range": 1.2, "melee_damage": 40,
                "ability": "morok", "ability_seconds": 4, "ability_cooldown": 20 },
   ```

   Поля — `UnitDef` у `scripts/economy/BalanceData.cs`: `name`, `role`, `domain` (`land` / `water`), `max_hp`,
   `damage`, `range`, `reload_time`, `move_speed`, `bullet_speed`, `ai_spread_degrees`, `melee`, `artillery`,
   `splash_radius`, `structure_multiplier`, `bonus_vs` (множник шкоди проти типів), `volley`, `capacity` (місця
   на чайці), `boat_slots` (скільки місць займає; 0 — не сідає), `steer_by_movement`, `turn_speed`, `aim_arc`,
   `bullet_ward`, `melee_range`, `melee_damage`, `ability`, `ability_seconds`, `ability_cooldown`. Основні числа
   (`name`, `role`, `max_hp`, `damage`, `range`, `reload_time`, `move_speed`, `bullet_speed`, `ai_spread_degrees`)
   обов'язкові (`[JsonRequired]`); пропущене інше поле бере типове значення з C# (`structure_multiplier` 0,25,
   `volley` 1…). Опис кожного поля — в `economy.schema.json` (`definitions.unit`).

   Контри — у чужих `bonus_vs`: хто має бити нового воїна сильніше, тому допиши `"<id>": 2`. Здоров'я при появі
   множиться на силу рівня будівлі-дому (`military.cossack_strength` / `royal_strength`), крім ролі `kobzar`.

2. **Хто навчає.** Свій воїн — рецепт у рівні будівлі (Табір, Корчма, Верф):

   ```jsonc
   { "inputs": { "weapons": 1, "bread": 2, "mead": 1, "gold": 20 }, "unit": "kharakternyk", "max_per_home": 1, "amount": 1, "work_seconds": 30 }
   ```

   У цього рівня має бути `garrison` > 0: будівля вчить, лише поки в залозі є місце (`Colony.HasGarrisonRoom`),
   а `max_per_home` обмежує, скільки таких на будівлю (`Colony.HasRoomFor`). Коронного воїна наймають застави
   за вагами `royal.recruit` у балансі й у місіях (з того самого набору складається й похід короля). Готовий загін
   на старті місії чи тест-карти — `army`.

3. **Id у коді.** `scripts/core/Ids.cs` → `UnitIds`: константа й запис у `All` (його звіряє
   `DataIntegrityTest.IdsUsedInCodeExist`). Свій воїн — ще й у `Ours`: за цим списком і в його порядку воїнів
   показують панель війська (`ArmyPanel`), вибір загону для нападу (`BuildingPanel.Send`), і лише їх посилає
   в бій бот тест-карт (`AutoCommander`).

4. **Значок.** `assets/icons/<id>.svg` (білий на прозорому, з game-icons.net; рядок у `assets/icons/CREDITS.md`;
   імпорт `svg/scale=0.25`) і гілка в `Icons.IdOfUnit` (`scripts/ui/Icons.cs`). Без гілки воїн отримує корону —
   і `ThemeTest.EveryResourceAndUnitHasAnIcon` цього не помітить, бо корона є.

5. **Сцена.** `scenes/units/<id>.tscn` — успадкована від `scenes/units/unit_view.tscn`, зі станами `still`,
   `moving`, `die` і дією; для вигляду від першої особи — `scenes/units/first_person/<id>.tscn` (немає — без зброї
   в кадрі). Як зібрати — [Нова модель](add-a-model.md), розділ «Воїн». Без сцени гра покаже лише кільце й смужку
   здоров'я з попередженням у лозі.

6. **Чайка.** Якщо `boat_slots` > 0:
   - id у `Battlefield.SeatOrder` (`scripts/military/Battlefield.Transport.cs`): спершу ті, хто займає одне місце;
   - рядок у `scenes/ui/chaika_panel.tscn` — вузли `<Назва>Icon`, `<Назва>Label`, `<Назва>Minus`, `<Назва>Plus`
     з унікальними іменами — і гілка в `ChaikaPanel.Row` (`scripts/ui/ChaikaPanel.cs`). Без гілки новий воїн
     потрапить у рядок гармаша.

7. **Поведінка в бою.** Наявні поля вже дають: підтримку й переконання (`role: kobzar`), рукопашну (`melee`),
   гармату з ураженням по площі (`artillery`, `splash_radius`), воду (`domain: water`), захист від куль
   (`bullet_ward`), шаблю впритул у стрільця (`melee_range`). Нове — це:
   - поле в `UnitDef` (`BalanceData.cs`), у `UnitStats` (`scripts/battle/UnitStats.cs`) і в `UnitDef.ToStats`, опис —
     в `economy.schema.json` (`definitions.unit`);
   - логіка: вибір цілі й рух — `scripts/battle/Unit.Ai.cs`, пари й облога — `Fight*.cs`, влучання — `Bullet.cs`;
   - нове вміння: гілка в `Unit.UseAbility` і, якщо ШІ має вмикати його сам, у `TryAiAbility`
     (`scripts/battle/Unit.Ability.cs`); назва для кнопки — `LocalControl.AbilityName`
     (`scripts/military/LocalControl.cs`); значок — `assets/icons/<вміння>.svg`; назва вміння — в `enum` поля
     `ability` в `economy.schema.json`. Рядок `ability` звіряє лише схема в редакторі, а тест — ні: одруківка дасть
     кнопку, що нічого не робить.

8. **Штучний суперник.** Коронному воїнові досить `recruit`. Свого бот навчає лише за правилами в коді:
   `AiPlayer.ChooseRecruits` (`scripts/economy/AiPlayer.Army.cs`) вирішує, кого вчить Табір; Корчма й Верф —
   у `WantedWorkers`. Новий рецепт у Таборі без гілки в `ChooseRecruits` бот ніколи не вибере.

9. **Тексти.** `name` — ключ перекладу (див. [Текст для гравця](add-a-player-text.md)). Перевір рядки, що
   перелічують воїнів: підказку в порожній панелі війська (`ArmyPanel`: «Табір навчає козаків, гармашів
   і вершників…»), примітку на панелі чайки. Пояснення гравцеві про нового воїна — підказка порадниці
   в `advisor.json` з умовою в `Advisor.Conditions` (як `kharakternyk`).

10. **Збереження — нічого.** Воїн пишеться типом; невідомий тип робить збереження недійсним
    (`MissionSave.IsValid`), тож id лише додають.

## Тести

- Рецепт з `unit`, якого немає в `military.units`, валить завантаження балансу (`ProductionDef.Resolve`) — падають
  одразу всі тести.
- `DataIntegrityTest`: `IdsUsedInCodeExist`, `UnitReferencesExist` (`bonus_vs`, `royal.recruit`), посилання
  в `army` і `recruit` місій і тест-карт.
- `ModelsTest.EveryUnitTypeHasAnAnimatedScene`: сцена є, корінь — `UnitView`, є `%Ring` і `%Bar`, стани й дія,
  кліпи графа є в моделі. `UnitPropsFollowTheModel` — якщо сцена має `PropsTree`.
- `ThemeTest.EveryResourceAndUnitHasAnIcon`, `TextTest`.
- Свій тест: тест-карта з воїном і `auto_attack` (як `kharakternyk` у `test_maps.json`) і юніт-тест, що запускає
  її й перевіряє правило (як `tests/battle/KharakternykTest.cs`: `GameSession.Instance.StartTestMap`, потім
  `ISceneRunner.Load(GameSession.GameScene)`). Див. [Нова тест-карта](add-a-test-map.md).

## Чекліст

- [ ] `military.units.<id>` з усіма основними числами; `bonus_vs` у контр
- [ ] Рецепт з `unit` у рівні з `garrison` (свій) або вага в `royal.recruit` (коронний)
- [ ] `UnitIds`: константа, `All`, для свого — `Ours`
- [ ] Значок `assets/icons/<id>.svg`, рядок у `CREDITS.md`, гілка в `Icons.IdOfUnit`
- [ ] Сцена `scenes/units/<id>.tscn`; за потреби `first_person/<id>.tscn`
- [ ] Чайка: `SeatOrder`, рядок у `chaika_panel.tscn`, гілка в `ChaikaPanel.Row`
- [ ] Нова поведінка: `UnitDef`, `UnitStats`, `ToStats`, опис у `economy.schema.json`, логіка в `Unit*.cs` / `Fight*.cs` / `Bullet.cs`
- [ ] Вміння: `UseAbility`, `TryAiAbility`, `AbilityName`, значок, `enum` поля `ability` у схемі
- [ ] Бот: `ChooseRecruits` чи `WantedWorkers`
- [ ] `update_po.py`, `en.po`; тексти, що перелічують воїнів; підказка порадниці
- [ ] Тест-карта й юніт-тест; `tools/check.ps1` зелений
