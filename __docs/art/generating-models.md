# Генерація моделей

Як зробити нову модель для гри: картинка в Nano Banana → 3D у Tripo → скелет і анімації в Tripo →
обробка GLB скриптами з `tools/art/` → перевірка. Нижче — налаштування, шматки запитів, що повторюються, і описи всіх
моделей, з яких зроблено нинішні. Що далі робити з готовим GLB — у [Додати модель](../extending/add-a-model.md).

## Перед початком

**Бюджет телефона** (межі ловить `ModelsTest`, див. [3D-моделі](models.md#тести)):

| Що | Ціль, трикутників | Межа тесту | Текстура в грі |
|---|---|---|---|
| Будівля | 2500–4000 | 6000 | 512 |
| Людина | ~2000 | — | 512 |
| Річ (зброя, вантаж) | ~500 | — | 512, вантаж 256 |
| Камінь, пеньок / дерево | — | 400 / 600 | — |

**Назва файлу** — англійська, малими літерами: `<будівля>_<рівень>`, `weapon_<що>`, `carry_<id ресурсу>`. Рівні 2–3
малюються від картинки попереднього рівня, тоді вони виглядають однією будівлею, що росте.

**Картинка-стиль** (друга картинка в запиті), щоб нове не випадало з решти:

| Що робимо | Стиль |
|---|---|
| Сільські будівлі: пекарня, комора, стайня, корчма, кузня, хліви, рибальня | `khata_1.jpg` — тоді стріхи однакові |
| Міські й військові будівлі | `ratusha_2.jpg` |
| Люди | `cossack.jpg` |
| Речі (вантаж, предмети) | `instrument_kobza.jpg`; `weapon_musket.jpg` Tripo відхиляє як «не відповідає правилам» |
| Чайка | `shipyard.jpg` — чайка на верфі й на воді однакова |

Усі вони — у підтеках `__art/generated/` (`buildings/`, `people/`, `props/`, `chaika/`) ([Графіка і звук](README.md#де-що-лежить)).

## Кроки

### 1. Референс

Шукаємо на Wikimedia Commons: фото музею в Пирогові, реконструкції Січі на Хортиці й цитаделі Батурина, картини
Брандта, Васильківського й Самокиша, гравюри Боплана, «Козака Мамая». Скрипт `tools/art/commons.py` знаходить файли й
складає аркуш мініатюр у `build/refs/`. Обраний референс кладемо в `__art/refs/`. У гру й репозиторій референси не
йдуть. Нема доброго фото — працює лише опис.

### 2. Картинка

Nano Banana (Tripo Studio → Image, модель Nano Banana Pro, або Google AI Studio), формат 1:1, чотири варіанти.

- Прикріпити дві картинки: **перша — референс, друга — стиль**. Без референсу — лише стиль.
- **Запит = початок + опис + хвіст** (див. [Шматки запиту](#шматки-запиту)). Описи англійською: обидва сервіси
  розуміють їх краще.
- **Людям** — ще вигляд збоку й ззаду: обраний варіант спереду — референсом, і два запити `side view` / `back view`.
  З трьох видів Tripo робить людину точніше.
- **Обираємо** той варіант, що найкраще читається здалеку: зменшити до ~64 px і покласти поруч з наявною моделлю.
  Людям — T-поза, кисті відкриті й не торкаються тіла, нічого в руках, накидка не закриває руки нижче ліктя (інакше
  автоскелет зліпить руку з накидкою).
- Не те — перегенерувати тим самим запитом або дописати в кінець виправлення з [таблиці вад](#типові-вади).
- **Кольори команд:** наші — у синьому, коронні — у червоному. З референсу беремо крій, зброю й поставу, а колір —
  з опису.

### 3. 3D-модель

**Tripo Studio → Image to 3D** (людям — Multiview з трьох картинок), модель H3.1, топологія **Triangle**, Ultra Mesh
вимкнено, текстура 2K, експорт GLB з текстурою 1k, **Private**. Квадову топологію не вмикати: з нею Tripo віддає лише FBX.

| Що | Як |
|---|---|
| Будівля | Polycount **60 000, PBR увімкнено** → панель **Retopo**: Triangle, Smart Mesh, **3000** (до 4000, якщо губляться деталі). Tripo запікає рельєф детальної моделі (колоди, гонт, каміння) у normal map; на 2500 трикутниках без нього стіни виходять зім'ятими |
| Будівля простіша, без рельєфу | Polycount 2500 (4000, якщо губляться деталі), PBR вимкнено |
| Людина | Multiview, Polycount **2000**, PBR вимкнено |
| Річ | Polycount 500–600, PBR вимкнено, без Retopo; кобза — як будівля, але Retopo 1000 |

Tripo губить тонкі деталі: колеса зі спицями, списи, жердини, мотузки, «волохату» стріху. Тому в описі все має бути
товстим (речення «Every part is thick…»). Якщо після Retopo на текстурі цятки чужого кольору — перетекстурувати в панелі
**Texture** з тієї ж картинки; normal map лишається. Polycount — ціль, а не межа: Tripo може трохи перевищити.

**Права.** Моделі для гри робимо лише на платній підписці Tripo: вони приватні, права на них наші, згадка в титрах не
потрібна. Безкоштовні моделі Tripo публічні, і сервіс лишає їх за собою, тож для гри їх не беремо.

### 4. Скелет і анімації

**Tripo → Rig → Animate:**

- Скелет **Mixamo**: 65 кісток `mixamorig:*`. Кістка `mixamorig:RightHand` обов'язкова: у неї гра вкладає зброю.
- Усі кліпи **на місці** (stay in place): ходу задає гра.
- **Назви кліпів — точно ті, що чекає сцена**, малими літерами: `idle`, `walk`, `run`, `fall`, далі за роллю (`shoot`,
  `slash`, `fire_cannon`, `ride_*`, `carry`, `chop`, `dig`, `lift_heavy`, `sing_01`, `cast`; повний список — у
  [3D-моделях](models.md#згенеровані-моделі)). Довгі назви з Tripo перейменувати.
- Пресети брати з тими самими тривалостями, що в козака (`idle` 15,33 с, `walk` 2,33 с, `run` 1,25 с, `fall` 3 с): тоді
  загін рухається однаково.
- Удари — ШІ-анімація Tripo за текстом, 1 с (коротше Tripo не дає, виходить 0,96 с). У кліпах зі зброєю права кисть
  стиснута весь час. Замах на початку — не біда: зайве обрізає зріз в імпорті. Приклади текстів (характерник):
  - `shoot`: *Standing still, the man quickly raises his right arm straight forward at shoulder height, aiming a
    one-handed flintlock pistol; the right hand stays closed in a firm grip the whole time. A short sharp recoil of the
    hand upward, then he holds the aim. The left hand rests on the belt. The feet do not move. Stay in place.*
  - `slash`: *Standing with feet apart, the man raises his right hand above his right shoulder, gripping a sabre, and
    makes one fast, powerful diagonal cut down and forward to the left, ending low in front of the left knee. The right
    hand stays closed in a grip the whole time. The left arm stays near the body. The feet do not move. Stay in place.*
  - `cast`: *Standing still, the man raises his open left palm in front of his face and sweeps it from right to left at
    eye level, as if casting a spell that hides him; the head bows a little. The right arm hangs relaxed at the side
    with a closed fist. The feet do not move. Stay in place.*
- Найкраще — один GLB з усіма кліпами. Якщо Tripo віддає ШІ-кліп окремим файлом, його канали переносять у головний GLB
  за іменами кісток.

**Не людина.** Кінь бере скелет і ручну анімацію коня Quaternius (CC0): `retarget_horse.py` вписує їхні суглоби в
нашу модель. Човен Tripo не ригує: корпус і весло малюються окремо, а весла й кліпи збирає `build_chaika.py`.

### 5. Перевірка перед здачею

- [ ] Трикутників у межах бюджету (`python tools/art/glb_io.py <файл>.glb` друкує трикутники, кістки, кліпи з
      тривалостями й типи текстур).
- [ ] Модель нормована: найбільший бік 1, низ на y = 0, середина основи в (0; 0); перед — у `+Z` (людина обличчям у
      `+Z`, зріст 1). Будівля, що дивиться вбік, — не біда: її повертає `front_yaw`.
- [ ] Людина: 65 кісток `mixamorig:*` з `mixamorig:RightHand`; кліпи з потрібними назвами, на місці.
- [ ] Людина: одна текстура кольору (JPEG 1k), без normal map і PBR; файл ~1 МБ.
- [ ] На моделі немає зброї, зайвих речей і відірваних шматків у повітрі; руки не зліплені з одягом у `walk` і ударах.
- [ ] Вади сітки виправлено скриптами нижче, оригінал Tripo збережено в `__art/models/`.
- [ ] Модель згенеровано на платній підписці Tripo; чуже в ній (скелет, анімації з іншого набору) — рядок у
      `assets/models/generated/CREDITS.md`.

## Обробка GLB

Скрипти в `tools/art/`. `glb_remove_shards.py`, `glb_box_parts.py` і `glb_turn_clip.py` переписують файл на місці, тож
спершу — `--dry` і копія оригіналу в `__art/models/`. Потрібні `numpy` і `Pillow`, для `glb_remove_shards.py` — ще
`trimesh`.

| Скрипт | Що робить | Запуск |
|---|---|---|
| `glb_io.py` | читає й пише GLB (JSON + бінарний блок); запущений з файлами, друкує для кожного трикутники, кістки, кліпи з тривалостями, типи текстур | `python tools/art/glb_io.py <файли.glb>` |
| `islands_lib.py` | читання доступів (accessors) GLB для інших скриптів | — |
| `glb_remove_shards.py` | прибирає відірвані уламки (≤ `--max` трикутників) вище `--ymin`; розмір буферів той самий | `python tools/art/glb_remove_shards.py <файл> --ymin=0.45 [--max=3] [--dry]` |
| `glb_box_parts.py` | замінює зім'яті після Retopo виступи (димарі, стовпчики) чистими коробками з кольором з текстури; `--flatten` вирівнює шви даху | `python tools/art/glb_box_parts.py <файл> --box=x0,x1,y0,y1,z0,z1 [--flatten] [--uv=u,v] [--dry]` |
| `glb_turn_clip.py` | розвертає кліп навколо вертикалі (ключі кістки `Hips`), щоб тіло дивилось як в `idle` | `python -E -P tools/art/glb_turn_clip.py <файл> <кліп> [--degrees=N] [--dry]` |
| `retarget_horse.py` | наша модель коня на скелеті й анімаціях коня Quaternius | `python -I tools/art/retarget_horse.py <наш.glb> <quaternius.glb> <вихід.glb>` |
| `build_chaika.py` | збирає `chaika.glb`: корпус, вісім весел окремими вузлами, кліпи `idle`, `row`, `fire`, `sink`; амплітуди й весла — константи вгорі | `python tools/art/build_chaika.py __art/models/chaika_hull.glb __art/models/chaika_oar.glb assets/models/generated/chaika.glb` |
| `unit_props.gd` | пози зброї в кисті по кадрах, кобза, гармата → `scenes/units/props/<тип>.tres`; запускати після зміни кліпів, зброї чи сцени | `godot --headless --path . --script res://tools/art/unit_props.gd [-- cossack royal …]` |
| `first_person_viewmodels.py` | сцени зброї від першої особи `scenes/units/first_person/<тип>.tscn`; правити `SPECS` у скрипті, бо запуск перезаписує сцени | `python tools/art/first_person_viewmodels.py` |
| `commons.py` | пошук на Commons і аркуш мініатюр у `build/refs/<запит>/sheet.jpg` | `python -E -P tools/art/commons.py search "<запит>" [кількість]` (ще `category`, `files`) |
| `compare.py` | згенерована картинка поруч з референсом, аркуші `build/refs/cmp_N.jpg` | `python -E -P tools/art/compare.py build/refs/cmp <шлях.png>=<File title> …` |

## Шматки запиту

**Початок з референсом:**

> Image 1 is a historical reference: take only the shapes, materials, clothing, weapons and colors from it, not its art style, camera angle or background. Image 2 is the art style reference. Draw in the style of image 2:

**Початок для рівня 2–3** (друга картинка — готовий попередній рівень; рядки з «Рівень» в описах нижче):

> Image 1 is a historical reference for details. Image 2 is the previous level of this building: keep its exact style, colors, materials, camera angle, background and lighting, and draw the next, bigger and richer version of it:

**Початок без референсу:**

> Use the attached image only as a style reference (same low poly look, same lighting and background). Draw a different building:

**Хвіст для будівель** (для човна — без речення про квадратну основу і з boat замість building):

> Stylized low poly 3D game asset render in the style of KayKit medieval assets, chunky cartoon proportions, smooth flat-shaded surfaces, flat bright clean colors with minimal texture detail, no carved ornaments, simple readable shapes. Compact, nearly square footprint so the building fits on one square tile; everything close together, nothing spread out. Isometric three-quarter view from slightly above. The whole building is fully visible and centered. Square 1:1 image. Isolated on a plain light grey background. No ground, no grass, no terrain base, no people, no smoke, no steam, no fire particles, no floating objects, no shadow on the floor, no text, no signs, no watermark. Soft even studio lighting.

**Хвіст для людей:**

> Stylized low poly 3D game character in the style of KayKit characters: chunky miniature proportions, head about one quarter of the height, big readable shapes, smooth flat-shaded surfaces, saturated clean colors, no realistic textures, no fine patterns. Full body, front view, T-pose with arms straight out to the sides, legs slightly apart, hands open with fingers together. Isolated on a plain light grey background, no ground, no shadow, no text, no watermark. Soft even studio lighting.

**Для всіх козаків** — перед хвостом. Слова «Cossack warrior» нейромережа малює як донського чи кубанського козака:

> Ukrainian Zaporozhian Cossack of 1648, the time of Bohdan Khmelnytsky. NOT a Russian Don or Kuban Cossack: no cherkeska, no cartridge tubes on the chest, no papakha, no epaulettes, no uniform, no beard.

**Товсті деталі** — будівлям і людям з дрібницями:

> Every part is thick, solid and chunky like a toy: no thin poles, no ropes, no spikes, no small loose items, so it converts cleanly to a 3D model.

**Речі** — початок і хвіст:

> Image 1 is the art style reference for a single game prop: the same low poly look, smooth flat-shaded surfaces, flat clean colors, lighting and plain light grey background. Draw a different object in this style, ONLY one object:

> Chunky, solid and simple like a toy, thick parts, no thin loose bits. The whole object fully visible and centered, three-quarter view from slightly above. Stylized low poly 3D game asset render in the style of KayKit assets. Square 1:1 image. Isolated on a plain light grey background, no people, no hands, no ground, no shadow, no text, no watermark. Soft even studio lighting.

**Вигляд збоку й ззаду** (обраний вигляд спереду — референсом):

> Same character, exact same design and colors, side view, T-pose, same background.

> Same character, exact same design and colors, back view, T-pose, same background.

**Перемалювати з однією зміною:** *«Redraw exactly the same character… The ONLY change: …»* — так прибирають зброю чи
кобзу з людини, весла з чайки, тло з портрета.

### Типові вади

| Вада | Що дописати |
|---|---|
| Фахверк, німецький будинок | *Ukrainian 17th century style: smooth whitewashed plastered walls, NOT a German or English half-timbered house, no exposed timber framing on the walls* |
| Червоний цегляний димар (цегли в селі 1648 року не було) | *a chimney of whitewashed clay-plastered stones (NOT red brick)* |
| Сіре, вигоріле, темне | *Bright warm saturated colors, NOT grey, NOT faded, NOT washed out, NOT dark* |
| Плита з водою під береговою будівлею | у хвіст — *no water* |
| Плямистий дах | *all one even color… no patches of other colors, no dark stains* |
| Товари на ринку схожі на м'ясо | великі зрозумілі товари, без червоного й рожевого |
| Шапка чи зброя на людині | *Bare shaved head, absolutely no hat.* / *Absolutely no weapons anywhere.* |
| Голова вовка надіта як каптур | *The wolf head lies on the left shoulder, it is NOT worn on the head.* |

## Описи будівель

«Рівень» — малювати від картинки попереднього рівня. «—» у референсі — доброго фото не знайшлося.

| GLB | Назва | Опис | Референс |
|---|---|---|---|
| `khata_1` | Хата | Small Ukrainian 17th century peasant cottage (khata): whitewashed clay walls, thick golden straw thatched roof with soft rounded edges, two small windows with blue painted shutters, wooden door, clay chimney | [Хата з Ревазівки](<https://commons.wikimedia.org/wiki/File:80-361-0856_Хата_з_с._Ревазівка_Полтавщина.jpg>) |
| `khata_2` | Подвір'я | Рівень: about 30 percent larger, a small wooden porch with two posts in front of the door, a red and green painted flower ornament under each window. The roof keeps the same soft rounded thatch, not pointed | [Хата з Попівки](<https://commons.wikimedia.org/wiki/File:80-361-0945_Хата_з_с._Попівка_Полтавщина.jpg>) |
| `khata_3` | Садиба | Рівень: the home of a wealthy Cossack officer, a little larger again, three windows with blue shutters and painted flowers, a covered front gallery along the wall on simple carved posts, a decorative wooden board under the roof edge. The roof stays soft rounded golden thatch, NOT pointed, NOT a pyramid | [Хата з Лелюхівки](<https://commons.wikimedia.org/wiki/File:80-361-0947_Хата_з_с._Лелюхівка_Полтавщина.jpg>) |
| `ratusha_1` | Ратуша | Cossack regimental chancellery in Chyhyryn, the capital of hetman Bohdan Khmelnytsky: long one-storey whitewashed building with a high dark hipped roof, several tall white chimneys, small arched windows, an arched entrance in the middle, a small wooden belfry with a bell on the roof ridge | [Макет канцелярії, Чигирин](<https://commons.wikimedia.org/wiki/File:Макет_Полкова_канцелярія._Комплекс_будівель_«Резиденція_Богдана_Хмельницького»,_м._Чигирин,_Черкаської_область.jpg>) |
| `ratusha_2` | Магістрат | Рівень: two storeys in Ukrainian Cossack baroque like the Lyzohub house in Chernihiv: white plaster walls, tall decorative stepped baroque gables with pilasters, round niches and small pinnacles, small windows in white frames, steep dark roof, a wooden clock tower with a green onion cupola on the ridge, a simple round clock face without numbers | [Будинок Лизогуба, Чернігів](<https://commons.wikimedia.org/wiki/File:Будинок_полкової_канцелярії_(Будинок_Я._Лизогуба)_Чернігів.jpg>) |
| `ratusha_3` | Гетьманський двір | Рівень: secular three-storey hetman palace like Mazepa's palace in Baturyn: white walls with ochre-red trim, steep high hipped roof with green tiles, two small corner turrets, arched windows, grand stairs at the entrance, the same stepped baroque gables. A palace, not a church: no domes, no crosses | [Будинок Лизогуба, Чернігів](<https://commons.wikimedia.org/wiki/File:Будинок_полкової_канцелярії_(Будинок_Я._Лизогуба)_Чернігів.jpg>) (палац Мазепи не зберігся, береться стиль фронтонів) |
| `lumberman_1` | Лісоруб | Small Ukrainian woodcutter's hut: low log cabin with a straw roof, a big chopping block with an axe stuck in it, a neat stack of split firewood and a pile of round logs beside it | — |
| `lumberman_2` | Дім лісоруба | Рівень: a bigger log house with a thatched roof, an open plank shed beside it with a sawhorse and a long two-man saw, a stack of planks, a pile of logs | — |
| `lumberman_3` | Тартак | Рівень: Ukrainian water-powered sawmill (tartak): log building with a shingle roof on wooden piles, a big wooden water wheel on the side, a log on the saw frame visible through the open front, stacks of planks. Дах: *a simple clean gable roof covered with a few long rows of large wide wooden shingles, all one even warm grey-brown color… no gaps, no holes, no moss, no patches of other colors, no dark stains* | — |
| `quarry_1` | Каменоломня | Small stone quarry: a low grey rock outcrop with a cut flat face, a few stacked cut stone blocks, a wooden wheelbarrow, a pickaxe leaning on the rock, a tiny plank shelter | — |
| `quarry_2` | Рудня | Рівень: Ukrainian bog-iron works (rudnia) of the 1600s: a short round clay smelting furnace with a glowing opening, big leather bellows on a wooden frame, a plank shed roof over it, piles of dark ore lumps and charcoal | — |
| `quarry_3` | Копальня | Рівень: mine entrance in a rocky hill framed with heavy timber beams, a wooden windlass over a shaft with a rope and bucket, a small plank shed, a little cart full of ore | — |
| `fishing_hut` | Рибальська хата | Fisherman's hut on a riverbank: small thatched wooden house on low stilts, wooden pier, fishing nets drying on poles, a small dugout boat | [Тоня на Дніпрі](<https://commons.wikimedia.org/wiki/File:Тоня_на_Днепре.jpg>) (сіті, човни) |
| `fishing_hut_2` | Рибальський дім | Рівень (Image 2 — `khata_1.jpg` як стиль стріхи): a bigger whitewashed house with a soft rounded golden straw thatched roof exactly like image 2, by the water, a wooden pier of warm honey-brown planks with a moored dugout boat, fishing nets on a few thick poles, a wicker fish trap, a rack of drying fish. Bright warm saturated colors, NOT grey, NOT faded, NOT washed out, NOT dark. No exposed timber framing on the walls. (У хвіст — *no water*) | [Тоня на Дніпрі](<https://commons.wikimedia.org/wiki/File:Тоня_на_Днепре.jpg>) |
| `fishing_hut_3` | Рибальня | Рівень (Image 2 — `khata_1.jpg`): fishing station of a Cossack town: a long shed of warm honey-brown planks with a soft rounded golden straw thatched roof like image 2, for salting fish, barrels of salted fish, large fishing nets on a few thick poles, a big wooden pier of warm honey-brown planks with two dugout boats. Bright warm saturated colors, NOT grey, NOT faded, NOT washed out, NOT dark. (У хвіст — *no water*) | [Тоня на Дніпрі](<https://commons.wikimedia.org/wiki/File:Тоня_на_Днепре.jpg>) |
| `farm_1` | Обійстя | Small Ukrainian grain farm: a low wattle-walled shed with a thatched roof, a small square wheat field beside it with sheaves stacked in shocks, a wooden rake and a sickle | [Хлів з Рижок](<https://commons.wikimedia.org/wiki/File:Хлів_з_села_Рижки_Київ_Пирогів.JPG>) |
| `farm_2` | Обора | Рівень: Ukrainian cattle yard: a long whitewashed barn with a thick thatched roof and wide plank doors, a small pen with a low wattle fence, a brown cow, a haystack. + «Every part is thick…»: гладка стріха з кількох великих шарів, стіг одним куполом, загін з товстих брусів, корова на третину висоти хліва | [Хлів з Малої Антонівки](<https://commons.wikimedia.org/wiki/File:Київ,_Пирогів,_Хлів_з_села_Мала_Антонівка_Білоцерківського_району_Київської_області.jpg>) |
| `farm_3` | Хутір | Рівень: Cossack khutir farmstead: a whitewashed thatched house and a log barn close together under one yard, a tall haystack, a well sweep (zhuravel), a wooden wagon | [Хата й хлів з Пристром](<https://commons.wikimedia.org/wiki/File:Пирогів._Хлів_з_с.Пристроми.jpg>) |
| `windmill_ua` | Вітряк | Ukrainian wooden post windmill: small plank cabin on a thick post with a stair ladder, a long tail beam for turning it to the wind, four large lattice sails with cloth, shingled gable roof. Уточнення: *a large square plank cabin with a dark grey-brown shingled gable roof… standing on a thick stone-and-log base… Four big sails made of thick wooden frames fully covered with solid off-white canvas (no see-through gaps, no thin lattice)* | [Вітряк з Вільшани](<https://commons.wikimedia.org/wiki/File:Вітряк_із_села_Вільшана_Дворічанського_району,_Пирогів.jpg>) |
| `bakery` | Пекарня | Village bakery in the same style as the attached house: whitewashed clay walls, the same soft rounded golden straw thatched roof, a large round clay bread oven attached to the side with a short clay chimney, two round loaves on a small wooden table by the door. Straight simple walls, no curved fairy-tale roof | — |
| `bakery_2` | Міська пекарня | Рівень: a larger whitewashed bakery with two round clay ovens, a big wooden kneading trough by the door, sacks of flour, a rack with round loaves (palianytsia) | — |
| `bakery_3` | Калачня | Рівень: town bakery of kalach bread grown from level 2: a bigger house with smooth whitewashed plastered walls and a shingle roof, a large clay oven with a tall whitewashed clay chimney (NOT red brick), an open counter window with braided kalach breads on a shelf | — |
| `forge_1` | Кузня | Ukrainian village smithy: small clay-plastered building with a straw roof and a wide open doorway, an anvil on a log stump in front, a stone hearth with leather bellows, a wooden frame for shoeing horses | [Кузня в селі, Пирогів](<https://commons.wikimedia.org/wiki/File:Пирогів_-_кузня_біля_в_селі.jpg>) |
| `forge_2` | Міська кузня | Рівень: a larger smithy in the same style as level 1 — the same whitewashed clay-plastered walls and soft golden straw thatched roof, but longer, with a wide open doorway; ONE short chimney of whitewashed clay-plastered stones (NOT red brick); inside two stone hearths with leather bellows, an anvil on a log stump, a rack of tools, a cart wheel leaning on the wall | [Кузня біля озера, Пирогів](<https://commons.wikimedia.org/wiki/File:Пирогів_-_кузня_біля_озера_2.jpg>) |
| `forge_3` | Зброярня | Рівень: a weapon workshop grown from level 2 — whitewashed clay-plastered walls on a grey fieldstone base, a shingle roof; ONE tall square chimney of rough grey fieldstone (NOT red brick); a water-driven trip hammer with a wooden wheel beside it, stacked iron bars, a rack with sabres and musket barrels | — |
| `church` | Братська школа | Ukrainian wooden Cossack church with three tall tiered octagonal domes (bani) standing in a row, the middle one the tallest, each tier and dome painted green, a small golden cross on top of each, dark wooden log walls, a small wooden bell tower beside it. Not a Russian church: no onion domes on low log drums, no brown roofs. Уточнення: *domes and roof tiers covered with small wooden shingles painted a muted dark sage green with visible shingle rows, slightly weathered, thin light-grey trim… The green must be soft and dark, harmonizing with the brown walls, not bright or glossy* | [Церква із Зарубинців, Пирогів](<https://commons.wikimedia.org/wiki/File:By_pinnoke_пірогів_церква_з_зарубинців_1.jpg>) |
| `market` | Ринок | Ukrainian town market (torh) of the 1600s: three small wooden stalls with plank awnings close together, an ox cart with sacks, barrels, clay pots, a pile of watermelons. + «Every part is thick…»: товари великі й зрозумілі (кавуни, гарбузи, глечики, мішки, хліб), без червоного й рожевого, дерев'яний поміст | — |
| `well_1` | Криниця | Ukrainian well with a sweep (zhuravel): a square log frame around the well, a tall forked wooden post with a long sweep pole and a bucket hanging on a pole | [Криниця-журавель](<https://commons.wikimedia.org/wiki/File:Криниця_Журавель.jpg>) |
| `well_2` | Сільська криниця | Рівень (стиль — `khata_1.jpg`): Ukrainian village well: a low square frame of horizontal logs in the middle with an open square hole on top; two THICK square wooden posts standing exactly opposite each other, one at the middle of the left wall and one at the middle of the right wall of the log frame, perfectly aligned; one thick round wooden winch roller lying horizontally between the tops of the two posts, with a short crank handle on the outer side; a small gable roof of wide planks resting on top of the two posts, its ridge running in exactly the same direction as the winch roller, directly above it; everything symmetrical and square to the log frame, nothing rotated or skewed; a thick wooden bucket hanging under the roller; a wooden water trough on the ground beside the log frame. + «Every part is thick…» | [Криниця з Лісничівки](<https://commons.wikimedia.org/wiki/File:Криниця_з_села_Лісничівка.JPG>) |
| `well_3` | Водогін | Рівень: Kyiv baroque fountain pavilion like the Samson fountain: a round white rotunda with columns and a green dome topped by a golden statue, a stone basin around it | [Фонтан «Самсон», Київ](<https://commons.wikimedia.org/wiki/File:Fountain_of_Samson,_Kyiv_(1).jpg>) |
| `storage` | Комора | Ukrainian wooden granary (komora) on short stone legs, horizontal log walls, a thick soft golden straw thatched roof (not tiles, not planks) that extends over an open gallery on wooden posts in front, sacks and barrels by the door. Стріха як у `khata_1` (друга картинка — `khata_1.jpg`): *one continuous smooth rounded straw mass in a single even warm golden color… no tiles, no blocks, no patches, no checkerboard of two shades* | [Комора із Савинців](<https://commons.wikimedia.org/wiki/File:80-361-0813_Комора_з_с._Савинці_Полтавщина.jpg>) |
| `storage_2` | Склад | Рівень: Ukrainian barn (klunia): plank walls, a very high thick thatched roof, wide double doors, sacks and barrels by the door | [Клуня з Луб'янки](<https://commons.wikimedia.org/wiki/File:Пирогів_(Київ),_Клуня_з_с.Луб'янка_Луганської_обл..JPG>) |
| `storage_3` | Великий склад | Рівень: large town warehouse: a long two-level log building with a shingle roof, an open gallery on posts along the front, many barrels and sacks, a loaded cart | — |
| `barracks_1` | Табір | Cossack field camp (tabir): four or five crude wooden wagons standing in a tight closed ring, side by side, board to board, forming a round wall; one narrow gap between two wagons at the front as the entrance; every wagon is a simple box with high solid plank sides; the wheels are thick solid wooden discs without spokes; wagon shafts are short and thick or hidden under the wagons; in the middle of the ring a white canvas tent and a black cooking kettle standing on a few stones, no fire. No muskets, no weapons, no poles, no tripod, no flags. + «Every part is thick…» (стиль — `ratusha_2.jpg`) | [Брандт, «Табір»](<https://commons.wikimedia.org/wiki/File:Tabor_2.jpg>) |
| `barracks_2` | Курінь | Рівень: Zaporozhian Sich barracks (kurin): a long log house with a steep shingle roof, small windows, a wide door, a rack of muskets and pikes by the wall. + «Every part is thick…»; замість тонкої стійки — чотири «іграшкові» списи, утричі товщі за справжні, і щит | [Курінь, Хортиця](<https://commons.wikimedia.org/wiki/File:Курінь_біля_пушкарні,_ІКК_Запорозька_Січ,_2018.jpg>) |
| `barracks_3` | Фортеця | Рівень: Cossack wooden fortress: a square of tall log walls with a covered wooden gallery on top, two square wooden towers with tent roofs at the corners, a gate, a cannon | [Цитадель Батурина](<https://commons.wikimedia.org/wiki/File:Цитадель_Батуринської_фортеці._Оборонна_стіна.jpg>) |
| `saltpeter` | Селітроварня | Saltpeter workshop for gunpowder: open wooden shed with a plank roof, two big black iron kettles on stone hearths, wooden vats and barrels stacked beside | [«Vom Salpetersieden», гравюра XVI ст.](<https://commons.wikimedia.org/wiki/File:Fotothek_df_tg_0000621_Metallurgie_^_Probierkunst_^_Salpeter_^_Ofen.jpg>) |
| `powder_mill` | Порохівня | Ukrainian watermill used as a powder mill: log building with a straw roof on a stone foundation, a big wooden water wheel on the side, wooden stampers visible through an open side, powder barrels stacked | [Водяний млин, Пирогів](<https://commons.wikimedia.org/wiki/File:Водяний_млин_Пирогів.jpg>) |
| `foundry` | Ливарня | Cannon foundry: stone and timber workshop with a tall brick furnace chimney, a bronze cannon barrel lying outside | [Ливарня, гравюра XVIII ст.](<https://commons.wikimedia.org/wiki/File:A_bronze_foundry_for_equestrian_statues_with_a_furnace_being_Wellcome_V0049654.jpg>) (піч і форма) |
| `stable` | Стайня | Cossack horse stable: long low log stable with a thick soft golden straw thatched roof (not planks), an open thatched canopy on wooden posts in front, wide doors with a horse head looking out, hay bales and a wooden water trough beside it | [Стайня з Медведівців](<https://commons.wikimedia.org/wiki/File:Стайня_з_села_Медведівці.JPG>) |
| `shipyard` | Верф | Compact Cossack riverside shipyard: a short wooden slipway with a long narrow Cossack chaika hull on it: flat-bottomed, pointed at both ends, no keel, thick bundles of reeds tied along both sides. Next to it a small plank shed with a golden thatched roof, a stack of planks, an unlit tar kettle; natural wood colors, everything close together. Not a small rowing boat | [Чайка, Боплан 1664](<https://commons.wikimedia.org/wiki/File:Kozakkenboot_Beauplan_1664_Amsterdam.jpg>) |
| `watchtower_1` | Вежа | Cossack wooden watchtower: a tall square log tower narrowing upwards, an open lookout platform with a small tent roof on top, a ladder, a tar-barrel beacon on a pole. + «Every part is thick…»; утричі вища за ширину, майданчик виступає за стіни, темно-червоний шатровий дах, світлі колоди з темними щілинами, без прапорця: *The top of the red tent roof ends with a small simple wooden knob. Nothing blue anywhere on the building* (синій прапорець фарбував схований шматок сітки в майданчику) | [Вежа-дзвіниця, Хортиця](<https://commons.wikimedia.org/wiki/File:Вежа-дзвіниця,_ІКК_Запорозька_Січ,_2018.jpg>) |
| `watchtower_2` | Кам'яна вежа | Рівень: stone defensive tower of the 1600s: a square stone tower with small gun loops, a steep tiled hipped roof, a wooden gallery under the roof | [Порохова вежа, Львів](<https://commons.wikimedia.org/wiki/File:Порохова_вежа_Львів.jpg>) |
| `tavern_1` | Корчма | Ukrainian roadside tavern (korchma) that must NOT look like a peasant house (khata): a long low one-storey LOG building of horizontal warm honey-brown logs exactly the color of the wood in image 2 (NOT whitewashed, NOT clay walls, NOT dark brown, NOT grey) under a warm brown wooden shingle roof like image 2 (NOT thatch, NOT grey), a wide covered wagon passage (zaizd) through one end of the building big enough for a cart, a big wooden barrel hung above the door as the tavern sign, a hitching post with a water trough, benches, a long table and stacked barrels outside. Bright warm saturated colors, NOT dark, NOT gloomy. (Image 2 — `tavern_3.jpg`, початок: *«Image 2 is level 3 of this same tavern: use exactly its art style, its warm medium honey-brown log color… and draw the smaller, simpler level 1 of it»*) | [Корчма з Теремців, Пирогів](<https://commons.wikimedia.org/wiki/File:Pyrogiv_Teremci_Korchma_DSC_8352_80-361-0915.JPG>) |
| `tavern_2` | Велика корчма | Рівень між `tavern_1` і `tavern_3` (обидві картинки прикріплено): clearly bigger and richer than image 1 but still one storey, the same horizontal log walls, longer, with a second roof gable and more windows, the wagon passage turned into a big open wagon shed on thick posts with a whole wooden cart inside, a small fence of thick logs, the big barrel sign above the door, two long tables with benches and stacked barrels outside. NOT whitewashed, NOT thatched, NOT dark, NOT grey. Bright warm saturated colors | [Самокиш, «Корчма»](<https://commons.wikimedia.org/wiki/File:Zaporozhians_-_Korchma.jpg>) |
| `tavern_3` | Славна корчма | Рівень: the famous tavern of a rich Cossack town: a two-storey timber and plaster house with a tall hipped shingle roof, a wooden balcony gallery on the upper floor, carved posts, a big barrel on a stand by the door. Ukrainian 17th century style: smooth whitewashed plastered walls like the previous level, blue shutters, a log upper storey, NOT a German or English half-timbered house, no exposed timber framing on the walls | — |
| `royal_outpost` | Коронна застава | Polish Crown border outpost of 1648: a stone gatehouse with a red tiled roof and white plaster walls, short thick stone walls with a corner bastion | [Збаразький замок](<https://commons.wikimedia.org/wiki/File:61-224-0001_Zbarazh_Castle_RB.jpg>) |
| `palisade` | Частокіл (у грі — з коду) | One straight section of a Cossack palisade: a row of tall sharpened vertical logs tied together, a low earth bank at their base, about twice as long as tall | [Частокіл, Хортиця](<https://commons.wikimedia.org/wiki/File:Частокіл_біля_вежі-дзвінниці,_ІКК_Запорозька_Січ,_2018.jpg>) |
| `gate` | Брама (у грі — з коду) | Cossack fortress gate tower: a tall square log tower with a tent roof and a lookout gallery, a passage with heavy plank gates through its base, short pieces of palisade on both sides | [В'їзна вежа, Хортиця](<https://commons.wikimedia.org/wiki/File:В'їзна_вежа_ззовні_-_ІКК_Запорозька_Січ,_2020.jpg>) |

## Описи людей і воїнів

Опис = суть людини + для козаків речення «Ukrainian Zaporozhian Cossack of 1648…» + хвіст для людей. Описи воїнів
називають і зброю: вона задає поставу й силует. Модель для гри — без зброї: обрану картинку перемальовують з однією
зміною (*remove the … completely, nothing in the hands*), а зброя — окремі GLB. Нового персонажа краще одразу описувати
без зброї, як характерника.

| GLB | Хто | Опис | Референс |
|---|---|---|---|
| `cossack` | Козак | Cossack infantryman: shaved head with a long black forelock (oseledets) tucked behind the ear, long drooping mustache. Tall black lambskin hat with a red cloth top hanging down to the side. Knee-length dark blue zhupan coat with a standing collar and a row of small buttons, a long wide striped silk sash wound around the waist with fringed ends. Very wide red sharovary trousers tucked into yellow leather boots. A curved sabre on the left hip, a powder horn on a cord, a long flintlock musket slung on the back | [Васильківський, «Козак Дунай»](<https://commons.wikimedia.org/wiki/File:Sergiy_Vasylkivskiy-_Cossack_Dunai.jpg>) |
| `gunner` | Гармаш | Cossack artilleryman: a dark blue zhupan with sleeves rolled up over a white linen shirt, a heavy leather apron, a striped sash, wide red sharovary, black lambskin hat with a red top, long mustache, a soot-smudged face. A powder horn and a pouch on the belt; a long linstock pole slung on the back | [Васильківський, «Козак-гармаш»](<https://commons.wikimedia.org/wiki/File:Sergiy_Vasylkivskiy-_Cossack_mortar.jpg>) |
| `cavalry` | Кіннотник | Cossack horseman, dressed mostly in dark blue: a dark navy blue kuntush coat with slit hanging sleeves thrown back over a light blue zhupan, a striped silk sash, wide dark blue sharovary, yellow leather riding boots, black lambskin hat with a red top, shaved head with a long black forelock, long drooping mustache. A curved sabre on the hip and a pistol tucked in the sash. Very little red: only the hat top and stripes of the sash. Rider only, no horse | [Брандт, «Козак-вершник»](<https://commons.wikimedia.org/wiki/File:Cossack-horseman.jpg>) |
| `horse` | Кінь | Small sturdy steppe horse of the Cossacks: bay brown coat, black mane and tail, short strong legs, a simple wooden Cossack saddle with a high front, a red saddle cloth, a simple leather bridle, no armor. Standing side view, all four legs visible | [Брандт, «На диких полях»](<https://commons.wikimedia.org/wiki/File:Na_dykych_poljach._Brandt.jpg>) |
| `kobzar` | Кобзар | Old blind Ukrainian kobzar minstrel: eyes closed, long grey drooping mustache, shaved head with a grey forelock. A long white linen shirt belted with a red sash, a coarse brown wool svyta coat, wide grey trousers, leather moccasins (postoly). Nothing in the hands and nothing on the back: the kobza is a separate model (`instrument_kobza`). A small leather bag at the side | [Остап Вересай](<https://commons.wikimedia.org/wiki/File:Veresay_Ostap.jpg>) (обличчя, постава), [Козак Мамай](<https://commons.wikimedia.org/wiki/File:Cossack_Mamay_1st_half_of_19th_c_(4).jpg>) (кобза) |
| `kharakternyk` | Характерник | Kharakternyk, a Cossack warrior-sorcerer from the legends of the Zaporozhian Sich: an older lean man with a stern, piercing look and slightly narrowed eyes. Shaved head with NO hat: a long black forelock (oseledets) with grey streaks hangs from the crown and is tucked behind the left ear; a long drooping mustache with grey streaks. A knee-length plain BLACK zhupan coat with a standing collar and a row of small brass buttons, belted with a wide plain dark red sash. A grey wolf pelt worn as a short cape over both shoulders and the upper back; the wolf's head, with closed jaws and short rounded ears, rests on his left shoulder; the two front paws hang down on the chest and are joined by one big round bronze clasp. One chunky leather pouch hangs from the sash on the right hip. Wide dark grey sharovary trousers tucked into black leather boots. Nothing in the hands and no weapons anywhere: no sabre, no pistol, no musket, no powder horn, no knife. + речення для козаків, *Not a fantasy wizard: no robe, no hood, no staff, no glowing eyes, no runes, no magic effects.* і «Every part is thick…» | [Козак Мамай](<https://commons.wikimedia.org/wiki/File:Cossack_Mamay_1st_half_of_19th_c_(4).jpg>) |
| `peasant` | Житель | Ukrainian peasant man of 1648: hair cut round like a bowl, mustache, no beard. A long white linen shirt worn outside the trousers, small red and black embroidery only at the collar and cuffs, a red woven sash. Wide white linen trousers, leather moccasins (postoly) with laces wrapped around the shins. A small simple straw hat (bryl) with a low rounded crown and a short narrow brim, only a little wider than the head. NOT a sombrero, NOT a wide brim, NOT a tall pointed crown. Not a modern folk-dance costume | [Рігельман 1786, українці](<https://commons.wikimedia.org/wiki/File:Rigelman_1786._Ukrainians.jpg>) (чоловік праворуч) |
| `peasant_woman` | Жителька | Ukrainian married peasant woman of 1648 with a clear friendly cartoon face: eyes, eyebrows, nose and a small smile, the same face style as the man in image 2. A long white linen shirt with wide sleeves embroidered in red and black at the shoulders, a plakhta wrap skirt of large dark red and dark blue squares, a dark woven apron (zapaska) in front, a red sash. Head fully wrapped in a white linen namitka cloth that covers all the hair, the forehead line and the neck; absolutely no hair visible. Several strands of red coral beads on the neck. Red leather ankle boots. No flower wreath, no ribbons | [Рігельман 1786, українці](<https://commons.wikimedia.org/wiki/File:Rigelman_1786._Ukrainians.jpg>) (жінка посередині, № 23) |
| `royal_soldier` | Жовнір | Polish-Lithuanian hajduk infantryman of 1648, a soldier of the Polish Crown: short dark hair under a soft round black felt cap (magierka) with a small turned-up brim, a short black mustache. A knee-length bright red wool coat (delia) with black braided frog fastenings across the chest; the sleeves are blue (the undercoat), clearly blue from shoulder to wrist. A brown leather bandolier over one shoulder with a row of small hanging wooden powder-charge bottles. Red trousers, brown boots. A matchlock musket slung on the back, a sabre on the hip. NOT a Cossack: no shaved head, no forelock, no tall lambskin hat, no striped sash. Not a British redcoat: no tricorn, no white cross belts | [Гайдук, реконструкція](<https://commons.wikimedia.org/wiki/File:02020_0395_Hajduk_(Polish–Lithuanian_Commonwealth).jpg>) |
| `hussar` | Гусар | Polish winged hussar of the 17th century: shiny steel breastplate and shoulder plates, a round steel helmet with a nose guard and a lobster-tail neck guard, a leopard skin cloak over one shoulder, a crimson zhupan under the armor, yellow leather boots, a curved sabre on the hip. One narrow wooden wing with white and black feathers fixed to the middle of the back plate, rising straight up high above the head, close to the spine and far from the arms; it does not spread sideways and does not touch the arms or legs. No lance, no spear, no pole of any kind, no pennant. Rider only, no horse | [Орловський, гусар](<https://commons.wikimedia.org/wiki/File:Polish_armour_hussar_by_Orlowski.jpg>) |
| `royal_gunner` | Коронний гармаш | Mid-17th century Western European artilleryman serving the Polish Crown, dressed mostly in red: a wide-brimmed black felt hat with a red feather, a bright red wool coat, a buff leather sleeveless jerkin over it, a plain white falling collar, red breeches, tall black boots, a short beard and mustache. A powder flask on a cord. A long linstock slung diagonally on the back: a plain wooden staff with a small forked iron head holding a slow match. NO musket, NO rifle, NO gun of any kind | [Гармаші, гравюра 1698](<https://commons.wikimedia.org/wiki/File:Fotothek_df_tg_0008477_Ständebuch_^_Militär_^_Artillerie_^_Kanone_^_Büchsenmeister_^_Feuerwerker.jpg>) |

## Описи речей

**Чайка.** Спершу ціла картинка (стиль — `shipyard.jpg`, хвіст для будівель зі словом boat): *Ukrainian Cossack chaika
longboat as drawn by Beauplan: long narrow flat-bottomed wooden boat with no keel, thick bundles of reeds tied along both
sides, a steering oar at both the bow and the stern, a row of oars on each side, a single short mast with a square white
sail, two small bronze cannons. Plain natural wood colors. No ropes, no rigging lines, no crew, empty boat.* Референси —
[модель чайки](<https://commons.wikimedia.org/wiki/File:Chaika_(boat)_-_Wooden_model.jpg>) і
[Боплан 1664](<https://commons.wikimedia.org/wiki/File:Kozakkenboot_Beauplan_1664_Amsterdam.jpg>). Потім з неї окремо
корпус (`chaika_hull`: *Redraw exactly the same Cossack chaika boat… The ONLY change: remove ALL oars completely, on both
sides and at the bow and stern*) і одне весло (`chaika_oar`: *Draw ONLY ONE of its oars as a single separate prop… a long
straight wooden oar… thick round handle (loom) and a wide flat paddle blade… lies perfectly horizontally, handle on the
left, blade on the right*; 3D без PBR, Polycount 500). Збирає `build_chaika.py`.

**Кобза** `instrument_kobza`. Image 1 — «Козак Мамай» (форма), Image 2 — `weapon_sabre.jpg` (стиль): *Draw ONLY a
Ukrainian kobza as one separate solid prop, no person: a big round pear-shaped wooden body with a flat soundboard facing
the viewer, one round sound hole, a simple bridge, a short THICK straight neck as wide as two fingers, a chunky flat head
with 4 big round tuning pegs, 4 strings drawn as thin dark lines on the soundboard. Warm golden-brown wood body, lighter
honey soundboard, dark brown neck and head. Everything chunky and solid like a toy, no thin parts sticking out, no strap.
NOT a modern bandura… NOT a mandolin with a long neck. Front three-quarter view… the instrument standing upright with the
neck pointing straight up.* 3D — 60 000 + PBR → Retopo 1000; після Tripo модель розвернуто грифом уздовж `+X`.

**Польова гармата** `cannon_field`. Image 1 — [Васильківський, «Козак-гармаш»](<https://commons.wikimedia.org/wiki/File:Sergiy_Vasylkivskiy-_Cossack_mortar.jpg>), Image 2 — `ratusha_2.jpg`; 3D — Polycount 2000, без PBR:

> Image 1 is a historical reference: take only the shape of the cannon from it, not its art style, the people, camera angle or background. Image 2 is the art style reference. Draw in the style of image 2, ONLY one object: Cossack field cannon of the 17th century: a short bronze barrel on a simple wooden two-wheeled carriage with a trail, painted dark wood, iron fittings, no decorations, no text. Side three-quarter view from slightly above, the barrel pointing to the right, the whole cannon fully visible and centered. Chunky simple toy-like shapes: thick solid wheels with few thick spokes, a thick trail, no thin rods, no ropes. Stylized low poly 3D game asset render in the style of KayKit medieval assets, smooth flat-shaded surfaces, flat bright clean colors with minimal texture detail. Square 1:1 image. Isolated on a plain light grey background, no people, no ground, no shadow, no smoke, no cannonballs, no text, no watermark. Soft even studio lighting.

**Вантажі** `carry_<id ресурсу>` — початок і хвіст для речей, стиль `instrument_kobza.jpg`, 3D — Polycount 600, PBR
вимкнено, без Retopo. Предмет, який з першої картинки стає грудкою (ствол, намальований майже з дула), краще
перемалювати збоку.

| GLB | Що | Опис |
|---|---|---|
| `carry_wood` | Дерево | a small bundle of three short split logs tied with a rope |
| `carry_stone` | Камінь | two rough grey quarry stone blocks stacked |
| `carry_fish` | Риба | three silver fish on a string loop |
| `carry_grain` | Зерно | a tied burlap sack of grain with a few golden ears sticking out |
| `carry_meat` | М'ясо | a ham leg wrapped in cloth |
| `carry_flour` | Борошно | a white linen sack of flour, tied, a little flour dust on it |
| `carry_bread` | Хліб | a round loaf of Ukrainian bread (palianytsia) on a small wooden board |
| `carry_steel` | Залізо | three dark iron bars tied together |
| `carry_tools` | Знаряддя | a wooden toolbox with a hammer and tongs sticking out |
| `carry_weapons` | Зброя | a bundle of two sabres and a musket tied with a strap |
| `carry_mead` | Питний мед | a small wooden barrel with iron hoops |
| `carry_saltpeter` | Селітра | a small wooden bucket full of white saltpeter crystals |
| `carry_gunpowder` | Порох | a small dark gunpowder keg with a rope handle |
| `carry_gold` | Золото | a leather pouch of gold coins, a few coins on top |
| `carry_water` | Вода | a wooden bucket of water |
| `carry_cannon_barrel` | Гармата (ресурс) | a short bronze cannon barrel without a carriage |
