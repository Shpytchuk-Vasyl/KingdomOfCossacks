# Нова модель

Як підключити готовий 3D-файл до гри: будівлю, воїна, жителя, вантаж у руках чи дерево. Як модель зробити
(картинка → 3D → скелет), описано в [Генерації моделей](../art/generating-models.md), які набори вже є й у якому
масштабі — у [Моделях](../art/models.md).

## Перед початком

- **Куди класти.** Згенеровані моделі — `assets/models/generated/<назва>.glb`; набори KayKit —
  `assets/models/kaykit_medieval_hexagon/` і `assets/models/kaykit_forest/`. Назва — англійською, `snake_case`;
  рівні будівлі — `<назва>_1`, `<назва>_2`… (`tavern_1.glb`).
- **Бюджет** (`ModelsTest`): будівля — до 6000 трикутників, скеля чи пеньок — до 400, дерево — до 600. Текстури
  згенерованих моделей — не більші за 512 px, вантажу в руках — 256 px.
- **Ліцензія.** Модель — лише з платної підписки Tripo: права наші, запису не треба. Чуже (модель, скелет чи анімації
  з іншого набору) — рядок у `assets/models/generated/CREDITS.md` з джерелом і ліцензією.

## Кроки

### Імпорт

Godot імпортує файл сам: у редакторі або командою `--import`, яку виконує `tools/check.ps1` (крок «Імпорт
ресурсів»). Що налаштувати в Advanced Import:

- **скрипт імпорту** (`import_script/path`). Типовий — `scripts/import/model_post_import.gd` (анізотропний фільтр
  текстур; заданий у `[importer_defaults]` `project.godot`). Будівля з PBR (normal map + metallic/roughness) —
  `pbr_post_import.gd`: прибирає текстуру metallic/roughness, лишає normal map. Модель, у якої після ретопології
  трикутники лягли лицем усередину й крізь дах видно землю, — `double_sided_post_import.gd`;
- **розмір текстур**: кожній витягнутій картинці (`*_basecolor.jpg`, `*_normal.jpg`) — Import → Process → Size
  Limit 512 (вантажу `carry_*` — 256). Без цього впаде `ModelsTest.ModelTexturesAreSizeLimited`;
- **зациклення кліпів** людей і воїнів: Animations → `idle`, `walk`, `run` → Loop Mode.

### Будівля

1. **Файл на рівень.** `data/models/models.json` → `buildings.<id будівлі>` — список на рівні:

   ```jsonc
   "tavern": ["res://assets/models/generated/tavern_1.glb", "res://assets/models/generated/tavern_2.glb", "res://assets/models/generated/tavern_3.glb"],
   ```

   Файлів менше, ніж рівнів, — вищі рівні показують останній. Назва — `res://…` (будь-який файл) або шлях від
   `kaykit_root` без розширення. Модель одна для всіх сторін: чия будівля — показує прапор. Немає запису — модель з
   коду (`BuildingModels.Build`).

2. **Розмір.** Усі моделі масштабуються однаково (`scale`) і вписуються в клітинку (`footprint`). Окрема
   будівля — `building_scale.<id>`: множник на кожен рівень (`"storage_shed": [0.8]`).

3. **Поворот.** Перед моделі має дивитися в +Z. Якщо ні — `front_yaw` у градусах (плюс — проти годинникової, якщо
   дивитися згори): ключ — id будівлі (усі рівні) або назва файлу (лише цей рівень, важить більше). Будівлі на
   березі гра сама повертає передом до води — `front_yaw` лише робить +Z справжнім передом.

4. **Де стоять жителі.** `spots.<файл або id>`: `door` і `work[]` з `position` (в одиницях моделі від середини
   основи, `[x, z]` або `[x, y, z]`), `facing` і `clip` (`idle`, `chop`, `dig`, `lift_heavy`). Немає запису — двері
   посередині переду, працюють біля них. `enter` — будівлі, куди заходять крізь двері (склади, хати, корчма).
   `attachments` — сцени, вкладені в модель (вода в криниці). Підібрати допомагає вітрина (нижче), кнопка «Місця».

5. **Те, що крутиться.** Лопаті й колеса обертаються, лише якщо це окремі вузли з `_fan`, `_saw` чи `_wheel`
   у назві (`ModelLibrary.FindSpinner`). У згенерованих моделях це одна сітка з будинком, тож вони стоять.

### Воїн

Воїни — не в `models.json`, а сцени `scenes/units/<id типу>.tscn` (`UnitView.ScenePath`):

1. Scene → New Inherited Scene від `scenes/units/unit_view.tscn` (там скрипт `UnitView`, кільце `%Ring`
   і смужка `%Bar`), зберегти під id типу.
