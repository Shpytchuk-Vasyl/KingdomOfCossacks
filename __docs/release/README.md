# Випуск

Тут описано, як «Держава Козаків» потрапляє до гравців: що саме збирається, як випустити нову версію, куди гра
викладається і де лежать матеріали для сторінок магазинів. Як технічно зібрати й поставити APK на телефон —
у [посібнику з Android](../developer-guide/android.md).

## Документи

| Документ | Про що |
|---|---|
| [Стратегія випуску](release-strategy.md) | У якому порядку йдемо в магазини і чому, що вже вирішено, а що ні, як просувати гру |
| [Google Play](google-play.md) | Сторінка магазину uk+en з листом гетьмана, відповіді на анкети Console, випуски й застереження |
| [itch.io](itch/README.md) | Сторінка гри для Windows: поля, тексти uk+en, заливка збірки; там же [девлог](itch/devlog/) |
| [Steam](steam.md) | Покроково від акаунта Steamworks до кнопки «Випустити» |
| [Сайт і прес-кіт](site.md) | Що є на сайті гри, звідки він бере матеріали, як оновлюється |
| [YouTube](youtube.md) | Канал Shpak Studio: оформлення, тексти й налаштування роликів |
| [Ключовий арт](key-art.md) | Головна картина гри: де лежить і куди йде |
| [Політика конфіденційності](privacy-policy.md) | Текст uk+en для сайту й магазинів |

## Що зараз збирається

| | |
|---|---|
| Версія | **0.2** (код версії Android — 2) |
| Мови | українська й англійська |
| Android | APK для arm64, пакет `com.cossacks.kingdom`, підписаний debug-ключем |
| Windows | x86_64, .NET усередині збірки, тож гравцеві нічого ставити не треба; ~220 МБ, у ZIP ~100 МБ |
| Кампанія | відкривається регіон за регіоном |
| Інструменти розробника в меню | вимкнені |

Де це задано:

- **Версія** — `application/config/version` у `project.godot`; гра показує її в куті головного меню. Android-пресети
  в `export_presets.cfg` повторюють її у `version/name`, а `version/code` в них один на всі. У Windows-пресеті поля
  версії порожні, і Godot бере версію проєкту. Що все це збігається, перевіряє тест
  `ExportTest.PresetsCarryTheProjectVersion`.
- **Код версії** не знизили, коли назву версії скинули до 0.1: на тестових телефонах уже стоїть збірка з кодом 2, а
  Android не ставить поверх неї збірку з меншим кодом.
- **Формат Android** — `gradle_build/export_format=0` (APK); окремий пресет x86_64 — лише для емулятора. Для Google
  Play формат на час збірки перемикають на AAB і підписують ключем завантаження ([посібник](../developer-guide/android.md)).
- **Перемикачі** — `campaign/unlock_all=false` і `debug/menu_tools=false` у `project.godot`.

## Як випустити нову версію

1. `powershell -File tools/check.ps1` — зелений.
2. У `project.godot` обидва перемикачі — `false`, як вище.
3. Підняти версію: `application/config/version` у `project.godot`, а в Android-пресетах — `version/name` і
   `version/code`. Код — лише більший за попередній: Android не ставить поверх збірку з меншим кодом, а Google Play
   не приймає такий, що вже був.
