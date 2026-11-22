# 3D-моделі

Які моделі є в грі і звідки вони: набори KayKit, згенеровані в Tripo, зібрані кодом. Як їх описує
`data/models/models.json`, у якому масштабі вони стоять, як модель потрапляє в гру і як влаштовані анімації.
Як зробити нову модель — у [Генерації моделей](generating-models.md), покроковий чекліст підключення — у
[Додати модель](../extending/add-a-model.md).

## Звідки що

| Що | Звідки | Де підключено |
|---|---|---|
| Будівлі всіх рівнів | генерація, `assets/models/generated/` | `buildings` у `models.json` |
| Частокіл, брама, вал фортеці | код (`BuildingModels`): колоди стикуються з сусідніми клітинками | — |
| Будівля без запису в `models.json` | код: коробка кольору будівлі з балансу (`color`), поки моделі немає | — |
| Жителі | генерація: `peasant.glb`, `peasant_woman.glb` | `characters`; без запису — капсула з головою з коду |
| Воїни, кінь, зброя, кобза, гармата, чайка | генерація | сцени `scenes/units/<тип>.tscn` |
| Вантаж у руках жителів | генерація: `carry_*.glb` | `carry`; без файлу — значок ресурсу над головою |
| Дерева | KayKit Forest Nature Pack, кольори наші | `trees` |
| Брили скель, пеньки вирубаного лісу | KayKit Medieval Hexagon | `rocks`, `stump` |
| Трава, кущі, квіти, земля, вода | код і шейдери (`Nature`, `shaders/`) | [Рендер](../architecture/rendering.md) |

## Набори KayKit

**KayKit Medieval Hexagon Pack 1.0** (CC0) лежить у `assets/models/kaykit_medieval_hexagon/`. Уся геометрія набору бере
одну текстуру-палітру `hexagons_medieval.png`. У грі з нього лише брили `decoration/nature/rock_single_C`, `_D`, `_E`
(22–71 трикутник) і пеньок `tree_single_A_cut` (16). `ModelLibrary.Mesh` зливає кожну модель в одну сітку для
MultiMesh, а брили й пеньки KayKit удвічі менші за нашу клітинку, тож `WorldMap.NatureScale` = 1,9.

