# Нова будівля

Як додати новий тип будівлі: запис у балансі, рецепти, модель, назви, місце в меню будівництва, підказки порадниці,
черга суперника-бота і що буде зі збереженнями. Майже все береться з даних: звичайна виробнича будівля не потребує
жодного рядка коду.

## Перед початком

Прочитай [Економіку](../game-design/economy.md) (ланцюжки, склади, наука), [Файли даних](../architecture/data-files.md)
(строгий розбір JSON) і [Код економіки](../architecture/economy-code.md).

Виріши:

- **id** — англійською, малими літерами, `snake_case` (`powder_mill`). Id пишеться в збереження місії, тож пізніше
  його не перейменовують.
- **розділ меню** (`category`) і **місце** (`placement`): трава, скеля, берег чи узлісся;
- **рівні**: скільки, з якого рівня науки кожен, що коштує;
- **що робить**: ресурс за рецептом, науку, воїнів (тоді ще [Новий воїн](add-a-unit.md)), житло, склад, воду, торгівлю;
- чи вистачить наявних полів. Нова поведінка — це поле в C# і код (крок 4).

Зразки в `data/balance/economy.json`: `powder_mill` (один рівень, один рецепт), `forge` (рецепт на вибір), `tavern`
(воїни, залога й власне поле `mead_chance`).

## Кроки

1. **Запис у балансі.** `data/balance/economy.json` → `buildings[]`:

   ```jsonc
   {
     "id": "powder_mill", "category": "crafts", "placement": "grass", "max_count": [1, 2, 3],
     "color": "#505050",
     "levels": [
       { "name": "Порохівня", "research": 3, "cost": { "wood": 6, "stone": 6, "tools": 2 }, "build_seconds": 21, "height": 1.4, "workers": 1,
         "productions": [ { "inputs": { "saltpeter": 2, "wood": 1 }, "output": "gunpowder", "amount": 2, "work_seconds": 21 } ] }
     ]
   }
   ```

   Поля будівлі (`BuildingDef` у `scripts/economy/BalanceData.cs`):

   | Поле | Що означає |
   |---|---|
   | `category` | id з `categories` (`town`, `food`, `materials`, `crafts`, `military`, `defense`) |
   | `placement` | `grass`, `rock`, `shore`, `near_forest` |
   | `max_count` | скільки можна мати при Ратуші 1-го, 2-го, 3-го рівня; коротший список — далі останнє число |
   | `production_mode` | `split` (типово: працівники діляться між рецептами) або `choice` (гравець обирає один) |
   | `is_storage`, `keeps`, `is_well`, `is_market` | склад; склад лише для одного товару; криниця; ринок |
   | `royal_only` | коронна: гравець її не ставить, у меню її немає |
   | `color` | колір моделі з коду, коли файлу моделі немає |

   Поля рівня (`BuildingLevelDef`): `name`, `research`, `cost`, `build_seconds`, `height`, `workers`, `productions`,
   а за потреби `housing`, `townettes`, `meals`, `storage_bonus`, `garrison`, `structure_hp`, `blocking`, `gate`,
   `tower`, `drink`, `pump_seconds`, `field_capacity`, `field_regrow_seconds`, `trade_volume`, `mead_chance`,
   `mead_amount`, `emergency`. Рецепт (`ProductionDef`): `inputs`, `needs_water`, `output` (ресурс або `research`)
   чи `unit`, `amount`, `work_seconds`, `source` (`site`, `forest`, `field`, `wild`), `chance`, `chance_per_day`,
   `max_per_home`.

   Розбір строгий (`DataJson.Options`): невідоме поле чи невідоме значення переліку — помилка під час завантаження,
   а не тихо пропущене значення. `height` і `max_count` обов'язкові; інше пропущене поле означає «цього немає»
   (0, false) чи «як звичайно» (`trade_volume` 1, `chance` 1).

2. **Меню будівництва — нічого в коді.** `BuildPicker` показує всі будівлі, крім коронних і Ратуші, які зараз можна
   ставити (`Colony.IsAvailable`: наука, ліміт, заборона місії). Порядок — спершу `build_first`, далі за порядком
   `categories`. Щоб будівля стояла серед перших, допиши її id у `build_first`. Новий розділ — запис у `categories`
   з `id`, `name` і `icon` (файл `assets/icons/<icon>.svg`).

3. **Id у коді — лише якщо код на нього посилається.** Константа в `BuildingIds` (`scripts/core/Ids.cs`) і запис
   у `BuildingIds.All`: тоді `DataIntegrityTest.IdsUsedInCodeExist` перевірить, що такий id є в балансі. Рядкові
   id у `AiPlayer` жоден тест не звіряє.

4. **Нова поведінка.** Якщо наявних полів не вистачає, додай властивість у `BuildingDef` чи `BuildingLevelDef`
   (`BalanceData.cs`; `MeadChance` ↔ `mead_chance`), її опис — у `data/balance/economy.schema.json`
   (`definitions.building` чи `buildingLevel`), логіку — у `Colony` чи `Building` (зразок —
   `scripts/economy/Colony.Tavern.cs`), і рядок у `Recipes.Facts` (`scripts/ui/Recipes.cs`), щоб гравець бачив це
   в картці й панелі будівлі.

