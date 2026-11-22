# Як почати

Що поставити на Windows, як уперше зібрати й запустити гру і які сцени корисні під час роботи. Збірка під Android —
окремо, у [android.md](android.md).

## Інструменти

| Що | Версія | Примітка |
|---|---|---|
| Godot | 4.7.2 stable, збірка .NET (mono), win64 | `Godot_v4.7.2-stable_mono_win64`; версію задає й `kingdom_of_cossacks.csproj` (`Godot.NET.Sdk/4.7.2`) |
| .NET SDK | 10 | `global.json` немає; проєкт націлений на `net9.0` для всіх платформ (шаблон Godot для Android уміє лише .NET 9). Окремий .NET 9 ставити не треба: експорт несе свій, а редактор Godot, сценарії й тести беруть найновіший встановлений .NET |
| Python | 3.11 або новіший | `tools/locale/update_po.py` (ключ `-P` з'явився в 3.11), скрипти `tools/art/` |
| Git | будь-яка свіжа | |

Для Android ще потрібні JDK 17, Android SDK і шаблони експорту Godot — список у [android.md](android.md#що-потрібно).

Сторонні пакети NuGet (Roslynator, gdUnit4Net) `dotnet` завантажить сам під час першої збірки. Тестові пакети
підключені лише в конфігурації `Debug`, тож в експорт гри вони не потрапляють.

## Шлях до Godot

Інсталятора в Godot немає: вміст архіву (два `.exe` і тека `GodotSharp`, що мусить лежати поруч із ними) кладемо
в `C:\Program Files\Godot\` — для цього потрібні права адміністратора. Назви `.exe` не міняй: консольний запускає
віконний за тією самою назвою без `_console`.

Скрипти й тести шукають консольний виконуваний файл Godot у змінній `GODOT_BIN`. Консольний (`…_console.exe`) потрібен,
щоб лог ішов у термінал. Задай змінну один раз для свого користувача:

```powershell
[Environment]::SetEnvironmentVariable('GODOT_BIN', "$env:ProgramFiles\Godot\Godot_v4.7.2-stable_mono_win64_console.exe", 'User')
```

Нові термінали її вже бачать, а VS Code — лише після перезапуску. Без змінної `tools/check.ps1` бере саме цей шлях,
а `dotnet test` без неї не запуститься: тести працюють усередині Godot, бо читають `res://`.

## Перша збірка

```powershell
dotnet build kingdom_of_cossacks.csproj
& $env:GODOT_BIN --headless --path . --import
```

- `dotnet build` має пройти без жодного попередження: аналізатори .NET (`latest-recommended`) і Roslynator
  у `check.ps1` вважають попередження помилкою. Правила — у [стилі коду](../conventions/code-style.md).
- `--import` імпортує моделі, текстури й шрифти та створює теку `.godot/` (кеш, не в git). Перший раз це довго.

## Перший запуск

```powershell
& $env:GODOT_BIN --path .                                                           # головне меню
& $env:GODOT_BIN --path . -- --phone                                                # те саме у вікні «телефона»
& $env:GODOT_BIN --path . res://scenes/game.tscn -- --testmap=sandbox  # одразу пісочниця
& $env:GODOT_BIN --path . res://scenes/game.tscn -- --mission=sich     # місія без прогресу кампанії
```

Сцену можна вказати після `--path .`; прапорці гри йдуть лише після `--` — інакше гра мовчки їх не бачить. Усі
прапорці — у [command-line.md](command-line.md).

**Редактор:** відкрий `Godot_v4.7.2-stable_mono_win64.exe` і в списку проєктів імпортуй `project.godot` (або
`Godot_v4.7.2-stable_mono_win64.exe --path . -e`). Код збирає кнопка «Build» угорі праворуч; F5 запускає головне
меню, F6 — відкриту сцену.

Редактор переписує `project.godot` при кожному збереженні налаштувань і викидає з нього коментарі. Тому пояснення до
налаштувань живуть у документації, а випадкові зміни цього файлу перед комітом варто переглянути.

**Перша перевірка:** `powershell -File tools/check.ps1 -Quick` ([checks.md](checks.md)). Перед нею підніми сервер
adb, інакше юніт-тести можуть зависнути ([troubleshooting.md](troubleshooting.md)).

## Корисні сцени

| Сцена | Що це |
|---|---|
| `scenes/main_menu.tscn` | головне меню, стартова сцена (`run/main_scene`) |
| `scenes/campaign_map.tscn` | карта України |
| `scenes/game.tscn` | сама гра: місія (`--mission=`), тест-карта (`--testmap=`) або вільна гра — без прапорців, з останнім вибором на сторінці «Вільна гра» |
| `scenes/free_play_setup.tscn` | сторінка «Вільна гра» |
| `scenes/net_lobby.tscn` | лобі мережевої гри |
| `scenes/settings_screen.tscn` | налаштування |
| `scenes/battle_prototype.tscn` | полігон бою: усі види військ з обох боків і мішень |
| `scenes/model_showcase.tscn` | вітрина: усі будівлі, табір, військо, жителі, природа, анімації — як у грі |
| `scenes/model_gallery.tscn` | галерея всіх файлів моделей з однієї теки |

Полігон, вітрина, галерея й тест-карти — лише для розробки: в APK їх немає (`exclude_filter` у `export_presets.cfg`,
стежить `tests/core/ExportTest.cs`). Вітрину й галерею описано в [test-maps.md](test-maps.md#вітрина-й-галерея-моделей).

## Перемикачі в project.godot

| Налаштування | Що вмикає |
|---|---|
| `game/debug/menu_tools=true` | кнопки розробника в головному меню: «Прототип бою», «Тестові карти», «Тестова мережева гра», «Значки», «Вітрина моделей» (`MainMenu.ShowDebugTools`) |
| `game/campaign/unlock_all=true` | на карті України відкрито всі місії, прогрес кампанії при цьому не змінюється (`CampaignDef.UnlockAll`) |

У репозиторії обидва — `false`, як у збірці для гравців. Увімкни на час роботи, але в коміт не клади.

## Де гра тримає свої файли

`user://` на Windows — це `%APPDATA%\kingdom_of_cossacks\`: налаштування (`settings.cfg`), вибір
вільної гри (`free_play.cfg`), прогрес кампанії (`campaign.json`), збережена місія (`mission.json`), логи (`logs/`).
Автотести й запуски з `--mission=` / `--testmap=` цих файлів не чіпають ([command-line.md](command-line.md)).
Як улаштовані збереження — [saves.md](../architecture/saves.md).