4. Зняти збереження цієї версії: `powershell -File tools/release_saves.ps1` (версію бере з `project.godot`). Прогрес
   кампанії `campaign.json` скрипт копіює з попередньої версії — мінявся його формат, перепиши руками. Файли йдуть у
   той самий коміт і далі не міняються: `ReleasedSavesTest` перевіряє, що наступні версії їх відкривають
   ([Збереження](../architecture/saves.md#оновлення-гри)).
5. Зібрати: Android — за [посібником](../developer-guide/android.md), Windows — як нижче.
6. Поставити тег `vX.Y` у git.
7. Залити: itch.io — [butler](itch/README.md#2-нова-версія), Steam — [SteamPipe](steam.md#53-кожна-версія).

## Збірка для Windows

Один раз: покласти шаблони `windows_release_x86_64.exe` і `windows_debug_x86_64.exe` (та їхні `_console`) у
`%APPDATA%\Godot\export_templates\4.7.2.stable.mono`, поруч з Android-шаблонами. Вони є в офіційному архіві шаблонів
Godot 4.7.2 mono.

```powershell
$godot = $env:GODOT_BIN -replace '_console\.exe$', '.exe'
Start-Process $godot -NoNewWindow -Wait -ArgumentList '--headless', '--path', '.', '--log-file', 'build/windows-export.log', '--export-release', 'Windows', 'build/windows/kingdom_of_cossacks.exe'
```

- Запускати саме Godot без `_console`: консольна обгортка після експорту інколи лишається висіти.
- Збірка готова, коли в журналі є `[ DONE ] savepack`. Помилка `EditorSettings not instantiated …
  shutdown_adb_on_exit` після цього — від Android-частини рушія, на збірку не впливає.
- Перша збірка довша: Godot стискає текстури у формат для ПК.
- У `build/windows/` лежать `kingdom_of_cossacks.exe`, `.pck` і тека `data_kingdom_of_cossacks_windows_x86_64` з
  .NET. Для ручного завантаження їх пакують у ZIP з однією текою всередині (`build/itch/`); butler заливає саму
  теку.

Заголовок вікна — «Держава Козаків» (`application/config/name`); Godot перекладає його за мовою системи, тож
англійською це «Kingdom of Cossacks» з `locale/en.po`. Збереження й налаштування гра пише в
`%APPDATA%\kingdom_of_cossacks` ([Збереження](../architecture/saves.md)).

**Перевірка на чистій Windows.** Windows Sandbox (компонент Windows 11 Pro): файл `.wsb` підключає `build/itch` лише
для читання й запускає сценарій, що розпаковує ZIP і стартує гру з `-- --snap=…`. У Sandbox немає ні .NET, ні
Vulkan, тож заразом видно, що Godot сам переходить на Direct3D 12: у журналі гри — помилки Vulkan і рядок
`D3D12 … Forward Mobile`.

## Матеріали для магазинів

Усе лежить у `__art/promo/` — тека не в git, тож матеріали є лише на ПК розробника. Знаряддя, яким їх зроблено
(фото-камера, `tools/screenshots.ps1`, `tools/video/promo_play.py`, `tools/store/key_art.py`), живе в гілці
`screenshot`, а не в `main` ([Git](../conventions/git.md#гілки)).

| Що | Де |
|---|---|
| Ключовий арт | `common/key_art/` — [Ключовий арт](key-art.md) |
| Кадри без підписів, 3840×2160 | `common/screenshots/<дата>/picked/` |
| Кадри з підписами uk і en | `common/screenshots_captioned/<мова>/phone/` (1920×1080) і `tablet/` (2560×1440) |
| Промо-ролик 30 с, uk і en | `common/video/<дата>/promo_play_<мова>.mp4` |
| Аватар студії | `common/avatar.png` |
| Google Play: іконка й банер | `play/` |
| itch.io: обкладинки | `itch/<мова>/cover.png` |
| YouTube: банер і обкладинки | `youtube/` |
| Steam | `steam/` |

### Кадри магазинів

Сім кадрів в одному порядку для всіх магазинів. У Google Play, на itch.io і на сайті — з підписами, у Steam і в
прес-кіті — без.

| № | Кадр | Що в ньому | Підпис |
|---|---|---|---|
| 1 | `eyes` | бій очима козака під «Контролем» (тест-карта `siege`) | «Ти в самому бою» |
| 2 | `city` | розвинене місто з майданом, Ратушею, вітряком і верф'ю (`showcase`) | «Твоє місто. Твої правила» |
| 3 | `campaign` | карта кампанії з листом гетьмана | «Крок за кроком до Києва» |
| 4 | `economy` | обійстя, господині з кошиками (`crowded`) | «Кожна хата при ділі» |
| 5 | `word` | кобзар переконує ворожу будівлю (`propaganda`) | «Слово не горобець — а шабля» |
| 6 | `players` | два загони гравців штурмують табір Корони (`joint_siege`) | «Разом проти Корони» |
| 7 | `kodak` | чайки на Дніпрі під Кодаком (`kodak`) | «Неси мене, моя чайко, неси» |

Перезняти кадри після змін графіки: `git switch screenshot`, `git merge main`, потім
`powershell -File tools/screenshots.ps1` (`-Only city,word` — лише ці сцени). Кожна зйомка лягає в нову теку з
датою, старі не видаляються.

Короткі вертикальні відео для соцмереж робить `tools/video/make_short.ps1` (ffmpeg): вирізає відрізок, кадрує в
9:16 і пише підпис шрифтом гри.