5. **Модель.** Файл на кожен рівень — `data/models/models.json` → `buildings.<id>`; як підключити, масштабувати,
   повернути й розставити жителів — [Нова модель](add-a-model.md). Поки файлу немає, будівлю малює
   `BuildingModels.Build` (`scripts/visual/BuildingModels.cs`): своя гілка в `switch` — low-poly модель з коду, без
   неї — коробка кольору `color`.

6. **Назви.** `name` кожного рівня (і нового розділу) — ключ перекладу. Запусти `python -E -P tools/locale/update_po.py` і впиши
   англійську назву в `locale/en.po`. Докладно — [Текст для гравця](add-a-player-text.md).

7. **Порадниця (за потреби).** У `data/advisor/advisor.json` поле `build` у підказці (`tips`) чи кроці навчання
   (`missions`) дає кнопку «Показати», що відкриває меню будівництва на цій будівлі; `select` у кроці веде до вже
   збудованої. Нова умова підказки (`when`) — запис у `Advisor.Conditions` (`scripts/ui/Advisor.cs`).

8. **Суперник-бот.** Сам він нової будівлі не поставить:
   - `scripts/economy/AiPlayer.Build.cs`: `BuildOrder` (початок гри), `GrowthOrder` (кола росту), `SoftCap`
     (скільки досить);
   - `scripts/economy/AiPlayer.Army.cs`: `Priority` і `WantedWorkers`, якщо будівля вчить воїнів чи має брати
     працівників лише тоді, коли є з чого працювати; `Donor` — звідки можна забрати працівника;
   - будівля з `production_mode: choice` лишається на першому рецепті, поки код не перемкне (зразки — `ArmForge`,
     `ChooseRecruits`);
   - бот автотесту економіки має свою чергу: `BuildOrder` і `PlainOrder` у `scripts/debug/EconomyAutoTest.cs`.

9. **Корона.** Коронна будівля — `royal_only: true` і категорія поза `categories` (як `royal_barracks` з `royal`).
   Табір складають `royal.camp` у балансі й у місіях. Похід короля б'є по будівлях з `king.targets` — цей список
   жоден тест не перевіряє, тож одруківка там просто вимикає ціль.

10. **Місії й тест-карти.** Будівлю можна заборонити (`disabled`), поставити готовою (`prebuilt` з `level`
    і `count`) чи зробити ціллю (`{ "type": "build", "building": "<id>", "level": 2, "amount": 1 }`).
    Див. [Нова місія](add-a-mission.md).

11. **Збереження — нічого.** `MissionSave` пише id і рівень кожної будівлі. Нова будівля старим збереженням не
    заважає. Перейменувати чи прибрати id або рівень — і збереження з ним уже не відкриється
    (`MissionSave.IsValid`: «невідома будівля», «не має рівня»).

## Тести

Що ловить забуте (усі — у `tests/`, запускає `tools/check.ps1`, див. [Перевірки](../developer-guide/checks.md)):

- `DataIntegrityTest`: наука рівнів росте й не вища за `max_research_level` (`ResearchLevelsAreWithinLimitAndGrow`);
  кожен складник хтось робить чи продає купець (`EveryInputHasASource`); будівля стоїть у розділі меню, а значок
  розділу є (`EveryBuildingIsInABuildCategory`); id у `build_first` існують і не повторюються; місії, тест-карти
  й порадниця посилаються на наявні будівлі й рівні.
- `TextTest`: назви рівнів є в `uk.po` і перекладені в `en.po`.
- `ModelsTest`, `SpotsTest`: ключ у `models.json` — справжня будівля, файл є, трикутників не більше бюджету.
- Тест-карта `chains` у `data/test_maps/test_maps.json` ставить усі виробничі ланцюжки з працівниками. Нову
  виробничу будівлю допиши туди в `prebuilt` разом із сировиною, а її товар — у `checks`
  (`{ "type": "resource", "resource": "...", "amount": 1 }`). Див. [Нова тест-карта](add-a-test-map.md).
- Подивитися вживу: `--place=<id>` одразу дає привид будівлі, `--select=<id>` відкриває її панель
  ([Прапорці запуску](../developer-guide/command-line.md)).

## Чекліст

- [ ] Запис у `economy.json` → `buildings[]`: id, категорія, місце, ліміти, рівні з наукою й ціною, рецепти
- [ ] За потреби — у `build_first`, новий розділ у `categories` зі значком
- [ ] Константа в `BuildingIds` і в `BuildingIds.All`, якщо код посилається на id
- [ ] Нове поле: `BalanceData.cs`, опис в `economy.schema.json`, логіка, рядок у `Recipes.Facts`
- [ ] Модель у `models.json` або гілка в `BuildingModels.Build`
- [ ] `update_po.py`, англійські назви в `en.po`
- [ ] Порадниця: `build` / `select` / нова умова, якщо треба
- [ ] Суперник: `BuildOrder` / `GrowthOrder` / `SoftCap`, за потреби `Priority` і `WantedWorkers`; черга `EconomyAutoTest`
- [ ] `king.targets`, `royal.camp`, якщо будівля стосується Корони
- [ ] Тест-карта `chains`: будівля в `prebuilt`, її товар у `checks`
- [ ] `tools/check.ps1` зелений