2. Вузол `Model` — екземпляр GLB; масштаб — у його `transform` (рівняй на `cossack.tscn`). Кінний воїн —
   `Horse`, а вершник `Rider` на `Horse/Saddle/Seat` (як у `cavalry.tscn`).
3. `Model/AnimationTree` з графом (BlendTree) такого вигляду:

   ```
   idle ─┐
   walk ─┼─ state (still / moving / die) ──┐
   fall ─┘                                 ├─ action (OneShot) ── output
   attack ── action_speed (TimeScale) ─────┘
   ```

   Входи `state` — `still`, `moving`, `die` (і `act` для довгої дії, як пісня кобзаря), `anim_player` — плеєр
   моделі. Воїн на воді (чайка) обходиться без `die` і дії.
4. Зброя — `BoneAttachment3D` `RightHand` на кістці кисті, у ньому сцени зброї (`Musket`, `Sabre`…).
5. Пози зброї по станах (`Props` і `PropsTree`) генерує `tools/art/unit_props.gd`: додай тип у словник `UNITS`
   і запусти `godot --headless --path . --script res://tools/art/unit_props.gd -- <id>`. Після зміни кліпів
   запускай знову — `ModelsTest.UnitPropsFollowTheModel` стежить, щоб довжина дії збігалася.
6. Вигляд від першої особи — окрема сцена `scenes/units/first_person/<id>.tscn` зі зброєю в кадрі (необов'язкова).

### Жителі, вантаж, природа

- **Жителі** — `characters.townie` і `characters.townette`, зріст — `character_height`. Потрібні кліпи `idle`,
  `walk` і ті, що в `spots` (`chop`, `dig`, `lift_heavy`): `SpotsTest` перевіряє, що вони є в обох моделях.
- **Вантаж у руках** — `carry.<id ресурсу>` (ключ — назва значка з `assets/icons`, плюс `water`), розмір по
  найбільшому боку — `carry_size`. Немає файлу — житель несе значок над головою.
- **Дерева** — `trees.<порода>` (`oak`, `birch`, `pine`, `spruce` — перелік `TreeKind`; нова порода — ще й у
  `propertyNames` поля `trees` у `models.schema.json`) з `height` і `width`;
  `stump` і `rocks` — шляхи в наборі KayKit від `kaykit_root` (`decoration/nature/rock_single_C`).

### Подивитися

Вітрина моделей — `scenes/model_showcase.tscn` (у меню — з `game/debug/menu_tools=true`): усі будівлі всіх рівнів,
табір, військо, жителі, природа й анімації, з назвою файлу й кількістю трикутників. WASD, коліщатко, Q / E,
клавіші 1–8 — розділи; знімок: `-- --section=3 --snap=C:/шлях/shot.png`.

### Збірка для гравця

`export_presets.cfg` → `exclude_filter` (в усіх пресетах: Android, емулятор, Windows) не пускає в збірку зайве: сцени для розробки, карти
`*_rm.png` (їх прибирає `pbr_post_import.gd`), більшу частину набору KayKit. Беручи файл KayKit з виключеної теки,
виправ фільтр в усіх пресетах — інакше на телефоні модель мовчки зникне. `ExportTest` це ловить: він збирає все,
що бере гра (сцени, файли з `models.json` і їхні залежності), і падає, якщо щось із цього виключено.

## Тести

- `ModelsTest.EveryModelExistsAndFitsTheBudget`: ключ у `buildings` — справжня будівля, файл є для обох сторін,
  трикутників не більше бюджету, `attachments` посилаються на наявні файли й сцени, `carry` — на наявні значки.
- `ModelsTest.EveryUnitTypeHasAnAnimatedScene`, `UnitPropsFollowTheModel`, `TreesFromFilesKeepLeafColorsAndLods`,
  `ModelTexturesAreSizeLimited`.
- `SpotsTest`: ключі `spots`, `front_yaw`, `enter` — справжні будівлі чи файли, кліпи є, маркери стоять як задано.
- `ExportTest`: нічого потрібного не виключено зі збірки.

## Чекліст

- [ ] Файл у `assets/models/generated/` (чи KayKit), рядок у `CREDITS.md`
- [ ] Скрипт імпорту (PBR → `pbr_post_import.gd`), Size Limit текстур, зациклені кліпи
- [ ] Будівля: `buildings`, за потреби `building_scale`, `front_yaw`, `spots`, `enter`
- [ ] Воїн: успадкована сцена, `AnimationTree` зі `state` і `action`, зброя, `unit_props.gd`
- [ ] Жителі, вантаж, дерева: відповідний ключ у `models.json`
- [ ] Подивився у вітрині
- [ ] `exclude_filter` в усіх пресетах не чіпає нового файлу
- [ ] `tools/check.ps1` зелений
