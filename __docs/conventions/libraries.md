# Бібліотеки

Як вирішуємо, чи брати готову бібліотеку, і що вже взято: пакети NuGet, шрифти, значки, моделі й інструменти, з
ліцензіями. Ліцензії й походження графіки докладніше — у [Мистецтві](../art/README.md).

## Правило вибору

Готове й уже відтестоване краще за саморобне: менше коду, менше помилок. Порядок такий:

1. **Те, що вже є в Godot або .NET.** Його тестують мільйони користувачів, воно не додає залежності й не збільшує
   APK. Але перевір, що потрібна частина рушія є в релізній збірці (див. нижче).
2. **Зріла бібліотека**, якщо вбудованого немає:
   - з тестами й живою підтримкою (свіжі випуски, відповіді на issues);
   - з ліцензією MIT або Apache-2.0, для шрифтів — OFL, для графіки й моделей — CC0 або CC BY (тоді автора треба
     вказати в титрах);
   - працює з Godot 4.7 на C# (`net9.0`) і на Android.
3. **Свій код** — лише для суті гри (механіки за референсом, бій, симуляція, мережа поверх рушія) або коли задача на
   ~20 рядків.

Що вже взято з Godot і .NET замість бібліотек:

| Задача | Чим | Де |
|---|---|---|
| Пошук шляху | `AStarGrid2D` | `scripts/economy/WorldMap.Paths.cs` |
| Дані й збереження | `System.Text.Json`, строгий розбір (`UnmappedMemberHandling.Disallow`) | `scripts/core/DataJson.cs`, `MissionSave` |
| Переклади й множина | переклади Godot у форматі PO (gettext) | `locale/*.po`, `scripts/core/Text.cs` |
| Мережа | `ENetMultiplayerPeer`, `PacketPeerUdp` для пошуку гри | `scripts/net/NetSession.cs` |
| Безпечна зона телефона | `DisplayServer.GetDisplaySafeArea()` | `scripts/ui/ScreenSetup.cs` |
| Розкладка й вигляд інтерфейсу | контейнери, якорі, одна тема | `ui/theme.tres` |
| Анімації інтерфейсу | `Tween` | |
| Рельєф | висоти в масці землі й шейдер | `scripts/economy/WorldMap.Heights.cs`, `shaders/ground.gdshader` |
| Звук і музика | синтез у коді (`AudioStreamWAV`) | `scripts/audio/SoundSynth.cs` |

## Коли бібліотека не окупається

Ці правила виросли з бібліотек, які розглядали й не взяли. Вони й далі підказують рішення.

- **Бібліотека станів** (як Chickensoft LogicBlocks, MIT) — лише коли в коді є справжній скінченний автомат зі
  складними переходами. Зараз його немає: воїн щокадру вибирає дію за пріоритетом (споруда → ціль → стіна → шлях),
  а жителі працюють ланцюжками «іди → чекай → зроби». Варто повернутися до неї, якщо з'явиться поведінка зі станами
  (мораль, відступ).
- **Бібліотека збережень** (як Chickensoft SaveFileBuilder чи Serialization) окупається, коли стан розкиданий по
  багатьох вузлах і кожен зберігає свій шматок. У нас увесь стан місії тримає `Colony`, тож один знімок-DTO
  (`MissionSave`) на `System.Text.Json` — менше коду й жодної нової залежності. Chickensoft.Serialization ще й
  потребує свого генератора коду й атрибутів на кожному типі.
- **Бібліотека зі своїм світом** (плагіни рельєфу Terrain3D, HTerrain) не підходить, якщо не знає нашої сітки
  клітинок, пошуку шляху й будівництва: логіка гри живе на клітинках, і плагін довелося б з нею зшивати.
- **Плагін на GDScript** для гри не підходить узагалі: у релізному рушії немає GDScript. Плагін редактора (як
  `addons/android_export/`) — можна, у збірку гри він не потрапляє.

## Що є в релізному рушії

Реліз для Android збирається на полегшеному рушії: Godot 4.7.2, зібраний з вихідного коду без модулів і класів, яких
гра не використовує. Рецепт — `tools/godot_template/` (`kingdom_of_cossacks_profile.py` — модулі, причина в коментарі
біля кожного; `kingdom_of_cossacks.gdbuild` — класи). Як перезібрати — [Android](../developer-guide/android.md).

Вимкнено, серед іншого:

- **модулі:** GDScript, RegEx Godot (у C# є свій `Regex`), фізика й навігація (пошук шляху — `AStarGrid2D`),
  завантаження картинок і glTF під час гри, ogg, mp3 і відео, TLS, WebSocket, WebRTC, UPnP, CSG, GridMap, XR,
  візуальні шейдери;
- **класи:** 2D-вузли й TileMap, `TextEdit`, `Tree`, `ItemList`, `TabContainer`, `TabBar`, `SpinBox`, `OptionButton`,
  `ColorPicker`, `FileDialog`, `MenuButton`, `NinePatchRect`, `TextureProgressBar`, `VideoStreamPlayer`, `Decal`,
  `ReflectionProbe`, ефекти аудіошин та ін.

Те, що спирається на вимкнене, працює в редакторі й налагоджувальній збірці, але не в релізі. Тож узяв новий клас
чи модуль Godot — звір зі списком і перевір саме релізну збірку; бракує — перезбери рушій. Вимикати частини рушія,
що вирізають методи з класів, які лишаються (`disable_physics_*`, `disable_navigation_*`, `disable_xr`, `disable_3d`,
`disable_advanced_gui`), не можна: GodotSharp у статичному конструкторі шукає всі методи класу й падає, якщо
котрогось немає.

## Залежності зараз

**Пакети NuGet** (`kingdom_of_cossacks.csproj`):

| Пакет | Версія | Ліцензія | Навіщо | Чи йде в гру |
|---|---|---|---|---|
| `Godot.NET.Sdk` | 4.7.2 | MIT | рушій і збірка C# | так |
| `Roslynator.Analyzers` | 5.0.1 | Apache-2.0 | аналіз і спрощення коду під час збірки | ні, `PrivateAssets="all"` |
| `gdUnit4.api` | 5.0.0 | MIT | тести в рушії Godot | ні, лише `Debug` |
| `gdUnit4.test.adapter` | 3.0.0 | MIT | запуск тестів через `dotnet test` | ні, лише `Debug` |
| `gdUnit4.analyzers` | 1.1.0 | MIT | перевірки коду тестів | ні, лише `Debug` |
| `Microsoft.NET.Test.Sdk` | 17.14.1 | MIT | середовище `dotnet test` | ні, лише `Debug` |

**Шрифти й графіка:**

| Що | Ліцензія | Навіщо | Де |
|---|---|---|---|
| Rubik | SIL OFL 1.1 | текст інтерфейсу | `assets/fonts/Rubik-Variable.ttf`, ліцензія — `Rubik-OFL.txt` |
| Kurale | SIL OFL 1.1 | заголовки | `assets/fonts/Kurale-Regular.ttf`, ліцензія — `Kurale-OFL.txt` |
| Значки game-icons.net (Lorc, Delapouite, Skoll, Sbed) | CC BY 3.0 | ресурси, воїни, дії | `assets/icons/`, автор кожного — `assets/icons/CREDITS.md` |
| KayKit Medieval Hexagon Pack 1.0 | CC0 | пеньки й брили скель | `assets/models/kaykit_medieval_hexagon/` |
| KayKit Forest Nature Pack 1.0 | CC0 | форма дерев | `assets/models/kaykit_forest/` |
| «Horse» від Quaternius | CC0 | скелет і анімації коня | `horse.glb`, запис у `assets/models/generated/CREDITS.md` |

Згенеровані моделі (`assets/models/generated/`) зроблено на платній підписці Tripo: права на них наші, згадки не
потребують. Референси з Wikimedia Commons (CC BY-SA) лишаються в `__art/` поза репозиторієм і в гру не йдуть. Значок
`caret_up.svg` намальовано самим.

**Інструменти** (у гру не йдуть, `tools/` виключено з експорту):

| Що | Ліцензія | Хто бере |
|---|---|---|
| Python 3, лише стандартна бібліотека | PSF | `tools/locale/update_po.py` (крок «Переклади» в `check.ps1`) |
| Pillow | MIT-CMU (HPND) | `tools/art/advisor_portrait.py`, `commons.py`, `compare.py`, `glb_box_parts.py` |
| numpy | BSD-3-Clause | `tools/art/first_person_viewmodels.py`, `glb_box_parts.py`, `glb_remove_shards.py`, `glb_turn_clip.py` |
| trimesh | MIT | `tools/art/glb_remove_shards.py` |

## Як додати залежність

1. Пройди правило вибору вище. Запиши, чому вбудованого не вистачає.
2. Перевір ліцензію й те, що бібліотека працює на Android.
3. Пакет NuGet — `PackageReference` з точною версією в `kingdom_of_cossacks.csproj`. Потрібне лише для розробки —
   `PrivateAssets="all"` або група `Condition=" '$(Configuration)' == 'Debug' "`, щоб воно не потрапило в експорт.
4. Графіка чи шрифт — файл ліцензії або рядок у `CREDITS.md` поруч з файлами.
5. Перевір релізну збірку, а не лише налагоджувальну, і запусти `tools/check.ps1`.
6. Допиши рядок у таблицю «Залежності зараз».

## Титри в грі

Авторів і ліцензії гра показує на сторінці «Про гру» головного меню (`MainMenu.ShowAbout`): авторів значків
game-icons.net (CC BY 3.0 вимагає їх назвати), шрифти, набори KayKit і коня Quaternius, Godot і .NET, а також
складники рушія з їхніми ліцензіями й текст ліцензії Godot (`Engine.GetCopyrightInfo`, `Engine.GetLicenseText`).
Додав залежність, яка вимагає згадки, — допиши рядок і туди.
