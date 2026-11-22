# Файли даних

Що лежить у JSON-файлах у `data/`, які класи їх читають, як строго вони розбираються, де описано поля (схеми поруч),
як код посилається на id з даних і які тести стежать, щоб дані не розійшлися з кодом. Що означають самі числа — на сторінках
[game-design/](../game-design/README.md).

## Файли

| Файл | Що тримає | Хто читає | Коли |
|---|---|---|---|
| `data/balance/economy.json` | темп (`day_seconds`, `meal_interval_seconds`…), склади, наука, старт (`start`), настрій (`happiness`), погода, купець (`merchant`), військо (`military`: `units`, радіуси, облога, імена чайок…), похід короля (`king`), Корона (`royal`), розділи меню (`categories`), `build_first`, будівлі (`buildings` з рівнями, рецептами, стравами) | `Economy.EconomyBalance` і описи `BuildingDef`, `UnitDef`, `RoyalDef`… (`scripts/economy/BalanceData.cs`) | `EconomyBalance.Load()` на старті кожної гри (`Colony.CreateWorld`), а ще карта України й полігон |
| `data/balance/free_play.json` | розміри карт (`map_sizes`), складність (`difficulty`), «Великі бої» (`big_battles`) | `Campaign.FreePlayDef` (`scripts/campaign/GameRules.cs`) | `FreePlayDef.Loaded`, раз за запуск |
| `data/campaign/campaign.json` | регіони (`regions`: id, назва, рік, `lonlat`, `start` / `final` / `optional`, `neighbors`, `briefing`, `outro`, `defeat`, `bonus`, `mission`) і фінал (`epilogue`). `mission` — карта (`map`), стартові ресурси, `gentle_days`, Корона (`royal`, поля як у `royal` балансу), цілі (`goals`), `time_limit_days`, `prebuilt`, `army`, `research_level` | `Campaign.CampaignDef`, `RegionDef`, `MissionDef`, `GoalDef`, `MapOptions` (`scripts/campaign/CampaignData.cs`, `scripts/economy/MapOptions.cs`) | раз за запуск, у `GameSession.Campaign` |
| `data/advisor/advisor.json` | ім'я порадниці, навчання по кроках для місій (`missions`: id регіону → кроки), підказки до ситуацій (`tips`) | `UI.AdvisorDef`, `AdvisorStepDef`, `AdvisorTipDef` (`scripts/ui/Advisor.cs`) | коли створюється інтерфейс міста |
| `data/models/models.json` | файли моделей будівель за рівнями, масштаб і `footprint`, поворот (`front_yaw`), вкладені сцени (`attachments`), місця біля будівель (`spots`), куди заходять (`enter`), жителі (`characters`), вантажі (`carry`), дерева, пеньок, брили | `Visual.ModelsDef` (`scripts/visual/ModelLibrary.cs`) | `ModelLibrary.Def`, раз за запуск |
| `data/test_maps/test_maps.json` | тест-карти (`maps`): `id`, `name`, `description`, `days`, `seed`, `auto_attack`, `mission` (як у кампанії), `rules`, `checks` | `Debug.TestMapsDef`, `TestMapDef` (`scripts/debug/TestMaps.cs`) | меню «Тестові карти», `--testmap=<id>`; у збірку для телефона файл не йде (`TestMapsDef.Available`) |

## Схеми й коментарі

Поруч з кожним файлом лежить JSON Schema (draft-07) з тією самою назвою: `data/balance/economy.schema.json`,
`data/campaign/campaign.schema.json` і так далі. Файл даних прив'язаний до неї першим ключем
`"$schema": "./economy.schema.json"`. За схемою редактор (VS Code) при наведенні миші показує опис поля, підказує поля
й значення переліків і підсвічує помилки ще під час правки. `.vscode/settings.json` відкриває `data/**/*.json` як
JSON with Comments (`jsonc`), щоб коментарі `//` не червоніли.

Схема — лише для редактора. Гра її не читає, `check.ps1` за нею не перевіряє, у збірку вона не йде (`exclude_filter`
у `export_presets.cfg`), відбиток мережевої гри її не бере (`NetBuild.DataFiles`). Від помилок у даних, як і раніше,
захищають строгий розбір і тести нижче.

**Що куди писати:**