Решта набору (будинки в чотирьох кольорах, плитки, речі, пагорби, гори, хмари, дерева) лишається в репозиторії для
галереї моделей, але гра її не бере й у збірку вона не йде (див. [Виключення з експорту](#виключення-з-експорту)). Гори й пагорби там
шестикутні під гекс-сітку, а дерева й будинки замінено своїми.

**KayKit Forest Nature Pack 1.0** (CC0) — у `assets/models/kaykit_forest/` лише чотири дерева й текстура:

| Порода (`trees`) | Файл | Трикутників | `height`, м | `width` |
|---|---|---|---|---|
| `oak` — дуб | `Tree_1_A_Color1.gltf` | 530 | 2,7 | 0,9 |
| `birch` — береза | `Tree_2_B_Color1.gltf` | 492 | 3,1 | 0,65 |
| `pine` — сосна | `Tree_4_B_Color1.gltf` | 522 | 3,4 | 1 |
| `spruce` — ялина | `Tree_4_A_Color1.gltf` | 404 | 2,9 | 1,25 |

З набору береться лише форма. Текстура там — вертикальні смуги-градієнти: листя у верхній чверті (v < 0,25), кора в
другій. `Nature.FromFile` за v фарбує вершини палітрою породи, позначає листя (альфа 1: його гойдає вітер і фарбує
відтінок екземпляра) і будує LOD (`ImporterMesh.GenerateLods`). Дерево з набору важче за дерево коду, тож дальні
квадрати лісу малюються спрощеними. Крону звужено чи розширено (`width`) до ширини дерева коду: ширша крона — більше
пікселів і тіні, а це час GPU. Порівняти з деревами коду — прапорець `--code-trees`. Кущі й трава — свої, з коду,
каміння — з Hexagon, тож решта Forest-набору не потрібна.

## Згенеровані моделі

Усі лежать у `assets/models/generated/`, зроблені в Tripo ([Генерація моделей](generating-models.md)). Tripo нормує модель:
найбільший бік = 1, низ на y = 0, середина основи в (0; 0). Перед моделі — `+Z`; будівлі, що дивляться інакше,
повертає `front_yaw`.

**Будівлі** (1814–3847 трикутників):

| id будівлі | Файли за рівнями |
|---|---|
| `guild_hall` | `ratusha_1`, `ratusha_2`, `ratusha_3` |
| `settlement` | `khata_1`, `khata_2`, `khata_3` |
| `lumberman`, `quarry`, `farm`, `forge`, `well`, `barracks`, `tavern` | `<id>_1`, `<id>_2`, `<id>_3` |
| `fishing_hut`, `bakery` | `<id>`, `<id>_2`, `<id>_3` |
| `storage_shed` | `storage`, `storage_2`, `storage_3` |
| `watchtower` | `watchtower_1`, `watchtower_2` |
| `windmill`, `school`, `market`, `powder_mill`, `foundry`, `saltpeter_works`, `stud_farm`, `shipyard` | `windmill_ua`, `church`, `market`, `powder_mill`, `foundry`, `saltpeter`, `stable`, `shipyard` |
| `royal_barracks` | `royal_outpost` на всіх трьох рівнях, що вищий — то більший (`building_scale` 1 / 1,1 / 1,2) |

Частина будівель має normal map (текстури `*_normal.*`): їх зроблено з детальної моделі, рельєф якої Tripo запік у
текстуру. Це ті, що імпортуються через `pbr_post_import.gd` (див. [Імпорт](#імпорт)).

**Люди й воїни** — зріст 1, обличчям у `+Z`, скелет Mixamo (65 кісток `mixamorig:*`; у Godot — `mixamorig_*`):

| Файл | Хто | Трикутників | Кліпи |
|---|---|---|---|
| `cossack`, `royal_soldier` | козак, жовнір | 1904, 1885 | `idle`, `walk`, `run`, `shoot`, `slash`, `fall` |
| `gunner`, `royal_gunner` | гармаш, коронний гармаш | 1917, 1914 | `idle`, `walk`, `run`, `fire_cannon`, `fall` |
| `cavalry`, `hussar` | вершник (без коня), гусар | 1908, 1956 | `ride_idle`, `ride_trot`, `ride_slash`, `ride_death` |
| `kobzar` | кобзар без кобзи | 1862 | `idle`, `walk`, `sit`, `sing_01`, `fall` |
| `kharakternyk` | характерник, 68 кісток (ще `wolf_head`, `cape_L`, `cape_R`) | 5978 | `idle`, `walk`, `run`, `fall`, `shoot`, `slash`, `cast` |
| `peasant`, `peasant_woman` | житель, жителька | 1956, 1912 | `idle`, `walk`, `run`, `carry`, `chop`, `dig`, `lift_heavy`, `fall` |
| `horse` | кінь, скелет Quaternius (50 кісток) | 1946 | `idle`, `idle_2`, `idle_headlow`, `eating`, `walk`, `gallop`, `death` та ще 6 |

`fall` — смерть: падає й лишається лежати. Модель воїна — без зброї в руках: зброя окремими файлами.

**Речі:** зброя `weapon_musket`, `weapon_sabre`, `weapon_pistol`, `weapon_lance`, `weapon_linstock` (472–490 трикутників;
лежать навскіс у площині XY: руків'я біля (−0,5; 0), кінець біля (0,5; ~1)); кобза `instrument_kobza` (1039, гриф уздовж
`+X`, корпус у `−X`); польова гармата `cannon_field` (1786, ствол уздовж X, дуло в `+X`); 16 вантажів `carry_*`
(492–751); чайка `chaika` (3458: корпус і вісім весел окремими вузлами `oar_L1…L4`, `oar_R1…R4`, кліпи `idle`, `row`,
`fire`, `sink`).

## `models.json`

`data/models/models.json` розбирає `ModelLibrary.Def` (клас `ModelsDef`, `scripts/visual/ModelLibrary.cs`).

| Ключ | Що означає |
|---|---|
| `kaykit_root` | тека набору Hexagon для коротких назв |
| `scale`, `footprint` | спільний масштаб будівель (2) і найбільша ширина в клітинці, м (1,9) |
| `buildings` | id будівлі → файл на кожен рівень; бракує рівня — останній |
| `building_scale` | id → множник розміру за рівнями поверх `scale` і `footprint` (комора 0,8, ратуша 1,2 / 1,1 / 1) |
| `front_yaw` | поворот моделі навколо Y, градуси (+ — проти годинникової згори), щоб перед дивився в `+Z`; ключ — id (усі рівні) або назва файлу (один рівень, важить більше) |
| `attachments` | назва файлу → сцени, вкладені в модель (вода в криниці): `scene`, `position`, `scale` в одиницях моделі |
| `spots` | двері й робочі місця жителів (`door`, `work[]`: `position`, `facing`, `clip`); ключ — назва файлу або id |
| `enter` | у які будівлі жителі заходять крізь двері (склади, хати, корчма, школа, курінь) |
| `character_height`, `characters` | зріст жителя, м (0,7); `townie` / `townette` → файл моделі |
| `carry_size`, `carry` | розмір вантажу по найбільшому боку, м (0,3); id ресурсу (як значки, плюс `water`) → файл |
| `trees` | порода → `model`, `height`, `width` |
| `stump`, `rocks` | пеньок вирубаного лісу й брили скель (назви KayKit) |

Назва файлу в `buildings`, `stump`, `rocks` читається так (`ModelLibrary.ResolvePath`): `res://…` — повний шлях, інше —
шлях від `kaykit_root` без розширення `.gltf`. Модель будівлі однакова для всіх сторін, чия вона — показує прапор
над дахом. Як підбирати `spots` і `front_yaw` — у
[Додати модель](../extending/add-a-model.md); що жителі роблять на цих місцях — в [Економіці](../game-design/economy.md).

## Масштаби

| Що | Розмір | Де задано |
|---|---|---|
| Клітинка карти | 2 × 2 м | `WorldMap.TileSize` |
| Будівля | `min(scale, footprint / ширша сторона) × building_scale`: модель Tripo завширшки 1 стає 1,9 м (хата ~1,25 м заввишки), вузька й висока (вежа) — ×2, тобто 2 м заввишки | `ModelLibrary.Fit` |
| Воїн | ~0,7 м: корінь `unit_view.tscn` 0,4 × модель 1,75 | `unit_view.tscn`, вузол `Model` у сцені воїна |
| Житель | 0,7 м | `character_height` |
| Кінь | ~0,75 м заввишки, ~0,9 м завдовжки: вузол `Horse` × 2,2 | `cavalry.tscn`, `hussar.tscn` |
| Вершник у сідлі | `Rider` × 1,75 у вузлі `Horse/Saddle/Seat` (знімає ×100 арматури Quaternius) | там само |
| Чайка | ~2,9 м завдовжки: корінь 0,9 × `Boat` 3,2 | `chaika.tscn` |
| Гармата | ~0,8 м: корінь 0,4 × `Cannon` 2,5 × модель 0,8 | `gunner.tscn`, `royal_gunner.tscn`, `cannon.tscn` |
| Вантаж у руках | 0,3 м по найбільшому боку | `carry_size` |
| Дерева, кущі, трава, пеньки | × 0,6 і ±20 %: дерево `height` 2,7–3,4 стає ~1,6–2 м, трохи вище за хату | `WorldMap.PlantScale` |
| Брили й пеньки KayKit | × 1,9 (брили ще × 0,9–1,5, пеньки — ще × `PlantScale`) | `WorldMap.NatureScale` |

Камера наближається до 4 м (`StrategyCamera.MinDistance`), тож моделі мають читатися й зблизька, але головне —
силует з відстані.

## Як модель потрапляє в гру

**Будівля.** `Building.View` просить `ModelLibrary.Building(id, level, faction)`; немає запису чи файлу (частокіл,
брама, вал, нова будівля без моделі) — `BuildingModels.Build`. Модель з файлу загорнуто так:

```
Model            (meta: height, size, enter)
└─ Front         поворот front_yaw
   ├─ <GLB>      масштаб Fit, низ на землі, по центру клітинки
   │  └─ сцени з attachments
   └─ Spots      рамка файлу моделі: Marker3D Door, Work1, Work2… (meta clip)
```

Берегові будівлі (`placement: shore`) гра повертає передом до води (`WorldMap.WaterYaw`). Нова будівля «виростає» з
землі: `ConstructionReveal` підміняє матеріали шейдером `shaders/construction.gdshader` (видно лише нижче зрізу), а
навколо стоїть риштування `scenes/buildings/scaffold.tscn` (`Visual.Scaffold`). Обертаються лише окремі вузли моделі з
назвами `_fan`, `_saw`, `_wheel` (`ModelLibrary.FindSpinner`); у згенерованих моделях таких вузлів поки немає.

**Житель.** `ModelLibrary.Character` масштабує модель до `character_height` і загортає в `Visual.Actor`: той сам
перемикає `idle` / `walk` за рухом, з вантажем іде `carry`, на робочому місці — кліп з `spots`. Вантаж —
`Visual.CarryProp` у сцені `scenes/people/carry.tscn`: модель у вузлі `Hands` перед грудьми або значок у вузлі `Icon`.

**Воїн** — сцена `scenes/units/<тип>.tscn`, успадкована від `unit_view.tscn` (скрипт `UnitView`, кільце `%Ring`, смужка
`%Bar`). Масштаб, сідло, зброю й кліпи правлять у редакторі, а не в коді:

- модель — `Model`; у кінних `Horse` з `Saddle` (`BoneAttachment3D` на кістці `Torso2`) → `Seat` → `Rider`; у чайки `Boat`;
- зброя — `RightHand` (`BoneAttachment3D`, кістка `mixamorig_RightHand`, зовнішній скелет `../Armature/Skeleton3D`) з GLB
  зброї: `Musket` / `MusketAim`, `Linstock` / `LinstockAim`, `Lance`, `Sabre`, `Pistol`; кобза кобзаря — `Back/Kobza` і
  `Chest/Kobza` на кістці `mixamorig_Spine2`; гармата — вузол `Cannon` (`scenes/units/cannon.tscn`: `Body/Model`, `Smoke`, `Flash`);
- `AnimationTree` під кожною моделлю: перехід `state` (`still` / `moving` / `die`, у кобзаря ще `act`), поверх — OneShot
  `action` ← TimeScale `action_speed` ← кліп `attack`; у характерника ще `melee` (кліп `slash`) і `cast`;
- `PropsTree` і `Props` — ті самі стани для речей: поза зброї в кисті по кадрах, видимість кобзи, віддача й дим гармати.
  Бібліотеку `scenes/units/props/<тип>.tres` генерує `tools/art/unit_props.gd`.

`UnitView` лише перемикає стани й запускає дію, назв кліпів не знає. Подробиці — у [Бою](../architecture/battle.md).
Вигляд від першої особи бере сцени `scenes/units/first_person/<тип>.tscn`.

## Анімації

- Усі кліпи **на місці** (stay in place): рух задає гра.
- **Зациклення** — в імпорті GLB: `<назва>.glb.import` → `_subresources` → `animations` → `<кліп>` →
  `settings/loop_mode` (у редакторі: Advanced Import → кліп → Loop Mode). По колу — стояння, хода, біг, робота,
  `sing_01`, `ride_idle`, `ride_trot`, стояння й рух коня; смерть і удари — раз.
- **Зрізи** — там само (`slices/amount`, `slice_N/name|start_frame|end_frame`, 30 кадрів/с). Зараз один: у кобзаря
  `sing_01` → `sing_short` (кадри 22–60), зациклений стан `act`.
- **Стиснення кліпів** — `nodes` → `PATH:AnimationPlayer` → `compression/enabled` в усіх людей і коня.
- **Темп дії** — у сцені: `parameters/action_speed/scale` (нижня межа; у кінних 0,5, щоб удар було видно). Кліп
  `fire_cannon` гармашів грає задом наперед (`play_mode = 1`): постріл — на початку дії.
- **Кінь:** меш наш (Tripo), а скелет і 13 анімацій — з коня Quaternius. Суглоби вписано в нашу модель скриптом
  `tools/art/retarget_horse.py`, ваги шкіри скопійовано з найближчих вершин.
- **Чайка:** Tripo не будує скелет для човна, тому весла й кліпи збирає `tools/art/build_chaika.py`.
- Поза кадром анімації не просуваються, далекі — рідше (`Visual.AnimationLod`, [Рендер](../architecture/rendering.md)).

## Імпорт

- `scripts/import/model_post_import.gd` — усім матеріалам анізотропний фільтр із mipmaps (інакше текстури під кутом
  камери розмиваються). Типовий для всіх сцен (`[importer_defaults]` у `project.godot`, разом із `generate_lods`).
- `pbr_post_import.gd` — для моделей з PBR (normal map): прибирає текстуру metallic/roughness (метал 0, шорсткість
  0,95), лишає normal map. Дві текстури замість трьох, а на око різниці немає. Канал шорсткості — зелений у всіх:
  він входить у ключ шейдера, тож усі такі будівлі ділять один шейдер.
- `double_sided_post_import.gd` — двосторонні матеріали: складки сітки (`barracks_2`) чи двосторонній матеріал у
  самому GLB (`kharakternyk`: тонкі плащ і капелюх). Ще вмикає карту нормалей без текстури (пласка типова, вигляд
  той самий) і зелений канал шорсткості: ключ шейдера тоді як у будівель з `pbr_post_import.gd`, і рушій не тримає
  для однієї моделі окремий шейдер (~5 МБ на телефоні, [performance.md](../developer-guide/performance.md#память)).
- Ключі шейдерів усіх моделей перевіряє `ModelsTest.ModelMaterialsShareFewShaders`: модель з новим ключем
  (двостороння, прозора, без фільтра…) — помилка, доки її матеріал не приведено до наявного ключа.
- Текстури: VRAM-стиснення з mipmaps, normal map — `compress/normal_map=1`. Розмір обмежено `process/size_limit`:
  будівлі, люди, кінь, зброя, кобза — 512, вантаж — 256, чайка — без обмеження (її видно зблизька).
- Палітри KayKit (`decoration/nature/hexagons_medieval.png`, `kaykit_forest/forest_texture.png`) — без втрат, без
  mipmaps, `process/size_limit=256` замість 1024 з набору. Текстура без втрат іде у відеопам'ять нестиснутою: 1024 px —
  4 МБ кожна, 256 px — 0,25 МБ. Плавні градієнти палітри при зменшенні не міняються, а текстуру дерев гра й не малює:
  `Nature.FromFile` бере з неї лише v вершини, але текстура вантажиться разом із моделлю.
- Зброя не кидає тіні: `mesh_instance/cast_shadow = 0` в імпорті `weapon_*.glb`.

## Виключення з експорту

`exclude_filter` обох збірок Android (`export_presets.cfg`) не бере текстури шорсткості `assets/models/generated/*_rm.png`
і `chaika_2.png`, а з KayKit Hexagon — `buildings/*`, `tiles/*`, `decoration/props/*`, хмари, пагорби, гори, брили A і B,
дерева й воду. Тест `ExportTest` перевіряє, що фільтр не зачепив нічого, що бере гра (моделі з `models.json`, сцени й усі
їхні залежності).

## Тести

- `ModelsTest.EveryModelExistsAndFitsTheBudget` — кожен файл з `models.json` існує, будівля ≤ 6000 трикутників, брила
  чи пеньок ≤ 400, дерево ≤ 600, `attachments` і `carry` вказують на справжні моделі й значки.
- `ModelsTest.EveryUnitTypeHasAnAnimatedScene` — кожен тип воїна має сцену зі станами й дією, кліпи графа є в моделі.
- `ModelsTest.UnitPropsFollowTheModel` — `PropsTree` має ті самі стани й довжину дії, що й модель.
- `ModelsTest.ModelTexturesAreSizeLimited`, `TreesFromFilesKeepLeafColorsAndLods`; `SpotsTest` — ключі `spots`,
  `front_yaw`, `enter` і кліпи місць.

Подивитися все разом — вітрина моделей `scenes/model_showcase.tscn` (у меню, коли ввімкнено `game/debug/menu_tools`):
розділи «Будівлі», «Табір», «Військо», «Жителі», «Речі», «Природа», «Анімації», «Робота», кнопка «Місця». Теку файлів
сіткою — `scenes/model_gallery.tscn -- --gallery=<тека>`. Прапорці — у [Командному рядку](../developer-guide/command-line.md).

## Відомі обмеження

- У згенерованих будівлях крила вітряка й водяні колеса — одна сітка з будинком, тож не крутяться.
- Кліпи Tripo робились без зброї, кисть у них крутиться по-різному. Тому пози зброї рахує `unit_props.gd`, а жорстко
  прикріплена зброя (шабля, спис, пістоль) ідеально лягає не в кожному кадрі.
- Кліпи людей довгі (`idle` 15,3 с, `dig` 16,4 с, `lift_heavy` 19,5 с): кожен — одна довга дія, коротшої петлі в них немає.
- Жителі анімуються через `AnimationPlayer` (`Visual.Actor`), а не сценами з `AnimationTree`, як воїни.
