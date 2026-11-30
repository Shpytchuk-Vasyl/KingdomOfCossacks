# Структура репозиторію

Що лежить у кожній теці репозиторію, які теки не комітимо і що з них не потрапляє в збірку для телефона.

## Корінь

| Файл | Що це |
|---|---|
| `LICENSE` | усі права на гру захищено; ассети третіх сторін — під своїми ліцензіями (див. [art/README.md](../art/README.md#ліцензії-й-титри)) |
| `project.godot` | налаштування Godot; його переписує редактор, тож пояснення — нижче, а не в коментарях файлу |
| `kingdom_of_cossacks.csproj`, `kingdom_of_cossacks.sln` | C#-проєкт: цілі .NET, аналізатори, пакети тестів (лише в `Debug`) |
| `export_presets.cfg` | пресети експорту «Android» і «Android emulator»; паролі ключів у ньому не лежать |
| `.editorconfig` | стиль коду й форматування, див. [code-style.md](../conventions/code-style.md) |
| `.gitattributes` | усі текстові файли — з LF; картинки й шрифти — бінарні |
| `.runsettings` | налаштування `dotnet test` для gdUnit4Net (шлях до Godot — змінна `GODOT_BIN`) |
| `.vscode/settings.json` | VS Code: `data/**/*.json` — JSON з коментарями (`jsonc`), див. [data-files.md](data-files.md#схеми-й-коментарі) |

## Код: `scripts/`

| Тека | Що там |
|---|---|
| `scripts/core/` | спільне для всієї гри: `CommandLine` (прапорці запуску), `DataJson` (читання `data/`), `Ids` (id з даних, на які посилається код), `Settings`, `Text` (переклади), `Sim`, `SimIds`, `SimNode`, `DetMath` (детермінізм), `RealTimer`, `Steps` |
| `scripts/campaign/` | сесія й кампанія: `GameSession`, збирання сцени гри `GameLoader`, `CampaignData` (`CampaignDef`, `RegionDef`, `MissionDef`, `GoalDef`), `CampaignState`, `CampaignMap`, `MissionTracker`, `VersusTracker`, `MissionSave`, `GameRules` і `FreePlayDef`, `FreePlayOptions` |
| `scripts/economy/` | місто й світ: `Colony` (partial-частини), `World`, `WorldMap` (генерація, висоти, шляхи, вигляд, стежки), `Building`, `Townie`, `Townette`, `Walker`, `Stockpile`, `Merchant`, `BalanceData` (`EconomyBalance` і описи з `economy.json`), `RandomMap`, `FortPlan`, `AiPlayer`, `CityKeeper`; тут же інтерфейс міста `EconomyHud` і керування цього пристрою `ColonyControls` |
| `scripts/military/` | бойовий шар світу: `Battlefield` (partial-частини: керування, сходні, вежі, перевезення, рейси чайок), `LocalControl` (керування воїном на цьому пристрої, перша особа), `RoyalAi`, `KingsHost` |
| `scripts/battle/` | воїн і бій: `Unit` (partial-частини), `UnitView`, `UnitStats`, `Fight` (partial-частини), `Bullet`, `Shell`, `Team`, `IBattlefield`, `IStructure`; полігон `BattleManager` |
| `scripts/camera/` | `StrategyCamera`: камера Авто й Контролю |
| `scripts/net/` | мережева гра: `NetSession`, `NetHandshake` і `NetBuild` (перевірка збірки), `Lockstep`, `GameCommand`, `LoopbackTransport`, `LanAddresses` |
| `scripts/ui/` | екрани й панелі: головне меню, налаштування, вільна гра, лобі, панелі будівлі й чайки, книга, торгівля, порадниця, джойстики; основа — `ScreenSetup`, `SafeAreaRoot`, `Widgets`, `Icons`, `LoadingScreen` |
| `scripts/visual/` | вигляд: `Sun`, `SceneEnvironment`, `Rain`, `Nature`, `LowPoly`, `BuildingModels`, `ModelLibrary`, `Actor`, `AnimationLod`, `CarryProp`, `ConstructionReveal`, `Scaffold` |
| `scripts/audio/` | `AudioManager`, `SoundSynth`, `BanduraMusic`: звук і музика, синтезовані кодом |
| `scripts/debug/` | для розробки: точка входу в сцені гри `DevTools`, бот автотесту (`EconomyAutoTest`, `AutoCommander`), тест-карти (`TestMaps`, `TestMapRunner`), вітрина й галерея моделей, знімки (`ScreenshotTaker`, `MapPreview`), заміри (`PerfMonitor`), `TouchSelfTest` |
| `scripts/import/` | скрипти імпорту моделей на GDScript (`model_post_import.gd`, `pbr_post_import.gd`, `double_sided_post_import.gd`); працюють лише в редакторі |

## Решта тек гри

| Тека | Що там |
|---|---|
| `scenes/` | сцени: головне меню, карта кампанії, сцена гри `game.tscn`, сторінки (`settings_screen`, `free_play_setup`, `net_lobby`, `confirm_dialog`), `sun.tscn`, `rain.tscn`, сцени для розробки |
| `scenes/ui/` | частини панелей, які код заповнює: настрій, склад, торгівля, панель чайки |
| `scenes/units/` | основа воїна `unit_view.tscn` і успадковані від неї сцени за типом (назва файлу = id типу), гармата, мішень; `props/` — бібліотеки анімацій зброї, `first_person/` — зброя в кадрі |
| `scenes/buildings/`, `scenes/people/` | риштування, вода в криниці, вантаж у руках жителя |
| `data/` | JSON з балансом, кампанією, порадницею, моделями й тест-картами, а поруч — схеми з описами полів (`*.schema.json`), див. [data-files.md](data-files.md) |
| `locale/` | `uk.po`, `en.po`, шаблон `messages.pot`, див. [localization.md](localization.md) |
| `assets/` | `fonts/` (Rubik, Kurale, ліцензії OFL), `icons/` (SVG з game-icons.net, автори в `CREDITS.md`), `models/` (`generated/` — наші моделі, `kaykit_forest/`, `kaykit_medieval_hexagon/`), `ui/` (карта кампанії, фон меню, іконки застосунку), `advisor/` (портрет Ганни); див. [art/README.md](../art/README.md) |
| `shaders/` | `ground`, `water`, `foliage`, `construction`, `well_water` і спільний `terrain_mask.gdshaderinc` |
| `ui/` | `theme.tres` — тема всього інтерфейсу, див. [ui.md](ui.md) |
| `addons/android_export/` | плагін редактора на GDScript: дописує в маніфест Android те, чого немає серед опцій пресету (Wi-Fi не обов'язковий); у збірку не йде, див. [android.md](../developer-guide/android.md#шаблон-gradle-збірки) |
| `tests/` | юніт-тести gdUnit4Net, файл на тему; підтеки дзеркалять `scripts/` (`core/`, `economy/`, `battle/`, `campaign/`, `net/`, `ui/`, `visual/`), спільні помічники — у `support/`; `campaign/saves/<версія>/` — збереження випущених версій для `ReleasedSavesTest`; див. [testing.md](../conventions/testing.md#де-лежать-тести) |

## Інструменти: `tools/`

| Що | Навіщо |
|---|---|
| `tools/check.ps1` | повна перевірка однією командою: збірка, імпорт, формат, переклади, тести, сценарії в Godot; див. [checks.md](../developer-guide/checks.md) |
| `tools/release_saves.ps1` | перед випуском знімає збереження цієї версії (кожна місія й вільна гра) у `tests/campaign/saves/<версія>/`, див. [saves.md](saves.md#оновлення-гри) |
| `tools/locale/update_po.py` | збирає ключі перекладу з коду й даних і оновлює `locale/*.po`, див. [localization.md](localization.md) |
| `tools/art/` | скрипти Python для правки GLB (кліпи, уламки й виступи сітки, чайка з веслами, кінь), сцени зброї від першої особи, пошук і порівняння референсів з Commons, портрет порадниці в рамці; `unit_props.gd` — анімації зброї воїнів; див. [generating-models.md](../art/generating-models.md) |
| `tools/godot_template/` | рецепт полегшеного рушія Godot для релізу під Android: профіль SCons, вимкнені класи, перевірка методів для GodotSharp, два патчі рушія; див. [android.md](../developer-guide/android.md#полегшений-рушій) |

## Чого немає в git

Правила — у `.gitignore`.

| Тека | Що там | Звідки береться |
|---|---|---|
| `.godot/` | кеш імпорту Godot | редактор і `--import` |
| `bin/`, `obj/` | збірка .NET | `dotnet build` |
| `TestResults/` | звіти `dotnet test` | `dotnet test` |
| `gdunit4_testadapter_v5/` | сцена запуску тестів | адаптер gdUnit4 створює сам під час `dotnet test` |
| `android/` | шаблон Gradle-збірки Android | `--install-android-build-template` під час експорту |
| `build/` | логи й знімки `check.ps1`, APK | `check.ps1`, експорт; у git лише `build/.gdignore` |
| `__art/` | картинки для генерації 3D (`generated/`) і референси з Wikimedia Commons (`refs/`, CC BY-SA) | переносимо архівом |
| `__keys/` | ключ завантаження Google Play ([android.md](../developer-guide/android.md#ключі)) | `keytool`, один раз; у git лише `__keys/.gdignore` |

Також не комітимо `*.translation`, `*.apk`, `*.aab`, `*.keystore` і `*.jks`.

**Теки, які Godot не сканує** — з порожнім `.gdignore`: `build/` (інакше PNG-знімки отримують `.import` і UID, що
дублюються між копіями в `check/` і `check-last-failure/`), `__art/` і `__keys/` (ключ не має потрапити в збірку). `gdunit4_testadapter_v5/` **не** ховаємо: там
сцена запуску тестів, і Godot має її бачити.

## Що не йде в збірку

Усі пресети (Android, емулятор, Windows) експортують `all_resources` з тим самим фільтром, бо гра бере багато
ресурсів за обчисленими шляхами (`scenes/units/{тип}.tscn`, моделі з `models.json`, значки за назвою). `include_filter="*.json"` додає дані.
`exclude_filter` викидає:

- `__docs/`, `tests/`, `gdunit4_testadapter_v5/`, `tools/`, `build/`, плагін редактора `addons/android_export/`;
- сцени й дані для розробки: `battle_prototype.tscn`, `units/target.tscn`, `model_showcase.tscn`,
  `model_gallery.tscn`, `data/test_maps/*`. Кнопок на них у меню тоді немає (`ResourceLoader.Exists`,
  `TestMapsDef.Available`), а збереження тест-карти відкидається;
- схеми даних для редактора (`data/*.schema.json`) і налаштування VS Code (`.vscode/*`): `include_filter="*.json"`
  інакше взяв би й їх;
- текстури, яких моделі не беруть (`assets/models/generated/*_rm.png`, `chaika_2.png`), і частини KayKit Medieval
  Hexagon, яких гра не бере (вона бере лише пеньок і три брили).

`tests/core/ExportTest.cs` стежить, щоб фільтр не зачепив нічого потрібного грі. Подробиці збірки —
[android.md](../developer-guide/android.md).

## `project.godot`

Редактор Godot переписує файл: викидає коментарі й рядки з типовими значеннями. Тож пояснення — тут, а параметра, що
збігається з типовим, у файлі не буде, навіть якщо його вписати руками.

| Параметр | Значення | Чому |
|---|---|---|
| `application/run/main_scene` | `res://scenes/main_menu.tscn` | гра починається з головного меню; сцену гри для тестів вказують явно |
| `application/config/quit_on_go_back` | `false` | «Назад» Android не закриває гру, його обробляє `ScreenSetup`, див. [ui.md](ui.md#назад) |
| `[autoload]` | `GameSession`, `AudioManager`, `ScreenSetup`, `NetSession`, `LoadingScreen` | вузли, що живуть між сценами, див. [README](README.md#вузли-автозавантаження) |
| `display/window/size/*` | 1280×720 | базовий розмір інтерфейсу |
| `display/window/stretch/*` | `canvas_items`, `expand` | інтерфейс розтягується, лишаючись чітким, див. [ui.md](ui.md) |
| `display/window/handheld/orientation` | `4` | лише альбомна орієнтація, у будь-який бік |
| `gui/theme/custom` | `res://ui/theme.tres` | одна тема на всю гру |
| `internationalization/locale/translations` | `uk.po`, `en.po` | запасна мова — англійська, типова `locale/fallback`, тому окремого рядка немає; див. [localization.md](localization.md) |
| `rendering/renderer/rendering_method` | `mobile`; `.emulator` — `gl_compatibility` | емулятор Android без вікна не показує кадри Vulkan |
| `rendering/textures/vram_compression/import_etc2_astc` | `true` | стиснення текстур, яке розуміють телефони |
| `rendering/scaling_3d/scale.mobile`, `…/directional_shadow/size.mobile` | `0.75`, `1024` | дешевший рендер на телефоні, див. [rendering.md](rendering.md) |
| `[importer_defaults]` `scene` | `model_post_import.gd`, LOD увімкнено | кожна модель після імпорту отримує анізотропний фільтр текстур |
| `game/campaign/unlock_all` | `false` | `true` відкриває на карті України всі місії для перевірки (`CampaignDef.UnlockAll`); прогрес кампанії не міняє |
| `game/debug/menu_tools` | `false` | `true` показує в головному меню кнопки для розробки (`MainMenu.ShowDebugTools`). Не `OS.IsDebugBuild()`, бо на телефон і ПК гра йде й debug-збіркою |