- `description` властивості в схемі — що означає поле, в яких одиницях і як читати значення (`−1` — без обмежень,
  `null` — правила немає), а ще чому значення одиничного поля саме таке (`meal_interval_seconds`: при 27 с новачок
  падає в бунти, при 54 с — залегко).
- `description` кореня схеми — що в файлі, хто й коли його читає, де опис у `__docs`.
- Коментар `//` у самому файлі — лише про окремий запис: будівлю, воїна, регіон, річку чи гай на карті місії. Схема
  описує поле, а не екземпляр.

Типи й обмеження схема бере з класів C#: імена — snake_case, `additionalProperties: false` там, де розбір відкидає
невідоме поле (у словниках ключі вільні), переліки C# — `enum` рядків, обов'язкові поля — `[JsonRequired]` і ті, без
яких розбір чи код падає, типові значення з коду — `default`. Id будівель, ресурсів, воїнів і регіонів схема не
перелічує: їх звіряє `DataIntegrityTest`. Спільні форми не дублюються, а беруться через `$ref`, зокрема з іншого
файлу: ціль (`goal`) і місія (`mission`) — у `campaign.schema.json`, Корона (`royal`) і словник «id → кількість»
(`counts`) — в `economy.schema.json`, розмір карти й складність — у `free_play.schema.json`.

**Схему правиш у тій самій зміні**, де додаєш поле чи значення переліку в C#, міняєш тип чи типове значення або
число, чию причину пояснює опис. Інакше редактор підсвітить справні дані чи покаже застарілу причину.

Ключ `"$schema"` приймає спільна база кореневих класів `DataFile` (`scripts/core/DataJson.cs`): від неї походять
усі шість, і `DataJson.Parse<T>` читає лише таких нащадків. Деінде, крім кореня, `"$schema"` — невідоме поле.

## Строгий розбір

Усі файли читає `DataJson` (`scripts/core/DataJson.cs`): `DataJson.ReadText(path)` і
`DataJson.Parse<T>(json, "що це")` з одними налаштуваннями `DataJson.Options`:

- **Імена полів — snake_case** (`JsonNamingPolicy.SnakeCaseLower`): властивість `DaySeconds` ↔ ключ `day_seconds`.
- **Коментарі й кома після останнього елемента дозволені** (`ReadCommentHandling.Skip`, `AllowTrailingCommas`).
- **Невідоме поле — помилка** (`JsonUnmappedMemberHandling.Disallow`). Одруківка на кшталт `"garison"` не
  пропускається мовчки: читання кидає `JsonException` з назвою поля й місцем у файлі, і гра не стартує. Не стосується
  словників (`Dictionary<…>`): там ключі вільні.
- **Переліки — рядками в snake_case** (`JsonStringEnumConverter`, `allowIntegerValues: false`). Невідоме значення чи
  число замість рядка — теж помилка.

Обчислювані поля (`[JsonIgnore]`: `BuildingLevelDef.Costs`, `ProductionDef.InputCosts`, `MerchantDef.ParsedGoods`)
заповнює `Resolve` одразу після читання (`EconomyBalance.Parse`).

**Тексти для гравця в даних — ключі перекладу.** Поля `name`, `year`, `briefing`, `outro`, `defeat`, `heading`,
`farewell`, `text` пишуться українською, а властивість віддає вже перекладений рядок:

```csharp
private readonly string _name = "";
/// <summary>Текст з JSON — ключ перекладу (українською); віддається перекладеним.</summary>
public string Name { get => KingdomOfCossacks.Text.Tr(_name); init => _name = value; }
```

