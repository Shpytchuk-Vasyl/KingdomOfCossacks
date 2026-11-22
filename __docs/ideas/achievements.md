# Досягнення

25 досягнень для Steam і Google Play, один набір на обидва магазини ([стратегія випуску](../release/release-strategy.md),
розділ 3.1; [Steam](../release/steam.md), пункт К5), і значки до них. Досягнення дають гравцю ціль понад місію, а
сторінці в магазині — видимість.

| Група | Скільки | Полива значка |
|---|---|---|
| Кампанія | 6 | кобальтова синя |
| Господарство | 4 | мідна зелена |
| Бій | 4 | вохряна жовта |
| Особливі воїни й Контроль | 6 | бірюзова |
| Вільна й мережева гра | 3 | фіолетова (манганова) |
| Приховані | 2 | чорна |

Складність: легких 6, середніх 13, важких 6. Очки Google Play: легке 10, середнє 35, важке 80 — разом 995.

## Як грається

Колонка «Де в коді» — на що досягнення вішається в нинішньому коді; спільні правила — у розділі
[Як зробити](#як-зробити).

Нижче скорочення: `MissionFinished` — сигнал `MissionTracker.MissionFinished(victory)`
(`scripts/campaign/MissionTracker.cs:16`, шлеться в `Finish`, рядок 133); `Region.Id` — `GameSession.Instance.Region.Id`.

### Кампанія — синя полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `sich` | Тут — наше | This Is Ours | Звільніть Запорозьку Січ. | Liberate the Zaporozhian Sich. | ні | легке | `MissionFinished(true)` і `Region.Id == "sich"`. Чисто |
| `chyhyryn` | Не шаблями єдиними | Not by Sabres Alone | Звільніть Чигирин: школа, хліб і спокій. | Liberate Chyhyryn: a school, bread and peace. | ні | середнє | `MissionFinished(true)`, `"chyhyryn"`. Чисто |
| `bila_tserkva` | Без крові | Without Blood | Звільніть Білу Церкву словом кобзарів. | Liberate Bila Tserkva by the kobzars’ word. | ні | середнє | `MissionFinished(true)`, `"bila_tserkva"`. Чисто |
| `kodak` | Кодак відчинив ворота | Kodak Opens Its Gates | Звільніть Кодак: до його мурів — лише чайками. | Liberate Kodak, whose walls only a chaika can reach. | ні | середнє | `MissionFinished(true)`, `"kodak"`. Чисто |
| `kyiv` | Козацька держава постала | The Cossack State Is Born | Звільніть Київ і завершіть кампанію. | Liberate Kyiv and complete the campaign. | ні | важке | `MissionFinished(true)` і `CampaignState.IsFinished(campaign)` (`CampaignState.cs:45`). Чисто |
| `chronicle_1648` | Літопис 1648-го | The Chronicle of 1648 | Звільніть усі десять регіонів, разом із необов'язковими. | Liberate all ten regions, optional ones included. | ні | важке | `MissionFinished(true)`: усі `CampaignDef.Regions` є в `CampaignState.Conquered`. Чисто |

Назви взято з самої гри: «Зате тут — наше» — Ганна після Січі, «Без крові» — після Білої Церкви, «Кодак відчинив
ворота» — після Кодака, «КОЗАЦЬКА ДЕРЖАВА ПОСТАЛА!» — епілог. «Не шаблями єдиними» — гетьман у листі до Чигирина
(«шаблями держави не збудуєш»), і гра слів з «не хлібом єдиним», що добре лягає й англійською. Решта регіонів (Жовті
Води, Корсунь, Умань, Пилявці, Львів) окремих досягнень не мають — їх збирає «Літопис 1648-го».

### Господарство — зелена полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `first_rada_hall` | Перша Ратуша | The First Rada Hall | Поставте свою першу Ратушу. | Place your first Rada Hall. | ні | легке | `Colony.TryPlace` → `OnGuildHallPlaced` (`scripts/economy/Colony.Building.cs:80`, `:103`), `Team == Teams.Local`. Шлях `PlaceInstant` (готовий табір місії, мережевий старт, суперники) не рахуємо. Чисто |
| `khutir_rebuilt` | Хутір відбудовано | The Khutir Rebuilt | Покращте Обійстя до Хутора. | Upgrade a Farmstead into a Khutir. | ні | середнє | `World.OnBuildingCompleted` → `Colony.HandleCompleted` (`Colony.Building.cs:270`): `Def.Id == "farm"`, `Level == 3`, своя сторона. `HandleCompleted` кличе й захоплення (`Colony.OnGained`, `Colony.Military.cs:79`) — його відсіяти (наприклад, `building.Assigned.Count > 0`: добудували свої будівельники) |
| `hetmans_court` | Гетьманський двір | Hetman’s Court | Покращте Ратушу до Гетьманського двору. | Upgrade your Rada Hall into a Hetman’s Court. | ні | важке | те саме, `Def.Id == "guild_hall"`, `Level == 3` |
| `in_clover` | Як у Бога за пазухою | In Clover | Підніміть настрій міста до 100, коли в ньому щонайменше 20 жителів. | Raise the town’s mood to 100 with at least 20 townsfolk. | ні | середнє | `Colony.ChangeHappiness` (`scripts/economy/Colony.Town.cs:104`) або щодоби `Colony.DayPassed`: `Happiness >= 100 && Townies.Count >= 20` для `World.LocalColony`. Чисто |

«Хутір відбудовано» — наскрізна нитка сюжету: Чаплинський відібрав у сотника хутір, а Ганна у фіналі каже «Хутір треба
відбудувати до весни»; третій рівень Обійстя в грі так і зветься. «Перша Ратуша» — приклад зі стратегії випуску,
легке «вітальне» досягнення.

### Бій — вохряна полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `attack_repelled` | Напад відбито! | Beaten Off! | Відбийте напад Корони на своє місто. | Beat off a Crown attack on your town. | ні | легке | сигнал `Battlefield.AttackRepelled` (`scripts/military/Battlefield.cs:23`, шлеться в `EndFight`, `:507`), уже ловить `Colony.OnAttackRepelled` (`Colony.Military.cs:99`): `site.Faction == Teams.Local && attackers == Team.Royals`. Чисто |
| `no_losses` | Без втрат | Not a Man Lost | Візьміть коронну заставу силою, не втративши в тому бою жодного воїна. | Take a Crown Outpost by force without losing a single warrior in that fight. | ні | середнє | `Battlefield.EndFight` (`Battlefield.cs`): нападники перемогли, `AttackerTeam == Teams.Local`, `fight.HadArmedAttackers`, `fight.FallenAttackers.Count == 0` (`scripts/battle/Fight.cs`), `site.Def.Id == "royal_barracks"`. Сигнал `SiteCaptured` бою не несе — потрібна нова подія з `Fight`. Відновлені зі збереження бої не рахувати |
| `breach` | Пролом | Breach | Зруйнуйте коронну вежу. | Bring down a Crown watchtower. | ні | середнє | `World.OnStructureDestroyed` → `Colony.HandleDestroyed` (`Colony.Building.cs:343`; там уже є ««{0}» Корони зруйновано!»): `Faction == Team.Royals`, `Def.Id == "watchtower"`. **Хто зламав, невідомо**: у грі з одним містом (кампанія, вільна гра без суперників) — завжди гравець; у протистоянні вежу може зламати суперник ШІ. Там — рахувати, лише коли біля вежі йде бій з `AttackerTeam == Teams.Local`, або додати в `TakeStructureDamage` сторону, що вдарила |
| `kings_host` | Не на тих напали | Picked the Wrong Town | Відбийте велике коронне військо так, щоб воно не взяло жодної вашої будівлі. | See off the great Crown army without losing a single building to it. | ні | важке | початок — `KingsHost.March` (`scripts/military/KingsHost.cs:61`, `city == _world.LocalColony`); провал — `Colony.OnLost(site, captor)` з `captor == Team.Royals` (`Colony.Military.cs:54`); кінець — у `KingsHost.Update`, де «Коронне військо пішло з наших земель» (`:132`). Подій немає — додати дві. Хвилю табору від походу `OnLost` не відрізняє — це лише суворіше. Похід, що вже йшов до «Продовжити», не рахувати |

### Особливі воїни й Контроль — бірюзова полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `word_is_weapon` | Слово — теж зброя | A Word Is a Weapon Too | Візьміть коронну заставу словом: самими кобзарями, без жодного пострілу. | Take a Crown Outpost by word alone: kobzars only, not a shot fired. | ні | середнє | сигнал `Battlefield.SiteCaptured(site, newOwner, propaganda)` (`Battlefield.cs:21`, `:505`) або `Colony.OnGained` (`Colony.Military.cs:71`): `propaganda`, `newOwner == Teams.Local`, `site.Def.Id == "royal_barracks"`. Чисто |
| `lay_down_arms` | Складіть зброю! | Lay Down Your Arms! | Кобзарями переконайте 10 воїнів скласти зброю — за всі ігри разом. | Have your kobzars talk 10 soldiers into laying down their arms, across all games. | ні | важке | цикл переконаних у `Battlefield._PhysicsProcess` (`Battlefield.cs:119–129`, де «Кобзар переконав жовніра скласти зброю!»): `persuaders == Teams.Local`. Лічильник — stat у Steam, покрокове (incremental) досягнення в Play. `UnitDied(killed: false)` не годиться: так само йдуть і ті, хто сів на чайку, і військо походу, що пішло |
| `nobody_saw` | Ніхто не бачив | Nobody Saw a Thing | Ведучи характерника, напустіть морок і вдарте ворога шаблею, поки вас не видно. | Leading a kharakternyk, cast the Mirk and strike a foe with your sabre while unseen. | ні | середнє | `Unit.PlayerAttack` (`scripts/battle/Unit.Player.cs:201`), гілка `SabreTarget(direction) is { } foe → Slash(foe)` (`:210`): перевірити `IsHidden` **до** удару, `Team == Teams.Local`. Події з `Unit` у місто немає — потрібен виклик через `IBattlefield` |
| `at_the_helm` | Сам за стерном | At the Helm | Ведіть чайку самі й висадіть із неї козаків кнопкою «Висадка». | Steer a chaika yourself and put Cossacks ashore with “Land”. | ні | середнє | `Battlefield.StartLanding` (`scripts/military/Battlefield.Voyage.cs:271`), де `CossackLandings++` під `chaika.Team == Teams.Local` (`:281–283`): ще й `chaika == Controlled`. Чисто |
| `through_eyes` | Очима козака | Through a Cossack’s Eyes | Доведіть бій до перемоги, ведучи свого воїна від першої особи. | Win a fight while leading your warrior in first person. | ні | легке | `Battlefield.EndFight` (`Battlefield.cs`): серед тих, хто вижив, — `LocalControl.Controlled`, і `LocalControl.InEyes` (`scripts/military/LocalControl.Eyes.cs`) — перевірити до `LocalControl.OnFightEnded`; бій виграла своя сторона (взяли чужу будівлю або відбили свою) |
| `one_man_army` | І один у полі воїн | One Man Army | Візьміть коронну заставу одним-єдиним воїном, яким керуєте самі. | Take a Crown Outpost with one single warrior under your own control. | ні | важке | `Battlefield.EndFight`: нападники — `Teams.Local` і перемогли, `site.Def.Id == "royal_barracks"`, `FallenAttackers.Count == 0`, єдиний, хто вижив із нападників, — `Controlled`, і `FightClock.MostAttackers == 1` (`Battlefield.cs:59`, рахує `Measure`, `:445`). Дані є, але приватні; відновлені бої не рахувати |

Назва «І один у полі воїн» — перевернута приказка «Один у полі не воїн»; так і кажуть. Характерник із мороком і
шаблею — найкращий кандидат, але можна й козаком на легкій складності.

### Вільна й мережева гра — фіолетова полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `land_is_yours` | Край ваш! | The Land Is Yours! | У вільній грі візьміть Ратуші всіх штучних суперників. | In free play, take the Rada Hall of every AI rival. | ні | середнє | `VersusTracker.Finish(victory: true)` (`scripts/campaign/VersusTracker.cs:103`) і `Net.Lockstep.Current is null`. Сигналу немає — додати, як `MissionFinished` |
| `district_freed_hard` | Округу звільнено | The District Is Free | У вільній грі на важкій складності захопіть усі коронні застави. | In free play on Hard, capture every Crown Outpost. | ні | важке | `Colony.OnGained` (`Colony.Military.cs:71`) у місті гравця: `!royalsWereDefeated && RoyalAi.IsDefeated` (саме там пишеться «Коронні застави впали! Округу звільнено!»), `GameSession.Region is null && TestMap is null`, `Rules.Difficulty == Difficulty.Hard`. Чисто |
| `lan_victory` | Перший серед рівних | First Among Equals | Переможіть у мережевій грі, де з вами грає ще хоч одна людина. | Win a network game against at least one other person. | ні | середнє | `VersusTracker.Finish(true)` і `Lockstep.Current is not null`, а в `GameSession.Net.Slots` (`scripts/net/NetSession.cs:11`, `:14`) щонайменше два `!IsAi`. Інакше хост виграв би сам проти штучного гравця. Сигнал — той самий, що для `land_is_yours` |

### Приховані — чорна полива

| id | uk | en | Опис uk | Опис en | Приховане | Складність | Де в коді |
|---|---|---|---|---|---|---|---|
| `mead_ran_down` | По вусах текло | It Ran Down My Moustache | Наповніть корчму працівниками й кобзарями — і вона сама наварить меду. | Fill a korchma with workers and kobzars, and it brews mead on its own. | так | легке | `Colony.BrewMead` (`scripts/economy/Colony.Tavern.cs:24`), `brewed > 0` у місті гравця. Чисто |
| `gone_with_the_wind` | Шукай вітра в полі | Gone with the Wind | Не нагодуйте чи не напоїте коня — і він утече. | Leave a horse hungry or thirsty, and it bolts. | так | легке | `Colony.TendHorses` (`scripts/economy/Colony.Horses.cs:24`), `fled > 0` у місті гравця. Чисто |

«По вусах текло» — кінцівка казки «і я там був, мед-пиво пив, по вусах текло, а в рот не попало»; «Шукай вітра в
полі» — приказка про втрачене назавжди.

### Що варто знати про досяжність

- **«Гетьманський двір»** потребує науки 11. У кампанії межа науки — кількість звільнених регіонів, а їх десять, тож
  там він **недосяжний**: лише вільна чи мережева гра (102 очки науки ≈ 510 золота й 102 меду).
- **«Хутір відбудовано»** — наука 8: у кампанії лише в дев'ятій-десятій місії, інакше у вільній грі.
- **«Ніхто не бачив»** — характерника вчить Курінь, наука 6. **«Сам за стерном»** — верф (наука 2) і гармата з
  ливарні (наука 4); у Кодаку гармати й наука вже є на старті.
- **«Не на тих напали»** — похід короля приходить на 60-й день; у кампанії до нього доживає мало місій, тож це
  передусім вільна гра.
- **«Як у Бога за пазухою»** — чи реально втримати настрій 100 при 20 жителях (Магістрат і Подвір'я), треба перевірити
  ботом чи грою. Якщо ні — знизити до 15 жителів або до настрою 95.
- **«Перший серед рівних»** вимагає другого пристрою в тій самій Wi-Fi. Для тих, хто грає сам, це досягнення
  недосяжне — звична ціна мережевих досягнень.
- **«Без крові»** — лише перемога в Білій Церкві, без умови «не втративши жодного кобзаря»: у таборі Білої Церкви
  завжди лишається жовнір, а кобзар (90 здоров'я) падає за три влучання раніше, ніж переконає з шансом 10 % раз на
  10 с. З такою умовою вийшло б досягнення на везіння.

## Історична основа

- **Значки — поливані кахлі** козацького бароко XVII століття, такі знайдено на розкопках Батурина й Чигирина: товста
  рамка, кольорове поле, у медальйоні — одна рельєфна фігура (вершник, птах, лев).
- **Назви** — з реплік самої гри (Ганна після місій, лист гетьмана, епілог) і з приказок: «Один у полі не воїн»,
  «Шукай вітра в полі», кінцівка казки «мед-пиво пив, по вусах текло». Вигадано лише поєднання приказок з умовами.

## Тексти

Назви й описи uk + en — у таблицях вище, за [правилами текстів](../conventions/texts-and-terms.md) (Ратуша — Rada Hall,
морок — the Mirk, Корона, а не король). Де вони житимуть — у Steamworks і Play Console чи ще й у `locale/*.po` для
списку в грі — відкрите питання нижче.

## Графіка

Значки вже згенеровано: `__art/ideas/achievements/` — 25 кахлів і аркуші по 64 px, а в `heroes/` — гетьман і козак на
зеленому тлі для скріншота. У семи значків мотив інший, ніж у таблиці нижче: `kodak` — дерев'яна брама в земляному
валу, `hetmans_court` — гетьманська булава, `no_losses` — дубовий вінок, `lay_down_arms` — три ґнотові мушкети,
`district_freed_hard` — бунчук сторч, `one_man_army` — козак на весь медальйон, `lan_victory` — руки вохристої поливи.

### Візуальна система

#### Форма: поливана кахля з медальйоном

Кожен значок — **квадратна поливана кахля** в дусі кахлів козацького бароко XVII століття (такі знайдено на розкопках
Батурина й Чигирина): товста рамка, поле, кольорове від поливи, а посередині — опуклий круглий медальйон із одним
рельєфним мотивом. Малюється так само, як решта гри: стилізоване low poly 3D, «іграшковий» товстий рельєф, гладкі
пласкі грані, блиск поливи.

Чому саме кахля:

- **Історично й своє.** Кахлі — справжнє мистецтво козацької доби, а Чигирин є в нашій кампанії. Мотив у медальйоні
  кахлі (вершник, птах, лев) — прямо той самий прийом, що потрібен для значка: одна велика фігура в рамці.
- **Не повторює іконку застосунку.** Іконка — кругла металева золота печатка з фігурою козака й навхрест булавою та
  перначем на малиновому тлі. Кахля інша і формою (квадрат, а не коло), і матеріалом (глина й полива, а не метал),
  але така сама тепла й насичена, тож у магазині вони — одна родина.
- **Квадрат без втрат.** Steam і Google Play просять квадратний значок. Кахля заповнює квадрат до країв, тож прозорість
  не потрібна. Якщо Play Games покаже значок у колі, зріжуться лише кутові розетки, а медальйон із мотивом
  лишиться цілим (він займає 70 % ширини).
- **Закритий варіант сам себе пояснює.** Закрите досягнення — та сама кахля, **ще не полита**: матова сіро-бежева
  необпалена глина. Метафора «ще не готове» і водночас звичний для Steam сірий значок.
- **Читається в 64 px.** Рельєф кахлі — великі прості плями кольору без ліній і дрібниць.

Від чого відмовились: воскова печатка (майже повтор іконки), металевий медальйон чи монета (золото на золоті в 64 px
зливається, і знову ж схоже на іконку), бароковий щит-картуш (завитки рамки — це саме ті дрібниці, що зникають на
малому розмірі, а щит нагадує сучасні герби), клейнод як рамка (булава й пернач уже на іконці).

#### Будова значка

Частки — від сторони квадрата.

| Частина | Як | Навіщо |
|---|---|---|
| Рамка кахлі | опукла, 6–8 % з кожного боку, того ж кольору, що й поле, трохи темніша | межа значка на будь-якому тлі |
| Поле | полива групи (таблиця нижче), рівна, з відблиском | колір групи видно навіть у 32 px |
| Розетки | чотири маленькі опуклі квіточки в кутах | «кахляність»; при зрізі колом їх не шкода |
| Медальйон | коло ~70 % ширини, товстий обідок, кремово-біле тло | місце для мотиву; переживає круглий зріз |
| Мотив | один предмет чи фігура, ~60 % медальйона (≈ 42 % значка, у 64 px — близько 27 px), поливи синя, зелена, вохра, брунатна | головне, що читається |
| Світло | рівне студійне, зліва згори; блиск на поливі | однакове на всій серії |

Тексту, цифр і літер на значку немає: назву й опис показує сам магазин.

#### Категорії: колір поливи поля

| Група | Полива | Для запиту | Приблизний колір |
|---|---|---|---|
| Кампанія | кобальтова синя — синім на карті України позначено звільнені регіони, і наш бік у грі синій | `deep cobalt blue glaze` | `#2B4C9B` |
| Господарство | мідна зелена — поле, ріст; найпоширеніша полива на справжніх кахлях | `rich copper green glaze` | `#3F8A3A` |
| Бій | вохряна жовта — порох і вогонь | `warm ochre yellow glaze` | `#D99A2B` |
| Особливі воїни й Контроль | бірюзова — морок, кобза, вода чайок | `turquoise glaze` | `#2A9D9A` |
| Вільна й мережева гра | фіолетова, від марганцю | `manganese purple glaze` | `#6B3F7A` |
| Приховані | чорна, мотив — вохрою й золотом | `deep black glaze` | `#2A2220` |

Червоного поля немає навмисно: червоний у грі — колір Корони.

#### Закритий варіант (лише Steam)

Steam просить два файли на досягнення — відкритий і закритий; Google Play сірий робить сам. Закритий не генеруємо
нейромережею (вийшов би інший малюнок), а робимо з готового відкритого скриптом: сірий → тонування в колір
необпаленої глини → менше контрасту.

```python
# python -I locked.py <вхід.png> <тека-виходу>
import sys, pathlib
from PIL import Image, ImageEnhance, ImageOps

src, out = pathlib.Path(sys.argv[1]), pathlib.Path(sys.argv[2])
im = Image.open(src).convert("RGB")
side = min(im.size)
im = im.crop(((im.width - side) // 2, (im.height - side) // 2, (im.width + side) // 2, (im.height + side) // 2))
clay = ImageOps.colorize(ImageOps.grayscale(im), black="#3a332e", white="#cfc4b6")  # необпалена глина
clay = ImageEnhance.Contrast(clay).enhance(0.8)
for img, suffix in ((im, ""), (clay, "_locked")):
    img.resize((512, 512), Image.LANCZOS).save(out / f"{src.stem}{suffix}_512.png")
    img.resize((256, 256), Image.LANCZOS).save(out / f"{src.stem}{suffix}_256.png")
```

#### Розміри й файли

| Куди | Розмір | Формат | Що вантажимо |
|---|---|---|---|
| Steam (Stats & Achievements) | 256 × 256 | PNG або JPG | відкритий `<id>_256.png` і закритий `<id>_locked_256.png` |
| Google Play Console | 512 × 512 | PNG | лише відкритий `<id>_512.png` |
| Генерація | 1 : 1, найбільший, що дає Nano Banana | PNG | оригінали — `__art/generated/achievements/<id>.jpg` (тека `__art/` у git не йде) |

Генеруємо 1 : 1 і лише зменшуємо (Lanczos). Перед завантаженням — аркуш усіх 25 по 64 px на темному тлі (так їх
показує Steam) і на світлому (Play): мотив має впізнаватися з першого погляду, а групи — розрізнятися кольором поля.

### Запити для Nano Banana

#### Як працювати

1. Tripo Studio → Image, модель Nano Banana Pro (або Google AI Studio), формат 1 : 1, чотири варіанти.
2. **Перший значок** — `sich` (хата): найпростіший мотив. Запит = *початок без стилю* + полива + мотив + *хвіст*.
   Можна прикріпити фото справжньої батуринської чи чигиринської кахлі (Wikimedia Commons, `tools/art/commons.py`) як
   історичний референс — тоді початок *з референсом*.
3. Обрати варіант, що найкраще читається в 64 px (зменшити й покласти поруч з іконкою застосунку). Це **картинка-
   стиль** для всієї серії.
4. **Решта значків** — початок *з картинкою-стилем* (прикріплена — перший значок) + полива + мотив + хвіст. Початок і
   хвіст не переписувати своїми словами: саме однаковий текст тримає серію.
5. Якщо полива групи «пливе» (від значка до значка інший відтінок) — для решти значків цієї групи стилем
   прикріплювати перший готовий значок **цієї групи**. Дрібний зсув відтінку легше виправити в редакторі (зсув тону
   лише поля), ніж перегенеровувати.
6. Зібрати аркуш усіх 25 у 64 px. Що не впізнається — перегенерувати з простішим мотивом або дописати виправлення з
   [таблиці вад](#типові-вади).
7. Закриті варіанти й розміри — скриптом з розділу 1.

#### Початок без стилю (лише перший значок)

> Square game achievement icon. A single glazed ceramic stove tile in the spirit of 17th-century Ukrainian Cossack Baroque tiles, drawn as a stylized low poly 3D game asset in the style of KayKit assets: chunky toy-like relief, smooth flat-shaded surfaces, simple readable shapes, glossy glaze with soft highlights. The tile fills the whole square image edge to edge and is seen straight from the front. Layout: a thick raised square rim; inside it a flat field covered with {GLAZE}; four small simple raised rosettes in the corners; in the center a big raised round medallion, about 70 % of the tile width, with a thick rim and a smooth creamy white glazed ground. Inside the medallion, as one big bold relief glazed in warm saturated colors (cobalt blue, copper green, ochre yellow, brown):

#### Початок з історичним референсом (перший значок, якщо прикріплено фото кахлі)

> Image 1 is a historical reference: a real 17th-century Ukrainian stove tile. Take only the idea of a raised border, a central medallion and a relief motif from it, not its exact pattern, colors, cracks or wear. Draw a new, clean game achievement icon in a stylized low poly 3D style:

…і далі той самий текст, що в початку без стилю, від «A single glazed ceramic stove tile…».

#### Початок з картинкою-стилем (усі наступні значки)

> Image 1 is the style reference: an achievement icon from the same series. Keep EXACTLY the same square glazed ceramic tile: the same thick raised rim, the same four corner rosettes, the same big round medallion of the same size and position with the same creamy white ground, the same glossy low poly look, lighting, camera and color palette. Change only two things: the field around the medallion is now covered with {GLAZE}, and the relief motif in the medallion is now:

#### Полива — замість `{GLAZE}`

| Група | Текст |
|---|---|
| Кампанія | `a deep cobalt blue glaze` |
| Господарство | `a rich copper green glaze` |
| Бій | `a warm ochre yellow glaze` |
| Особливі воїни й Контроль | `a turquoise glaze` |
| Вільна й мережева гра | `a manganese purple glaze` |
| Приховані | `a deep black glaze` (і в кінці мотиву: `glazed in ochre yellow and gold`) |

#### Хвіст (спільний)

> The motif is ONE large simple silhouette, centered, filling about 60 % of the medallion, readable at 64 pixels: thick chunky parts, no thin lines, no tiny details, no extra objects, no scenery or landscape behind it. Straight front view of the tile, no perspective tilt. Glazed ceramic, NOT metal, NOT a gold coin, NOT a wax seal. Soft even studio lighting from the upper left. Bright warm saturated colors, NOT grey, NOT faded, NOT washed out, NOT dark. No text, no letters, no numbers, no inscriptions, no watermark, no border or background outside the tile, no drop shadow. Square 1:1 image.

#### Мотиви

| id | Мотив (вставити після початку) |
|---|---|
| `sich` | a whitewashed Ukrainian khata with a thick golden thatched roof, a small wooden door and one window |
| `chyhyryn` | a round golden-brown bread loaf (palianytsia) with a deep cut across the top |
| `bila_tserkva` | an unrolled parchment scroll, a hetman’s proclamation, with a big round red wax seal hanging from it on a cord |
| `kodak` | a stone fortress gateway with its two heavy wooden doors swung wide open |
| `kyiv` | a big bronze church bell with a thick rim and a heavy clapper |
| `chronicle_1648` | a thick old open chronicle book with a goose quill pen lying across the pages |
| `first_rada_hall` | a small wooden Ukrainian town hall with whitewashed walls, a steep shingle roof and a tall bell turret on top |
| `khutir_rebuilt` | a big golden wheat sheaf tied in the middle with a band |
| `hetmans_court` | a tall white Ukrainian Baroque tower crowned with a green pear-shaped cupola and a small golden finial |
| `in_clover` | a round smiling sun with a kind folk-art face and short thick rays |
| `attack_repelled` | a short wall of five thick sharpened wooden logs standing side by side, a palisade |
| `no_losses` | a Cossack sabre standing upright, point up, with a wide curved blade and a red tassel on the hilt |
| `breach` | a bronze cannon on a wooden two-wheeled carriage, side view, muzzle to the right |
| `kings_host` | a big copper kettle drum, a Cossack war drum, with two drumsticks crossed on top |
| `word_is_weapon` | a kobza, a round-bodied Ukrainian lute, crossed with a Cossack sabre |
| `lay_down_arms` | three flintlock muskets stacked upright in a pyramid, their barrels leaning together |
| `nobody_saw` | a grey wolf head in profile, howling, wrapped in a soft swirl of bluish mist |
| `at_the_helm` | a Cossack chaika boat, side view: a long low wooden boat with thick reed bundles along its sides, a single square sail and a few thick oars |
| `through_eyes` | a single big wide-open eye in folk-art style with a blue iris and a thick dark outline |
| `one_man_army` | a lone Ukrainian Zaporozhian Cossack of 1648 standing with feet apart and a sabre raised high, full body, bold silhouette; NOT a Russian Don or Kuban Cossack: no papakha, no cherkeska, no cartridge tubes |
| `land_is_yours` | a tall swallow-tailed blue Cossack banner on a wooden pole planted in the ground, the cloth waving |
| `district_freed_hard` | a hetman’s bunchuk: a wooden staff topped with a golden ball and a long flowing white horse-tail plume |
| `lan_victory` | two hands clasped in a firm handshake, white embroidered shirt cuffs |
| `mead_ran_down` | a round glazed clay jug with golden honey mead overflowing and dripping down its side |
| `gone_with_the_wind` | a brown horse galloping, side view, mane and tail flying |

Мотиви не повторюються: дві книги чи дві брами в одній серії в 64 px плуталися б, тому Чигирин — хліб, а «Літопис» —
книга; Кодак — відчинена брама, а «Напад відбито!» — частокіл. Булави й пернача немає ніде: вони на іконці
застосунку. Люльки теж немає: тютюн на значку міг би додати позначку у віковій анкеті IARC.

#### Типові вади

| Вада | Що дописати в кінець запиту |
|---|---|
| Вийшла монета чи печатка, метал замість глини | *Glazed ceramic tile, NOT metal, NOT a coin, NOT a seal, NOT round as a whole: the tile itself is square.* |
| Кахля в перспективі, видно бік | *Perfectly flat front view, the tile faces the camera, no side visible.* |
| Мотив дрібний або з кількох предметів | *The motif is much bigger, fills the medallion, ONLY one object.* |
| На кахлі з'явились літери, дата, «1648» | *Absolutely no letters, digits or symbols anywhere.* |
| Тріщини, потертості, «музейна» старість | *Brand new tile, clean even glaze, no cracks, no chips, no wear.* |
| Поле не того кольору | повторити `{GLAZE}` ще раз у кінці: *The field glaze is {GLAZE}.* |
| Рамка-завитки, бароковий орнамент | *Plain thick rim, no ornaments, no scrolls, no carved patterns.* |
| Сіре, вигоріле | *Bright warm saturated colors, NOT grey, NOT faded, NOT washed out, NOT dark.* |

## Як зробити

- **Окремий вузол поза симуляцією** (наприклад, автозавантаження `Achievements` у `scripts/campaign`): `Unlock(id)`,
  `Add(id, n)` для лічильника, а під ним — Steam (бібліотека — пункт К4 у [Steam](../release/steam.md)) чи Play Games. Симуляції він не змінює і наказом
  `GameCommand` не є. Локальний журнал `user://achievements.json` — щоб дослати, коли Steam чи Play були недоступні, і
  щоб збірка itch.io без Steam просто нічого не робила.
- **Лише свій гравець.** Симуляція йде на кожному пристрої мережевої гри, тож події всіх сторін бачать усі пристрої.
  Крім того, штучні суперники (`AiPlayer`) і бот автотесту (`EconomyAutoTest`) кличуть ті самі публічні методи міста,
  що й гравець (`CityKeeper`). Тому кожна перевірка — з умовою «сторона = `Teams.Local`» (`scripts/battle/Team.cs:32`)
  або «місто = `World.LocalColony`» (`scripts/economy/World.cs:119`).
- **Коли досягнення вимкнені** (`Achievements.Enabled`, за зразком `MissionSave.Enabled` у
  `scripts/campaign/MissionSave.cs:94` і `Settings` у `scripts/core/Settings.cs:112`): `--autotest`, `--mission=`
  (тоді й `CampaignState.Persistent == false`), `--testmap=` / `GameSession.TestMap`, `--finish=`, `--screenshot`,
  `--net-bot`, `--spectate`, прапорці правил (`--difficulty`, `--unlimited`, `--rivals`, `--king-every`, `--king-now`…)
  і «Тестова мережева гра» (`GameRules.RichStart`). Найпростіше правило: будь-які прапорці після `--` вимикають
  досягнення (гравець їх не передає, на Android їх немає), плюс `RichStart`.
- **Чого в коді бракує загалом:**
  1. *Хто вбив чи зламав, гра не знає:* `Unit.TakeDamage(float)` (`scripts/battle/Unit.cs:202`) і
     `IStructure.TakeStructureDamage(float)` (`scripts/economy/Building.cs:387`) не мають джерела. Тому в наборі
     немає досягнень «убийте N» — лише ті, що перевіряються за станом бою.
  2. *Немає подій* на кінець протистояння (`VersusTracker.Finish`), похід короля (`KingsHost.March` / «пішло») і
     кінець бою з подробицями (`Battlefield.EndFight` шле `SiteCaptured` / `AttackRepelled` без самого `Fight`).
     Їх треба додати (C#-подія чи сигнал) — це кілька рядків.
  3. *Не все є в збереженні:* втрати нападників (`Fight.FallenAttackers`), заміри бою (`FightClock`) і «похід на полі»
     (`KingsHost._onField`). Бій, відновлений зі збереження (`Battlefield.RestoreFight`), і похід, що вже йшов до
     «Продовжити», не зараховуємо — інакше втрати до збереження забулися б.
- **Заднім числом.** На першому запуску з досягненнями — розблокувати регіони кампанії за `CampaignState.Conquered`
  (`scripts/campaign/CampaignState.cs:21`), щоб ті, хто вже грав, їх отримали.
- **Очки Google Play** (кратні 5, разом не більше 1000 — перевірити в Play Console): легке 10, середнє 35, важке 80 →
  разом 995.

Обсяг: вузол `Achievements` і Steamworks.NET / Play Games — після пунктів К4 і К5 у [Steam](../release/steam.md);
самі досягнення — переважно рядок у наявному місці, плюс чотири нові події, описані вище.

## Ризики й відкриті питання

1. **«Перша Ратуша»** розблоковується за хвилину гри. Лишити як вітальне (воно ж показує в статистиці Steam, скільки
   людей узагалі почали гру) чи замінити змістовнішим?
2. **«Переконав сотню»** зі стратегії: сто переконаних за шансу 10 % раз на 10 с — це вже гринд, тому в наборі 10
   («Складіть зброю!»). Лишити 10 чи підняти до 25?
3. **«Гетьманський двір»** у кампанії недосяжний. Лишити як ціль вільної гри чи замінити на «Магістрат» (наука 5 —
   досяжний і в кампанії)?
4. **25 — верхня межа.** Запасні на заміну, якщо щось не сподобається: «Що скаже Ганна?» (приховане: довести настрій до
   нуля), «Козацькому роду нема переводу» (почати місію з трьома козаками із собою — `Colony.SpawnReserve`),
   «Безкоролів'я» (Корсунь), «Перина, латина й дитина» (Пилявці), «Високий Замок» (Львів), «Скарбниця для війська»
   (Умань не пізніше 20-го дня — треба перевірити, чи можливо), «Перша гармата» (перша гармата з ливарні — для цього
   треба подія виробництва в `Townie.Worker.cs`, бо запас гармат дають і нагороди кампанії).
5. **Список досягнень у самій грі.** Чи показувати його в меню (тоді назви й описи йдуть через `Text.Tr` у
   `locale/*.po`), чи лише в Steam і Play (тоді тексти живуть тільки в Steamworks і Play Console, uk + en)? У збірці
   itch.io без Steam досягнень тоді не буде зовсім.
6. **Заднім числом** розблоковувати досягнення кампанії тим, хто вже звільнив регіони до оновлення (за
   `CampaignState.Conquered`)? Рекомендую так.
7. **Круглий зріз у Play Games.** Чи справді Play показує значок у колі — подивитися в попередньому перегляді Play
   Console на першому завантаженому значку, перш ніж робити решту.
8. **Межа очок Google Play** (1000 на гру, кратні 5) — звірити в Play Console; розклад 10 / 35 / 80 дає 995.