`tools/locale/update_po.py` збирає ці поля з `economy.json`, `campaign.json` і `advisor.json`, а ще кожне ім'я зі
списку `military.chaika_names` (його перекладає показ, `Battlefield.ShipTitle`). Деталі —
[localization.md](localization.md#тексти-з-даних).

## Id і переліки

**Id з даних** — рядки: `buildings[].id`, ключі `military.units`, `regions[].id`, `maps[].id`, `categories[].id`.
Код посилається на них напряму лише через константи в `scripts/core/Ids.cs`:

```csharp
public static class BuildingIds
{
	public const string GuildHall = "guild_hall";
	public const string Palisade = "palisade";
	public const string Gate = "gate";
	…
	public static readonly string[] All = { GuildHall, Palisade, Gate, FishingHut, Farm, RoyalBarracks, Watchtower };
}
```

`UnitIds` так само: `Cossack`, `Gunner`, `Cavalry`, `Chaika`, `Kobzar`, `Kharakternyk`, `Royal`, `RoyalGunner`,
`Hussar`; `UnitIds.Ours` — наші воїни в порядку показу, `UnitIds.Target` — мішень полігона, якої в балансі немає.
Нова константа — додай її і в `All`, тоді тест перевірить, що вона є в даних.

Id з даних живуть і поза JSON. Перейменування id треба провести всюди:

- назва сцени воїна — `scenes/units/<id типу>.tscn`; значок — `assets/icons/<назва>.svg` (`Icons.IdOfUnit` має
  свій перелік типів);
- ключі в `models.json` (`buildings`, `spots`, `front_yaw`, `enter`) і `advisor.json` (`missions`, `build`, `select`);
- збереження: `BuildingSave.Def`, `UnitSave.Type`, `MissionSave.MissionId` і `CampaignState.Conquered` у гравця. Старе
  збереження з перейменованим id відкидається ([saves.md](saves.md)).

**Ресурси** в даних — рядки (`"wood"`, `"gold"`), що відповідають переліку `Economy.ResourceType` без урахування
регістру. Їх розбирає `EconomyBalance.ParseResource` під час `Resolve`, тож невідомий ресурс у `economy.json` — виняток
на старті.

**Поля-перемикачі** — переліки C#:

| Поле в JSON | Перелік | Значення |
|---|---|---|
| `placement` | `Economy.Placement` | `grass`, `rock`, `shore`, `near_forest` |
| `source` (рецепт) | `Economy.ProductionSource` | `site`, `forest`, `field`, `wild` |
| `production_mode` | `Economy.ProductionMode` | `split`, `choice` |
| `role` (воїн) | `Battle.UnitRole` | `soldier`, `kobzar` |
| `domain` (воїн) | `Battle.UnitDomain` | `land`, `water` |
| `type` (ціль, перевірка тест-карти, крок порадниці) | `Campaign.GoalType` | `resource`, `build`, `townies`, `research`, `happiness`, `capture`, `propaganda`, `clear`, `survive`, `army`, `landings` |
| `terrain`, `over` (риса карти місії, `MapFeature`) | `Economy.Terrain` | `grass`, `forest`, `rock`, `water` |
| ключі `map_sizes` / `difficulty` (`free_play.json`), `rules` тест-карти | `Campaign.MapSize`, `Campaign.Difficulty` | `small`, `medium`, `large`; `easy`, `normal`, `hard` |

Новий варіант поведінки — нове значення переліку, а не рядок, який код порівнює вручну. Попередження будівлі теж
перелік (`BuildingWarning`), а не текст: за ним вибирається значок, текст для панелі дає `Building.WarningText`.

**`SimIds` — не id з даних.** Це порядкові номери воїнів і жителів у порядку створення, однакові в кожному запуску й
на кожному пристрої мережевої гри. Див. [simulation.md](simulation.md).

## Тести, що стережуть дані

| Тест | Що ловить |
|---|---|
| `DataIntegrityTest.IdsUsedInCodeExist` | id з `BuildingIds.All` і `UnitIds.All` є в балансі |
| `DataIntegrityTest.AllListsEveryIdConstant` | кожна константа-id з `BuildingIds` і `UnitIds` є у своєму `All` |
| `DataIntegrityTest.UnitReferencesExist`, `EveryInputHasASource`, `BuildFirstNamesRealBuildings`, `EveryBuildingIsInABuildCategory` | посилання всередині `economy.json`: воїни в `bonus_vs` і `royal.recruit`, будівлі табору, рівні застав; кожен товар, який щось споживає, хтось виробляє чи продає купець; `build_first`; категорії й їхні значки |
| `DataIntegrityTest.EveryMissionAllowsTwoFoods` | у кожній місії не заборонено рибальню й ферму — дві страви без науки |
| `DataIntegrityTest.CampaignHasOneStartAndAFinal`, `EveryRegionIsReachableFromStart`, `MissionsReferToExistingThings` | кампанія: один старт, є фінал, сусіди існують, до кожного регіону можна дійти, будівлі, ресурси, воїни й рівні в місіях існують, у місії є цілі |
| `DataIntegrityTest.TestMapsReferToExistingThings`, `AdvisorReferencesExistingThings` | те саме для тест-карт (і що id не повторюються) і для порадниці: регіони, події, умови підказок, будівлі для «Показати» |
| `DataIntegrityTest.UnknownJsonFieldIsAnError`, `UnknownEnumValueIsAnError` | строгий розбір справді строгий |
| `DataIntegrityTest.SchemaKeyIsAllowedOnlyAtTheRoot`, `EveryDataFileNamesItsSchema` | `"$schema"` дозволено лише в корені; кожен файл веде до своєї схеми поруч, і вона є |
| `MissionMapsTest` | кожна карта місії придатна до гри й не залежить від зерна гри |
| `FreePlayTest.DataHasEverySizeAndDifficulty` | у `free_play.json` є кожен розмір і кожна складність |
| `ModelsTest`, `SpotsTest` | файли з `models.json` існують і вміщаються в бюджет; `spots`, `front_yaw`, `enter` посилаються на справжні будівлі й файли; для кожного типу воїна є сцена |
| `ThemeTest.EveryResourceAndUnitHasAnIcon` | значок для кожного ресурсу й типу воїна |
| `TextTest.EveryDataTextIsInUkrainianPo` | тексти з даних є в `locale/uk.po` |
| `ExportTest` | фільтр експорту не викидає моделей, які бере `models.json`, і самих даних, а схеми й тест-карти — викидає |
| `NetHandshakeTest.LocalBuildTakesTheShippedDataOnly` | відбиток даних не бере тест-карт і схем |

## Пастки

- **Коментарі — лише `//`, без коми після останнього елемента** в `economy.json`, `campaign.json`, `advisor.json`.
  `DataJson` дозволяє і `/* */`, і зайву кому, але `update_po.py` читає ці три файли звичайним `json.loads` Python і
  прибирає лише коментарі `//`: інакше впаде крок «Переклади» в `check.ps1`.
- **`"id"` регіону й тест-карти — з нового рядка.** `check.ps1` знаходить місії й тест-карти регулярним виразом
  `^\s*"id":\s*"([a-z_]+)"` і проганяє кожну. Інший об'єкт, чий рядок починається з `"id"`, у цих двох файлах
  потрапив би в список сценаріїв.
- **Числа балансу живуть лише в JSON.** Властивості з `[JsonRequired]` (тривалість дня, настрій, купець, військо,
  Корона, похід короля, великі бої вільної гри) типового значення в коді не мають: пропущене поле — помилка розбору,
  як і невідоме, а не тихо ввімкнене правило з чужим числом. Типові значення лишились лише в полів, які в частині
  об'єктів навмисно пропущено (воїн без уміння, рівень без вежі, рецепт без води), і вони означають «цього немає» або
  «як звичайно» (0, false, множник 1).
- **Баланс читається на старті кожної гри**, а `models.json`, `free_play.json` і кампанія — раз за запуск. Змінив ці
  три — перезапусти гру.
- **Нове поле в JSON — спершу властивість у класі, потім опис у схемі.** Без властивості файл перестане читатися
  (`Disallow`), без опису редактор підсвітить поле як невідоме.
- **Новий файл даних** — кореневий клас від `DataFile`, схема `<назва>.schema.json` поруч, `"$schema"` першим ключем
  і рядок у `DataIntegrityTest.EveryDataFileNamesItsSchema`.
- **Будь-яка зміна в `data/**/*.json`, навіть коментар, міняє відбиток даних мережевої гри** (`Net.NetBuild`): хост
  не пускає гостя з іншим відбитком ([перевірка збірки](networking.md#перевірка-збірки)). Тест-карт і схем
  (`*.schema.json`) це не стосується.
  Нова тека даних лише для розробника, яку не бере збірка для телефона, — у `NetBuild.DevOnlyData`, інакше ПК і
  телефон завжди матимуть різні відбитки.

## Пов'язані сторінки

[Переклади](localization.md) · [Збереження](saves.md) · [Тест-карти](../developer-guide/test-maps.md) ·
[Як додати будівлю](../extending/add-a-building.md) · [Моделі](../art/models.md)
