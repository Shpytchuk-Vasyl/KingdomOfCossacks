# Steam

Покроковий план виходу в Steam: від акаунта Steamworks до кнопки «Випустити». Чому Steam і з якими цілями (вішлисти,
ціна, теги) — розділ 5 [стратегії випуску](release-strategy.md); тут лише порядок дій і значення полів. Інтерфейс
Steamworks англійською, тож назви полів і кнопок нижче — англійською, як на сайті.

Позначки біля кроків:

- **[браузер]** — робить розробник у Steamworks (partner.steamgames.com) чи в іншому сервісі;
- **[ПК]** — команди й файли на своєму комп'ютері, поза репозиторієм;
- **[код]** — зміна в репозиторії, окремою задачею з тестом і `tools/check.ps1`.

## 0. Терміни й графік

### Правила Valve, від яких рахується все інше

| Правило | Скільки | Що з цього випливає |
|---|---|---|
| Від оплати внеску до релізу | щонайменше 21 день | платити якомога раніше: відлік іде паралельно з усім іншим |
| Податкова анкета | перевірка до 30 днів, змінити її до кінця перевірки не можна | заповнювати одразу, уважно |
| Перевірка особи (KYC), якщо Valve попросить документи | надіслати за 30 днів, перевірка до 45 робочих днів | фото паспорта й селфі — того ж дня, як прийде запит |
| Сторінка «Незабаром» до релізу | щонайменше 2 тижні публічно | реально — місяці, бо вішлисти збираються лише з живою сторінкою |
| Перевірка сторінки | 3–5 робочих днів, подавати щонайменше за 7 робочих днів | у грудні Valve відповідає повільніше — подавати до середини місяця |
| Перевірка збірки | 3–5 робочих днів, планувати 7 | збірка майже фінальна; оновлювати можна й після схвалення |
| Next Fest | одна участь на гру, потрібні публічна сторінка й демо | фест не варто витрачати на сире демо |

Джерела: [Onboarding](https://partner.steamgames.com/doc/gettingstarted/onboarding),
[Review Process](https://partner.steamgames.com/doc/store/review_process),
[Next Fest](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest). Перед кожним кроком дати —
перевіряти там, Valve їх змінює.

### Найближчі події Steam

| Подія | Дати | Реєстрація й крайні строки |
|---|---|---|
| Next Fest, лютий | 22.02–01.03.2027 | реєстрація до 10.01; трейлер на сторінці актуальний до 18.01; демо й сторінку на перевірку — до 01.02 ([сторінка фесту](https://partner.steamgames.com/doc/marketing/upcoming_events/nextfest/feb_2027)) |
| Весняний розпродаж | 18–25.03.2027 | |
| Real-Time Strategy Fest | 10–17.05.2027 | тематичний фест саме для стратегій у реальному часі з будівництвом і ресурсами ([перелік подій](https://partner.steamgames.com/doc/marketing/upcoming_events)) |
| Next Fest, червень | 14–21.06.2027 | дати строків — на сторінці фесту, коли Valve її відкриє |
| Літній розпродаж | 24.06–08.07.2027 | на розпродаж реліз не ставити: гра губиться серед знижок |
| Ukrainian Games Festival | серпень (так було досі) | подача через форму організаторів (Palaye), безкоштовно, до ~1 серпня |

### Два шляхи

Початок однаковий: акаунт у листопаді, сторінка «Незабаром» — до кінця грудня. Розходяться шляхи на демо.

| | Шлях А: лютневий Next Fest | Шлях Б: червневий Next Fest |
|---|---|---|
| Демо готове | до 01.02.2027 | до середини травня 2027 |
| ПК-доробки (розділ 6) | у січні, разом з Google Play | лютий–квітень, з відгуками Steam Playtest |
| Реліз | квітень 2027, після весняного розпродажу | друга половина липня 2027, після літнього розпродажу |
| Ризик | сире демо на єдиному фесті; грудень уже зайнятий Google Play | пізніший реліз; але вішлисти збираються довше |

**Рекомендовано шлях Б**: Next Fest буває раз на гру, а без розділу 6 демо отримає відгуки «мобільний порт». Вибрати
шлях — до 10 січня (дедлайн реєстрації на лютий).

## 1. Акаунт Steamworks

Усе в цьому розділі — **[браузер]**.

### 1.1. Підготувати заздалегідь

- [ ] **Steam-акаунт студії** на shpakstudio.ua@gmail.com (той самий, що для itch.io і Play Console), не особистий:
      ним входять у Steamworks і заливають збірки.
- [ ] **Steam Guard через застосунок Steam на телефоні** на цьому акаунті. Без телефона чи застосунку Valve не
      дасть ставити збірки живими на випущеній грі.
- [ ] **Закордонний паспорт** — для перевірки особи; ім'я латиницею — точно як у паспорті.
- [ ] **РНОКПП** (ідентифікаційний код) — у податковій анкеті це «foreign TIN».
- [ ] **Рахунок у USD, що приймає SWIFT.** Valve платить лише доларами SWIFT-переказом. Власник рахунку має
      збігатися з юридичним ім'ям у Steamworks, тому в банку спитати, як саме ім'я власника стоїть у реквізитах SWIFT
      (для ФОП часто «FOP …»), і в Steamworks писати так само.
- [ ] **ФОП чи фізособа** — вирішити з бухгалтером до анкети. ФОП 3-ї групи зазвичай вигідніший; потрібен КВЕД
      58.21 «Видання комп'ютерних ігор». Ставки податків звірити з бухгалтером, тут їх не фіксуємо.

### 1.2. Реєстрація

- [ ] Відкрити https://partner.steamgames.com/steamdirect → **Sign In** (веде на
      https://partner.steamgames.com/newpartner/?signup_type=1) → увійти акаунтом студії. Окремого пункту меню
      «Paperwork» немає: документи — це перші екрани майстра реєстрації, що відкривається після входу.
- [ ] Майстер: юридичне ім'я, адреса, контакти, потім прочитати й підписати NDA і Steam Distribution Agreement.
      Усе — латиницею, бо ці дані йдуть у SWIFT-переказ і в податкову форму США:

| Поле | Що вписати |
|---|---|
| Офіційна назва (Legal name) | Ім'я отримувача з реквізитів SWIFT доларового рахунку, куди платитиме Valve, — літера в літеру (для рахунку ФОП там часто «FOP …» чи «PE …», для особистого — ім'я й прізвище як у закордонному паспорті). Без «Shpak Studio»: назва студії йде в поля Developer і Publisher сторінки (розділ 2). Змінити потім важко — доки рахунку немає, краще спершу відкрити його |
| Різновид компанії | `Sole Proprietorship` — і для ФОП, і для фізособи, що сама володіє грою |
| Юридична адреса, місто, область, індекс | Адреса реєстрації, як вона записана в банку, латиницею: `vul. Shevchenka 10, kv. 5`, `Lviv`, `Lviv Oblast`, `79000` |
| Країна | Ukraine |
| Пошта для платіжних сповіщень | shpakstudio.ua@gmail.com |
- [ ] **Pay the Steam Direct fee**: 100 USD за одну гру. Повертається з виплат, коли виручка гри (Adjusted Gross
      Revenue) перейде 1000 USD. Демо й плейтест — дочірні застосунки гри, окремо не оплачуються. Від цієї миті
      починається відлік 21 дня.
- [ ] **Bank information**: реквізити з 1.1. Назву й адресу банку брати з PDF «SWIFT-реквізити» банку, а не з
      довідників (для Monobank це JSC UNIVERSAL BANK, 23 Olenivska Str., Kyiv, 04080). Поле «Штат/область банку»
      приймає лише 3 символи — для України лишити порожнім. **Банк-посередник для України обов'язковий**, а в
      реквізитах Monobank його немає: назву, SWIFT, адресу й кореспондентський рахунок питати в чаті банку. Банківські
      дані можна виправити й пізніше, до першої виплати.
- [ ] **Tax interview** (форма **W-8BEN**, не W-8BEN-E), відповіді по екранах:
      Profile — «in my own name … Individual, Sole Proprietor / DBA»; ім'я підставляється з реєстрації, «name at
      birth» — як у закордонному паспорті, «Business, Trade, DBA» — порожньо, документ — закордонний паспорт;
      Permanent Address — та сама, що в банку; Consents — Yes і Yes; US citizen — No; U.S. Person tests — None of the
      above; Treaty — Ukraine; TIN — Yes, лише поле Ukraine TIN = РНОКПП; Effectively Connected Income — No.
      Перед підписом звірити рядки 9–10 форми: Ukraine, стаття 12 (роялті), 10 % — ставка з продажів покупцям у
      США. Підпис — ім'я з рядка 1. Після надсилання анкету до 30 днів не можна змінити.
- [ ] **Identity verification (KYC)**: після податкової анкети Valve може попросити документи. Тоді в кабінеті
      Steamworks з'являється завдання з посиланням Dropbox File Request: кольорове фото сторінки з фото
      закордонного паспорта (не обрізане, видно всі чотири кути, без відблисків) і селфі з тим самим паспортом у
      руках. Завантажити треба протягом 30 днів, а перевірка триває до 45 робочих днів — і без неї гра в Steam не
      вийде. Тому документи надсилати одразу.
- [ ] Записати **App ID** гри (з'являється після оплати) у цей документ, у розділ 5.

Виплати: раз на місяць, якщо за попередній місяць набралося понад 100 USD; менше — переходить на наступний місяць.

## 2. Застосунок і сторінка: поля

**[браузер]**: App Admin гри → **Edit Store Page** і **Edit Steamworks Settings**. Поки сторінка не пройшла
перевірку й не натиснуто «Post as Coming Soon», її бачать лише учасники Steamworks.

### 2.1. Basic Info

| Поле | Значення | Чому |
|---|---|---|
| Name | **Kingdom of Cossacks**; для української мови — **Держава Козаків** | Назва в Steam та сама, що всюди ([стратегія, розділ 2](release-strategy.md#2-спільне-для-всіх-магазинів)) |
| Developer / Publisher | **Shpak Studio** | Як на itch.io і в Play |
| Website | сайт гри ([site.md](site.md)) | Посилання — лише в цих полях: в описі Steam посилання заборонені |
| Support email | shpakstudio.ua@gmail.com | |
| Supported OS | Windows (64-bit). Linux — коли буде збірка (розділ 6) | Valve перевіряє, що гра запускається на кожній позначеній ОС |
| Genre | Strategy, Simulation, Indie | |
| Features | **Single-player**, **LAN PvP**, **Cross-Platform Multiplayer** (ПК і телефони Android в одній грі) | Мережева гра — завжди протистояння ([мережева гра](../game-design/multiplayer.md)), тому PvP, а не Co-op |
| Features пізніше | Steam Achievements, Steam Cloud, Partial / Full Controller Support — **лише коли вже є у збірці** | Позначене, але не зроблене — підстава відхилити збірку |
| Languages | Ukrainian і English: **Interface** — так; Full Audio і Subtitles — ні | Голосу в грі немає: звук синтезується кодом |
| Release date | спершу текстом «2027», точна дата — після вибору шляху (розділ 0) | |
| Early Access | ні: Steam-версія — повна платна гра ([стратегія, «Ціна»](release-strategy.md#ціна)) | |

### 2.2. Системні вимоги

| | Minimum | Recommended |
|---|---|---|
| OS | Windows 10 64-bit | Windows 11 64-bit |
| Graphics | відеокарта з Vulkan 1.0 або DirectX 12 | заміряти |
| Memory | заміряти | заміряти |
| Storage | 500 MB available space (збірка ~220 МБ) | те саме |

Пам'ять і процесор — заміряти на найслабшому доступному ПК під час облоги (Диспетчер завдань і
`--perf`, [заміри](../developer-guide/performance.md)) і вписати з запасом.

### 2.3. Content Survey

Три частини, усі обов'язкові до подачі сторінки.

- **General Content**: насильство є — історичні бої шаблями, мушкетами й гарматами, без крові. Решта (секс,
  нецензурщина, азартні ігри, покупки) — ні. З цих відповідей Steam сам виводить вікові рейтинги для країн.
- **Mature Content**: ні.
- **AI Generated Content** → **Pre-Generated**: так. **Live-Generated**: ні. Steam показує цей текст на сторінці
  гри, тому писати рівно те, що правда. Речення про код і переклад лишити, лише якщо так і було:

```text
The 3D models of buildings, people and units were generated with Tripo from text and image prompts and then set up in the game by the developer. The key art used for the store capsules and marketing was made with AI image generation. Parts of the code and the English translation were written with the help of AI assistants and reviewed by the developer. Music and sound effects are synthesized by the game's own code; no AI-generated audio is used. The game does not generate any content with AI while it is running.
```

### 2.4. Тексти сторінки

Тексти — список особливостей, погоджений для [сайту](site.md): заголовки — рядки з гри в «», під ними по реченню.
Рядків про ранню збірку, вимоги й непідписаний exe тут немає: вимоги в Steam — окремим полем, а SmartScreen не
спрацьовує на іграх зі Steam.

**Short description** (до 300 символів):

```text
A city builder and strategy about the 1648 uprising. Build a Cossack town, raise regiments, free Ukraine region by region. In any battle, take direct control of a single warrior
```

```text
Містобудівник і стратегія про повстання 1648 року. Будуй козацьке місто, збирай полки, звільняй Україну регіон за регіоном. У будь-якому бою візьми одного воїна під пряме керування
```

**About This Game** (BBCode; `[h2]` — заголовок, поле приймає й GIF-и — їх ставити під заголовками за бажанням):

```text
Ukraine, 1648. Cossacks and peasants rise against the Crown, and you are a Sotnyk the Hetman has trusted with his people. Build your town, raise an army and free your homeland.

[h2]“A state is not built with sabres”[/h2]
Everyone has a job: felling timber, grinding flour, brewing mead. And when life turns hard, they down tools and riot.

[h2]“We are attacked!”[/h2]
Don’t wait for the squad to sort it out: take over any warrior and lead him yourself.

[h2]“No king – but the szlachta are still here”[/h2]
Ten missions based on the real events of 1648, each opening with a letter from the Hetman.

[h2]“Without blood”[/h2]
A kobzar takes an enemy building by word – without a single shot.

[h2]“No fortress will ask a Cossack where his chaika is bound”[/h2]
Chaikas fire broadsides from the river and land Cossacks right under the walls.

[h2]“Good luck, Pan Sotnyk!”[/h2]
Free play against rival towns – or with friends over Wi-Fi, phones and PCs in one game.

[h2]“Our children will learn to read”[/h2]
In Ukrainian and English.

No ads. Plays offline.

One Cossack, one laptop and the whole of 1648.
```

```text
Україна, 1648 рік. Козаки й селяни повстають проти Корони, а ти – сотник, якому гетьман довірив людей. Збудуй своє місто, збери військо й звільни рідний край.

[h2]«Шаблями держави не збудуєш»[/h2]
Кожен житель при ділі: рубає ліс, меле борошно, варить мед. А як людям зле – кидають роботу й бунтують.

[h2]«На нас напали!»[/h2]
Не чекай, поки загін розбереться: візьми будь-якого воїна на себе й веди його сам.

[h2]«Короля нема, а шляхта є»[/h2]
Десять місій за справжніми подіями 1648 року, і перед кожною – лист гетьмана.

[h2]«Без крові»[/h2]
Кобзар бере ворожу будівлю словом – без жодного пострілу.

[h2]«Жодна фортеця не спитає козака, куди пливе його чайка»[/h2]
Чайки бʼють бортовим залпом з річки й висаджують козаків під самі мури.

[h2]«Хай щастить, пане сотнику!»[/h2]
Вільна гра проти міст-суперників – або з друзями по Wi-Fi, телефони й ПК в одній грі.

[h2]«Наші діти вчитимуться читати»[/h2]
Гра українською й англійською.

Без реклами. Без інтернету.

Один козак, один ноутбук і цілий 1648 рік.
```

Англійський текст — у полях за замовчуванням, український — у тих самих полях після перемикача мови на Ukrainian
(Edit Store Page → Description). Інші мови
сторінки (pl, de, pt-BR, tr, zh-Hans — [стратегія 5.2](release-strategy.md#52-сторінка-і-запуск)) — після запуску
сторінки, лише описи.

### 2.5. Теги

**[браузер]**: Edit Store Page → Tags. Порядок важливий: перші п'ять важать найбільше.

City Builder, Strategy, Historical, Real-Time Strategy, Management, Colony Sim, 3D, Singleplayer, Multiplayer, Indie,
Base Building, Resource Management, Early Modern, Military, Tactical, Economy, Atmospheric, Third Person, Sandbox,
Relaxing.

Тег **Local Multiplayer** у Steam означає гру вдвох на одному пристрої, тому його немає; мережеву гру показують
функції з 2.1 (LAN PvP, Cross-Platform Multiplayer).

## 3. Графіка

### 3.1. Капсули й бібліотека

Усе ріжеться з ключового арту `__art/promo/common/key_art/` ([ключовий арт](key-art.md)), назву гри пише скрипт шрифтом Kurale,
як для Google Play. Готове — у `__art/promo/steam/<мова>/` (тека не в git, як решта `__art/`).

| Що | Розмір | З якого арту | Назва на картинці |
|---|---|---|---|
| Header Capsule | 920×430 | wide | так |
| Small Capsule | 462×174 | wide, середина | так, назва майже на всю капсулу: Steam показує її в 231×87 і менше |
| Main Capsule | 1232×706 | wide | так |
| Vertical Capsule | 748×896 | tall | так |
| Page Background | 1438×810, необов'язково | wide, притемнений | ні |
| Library Capsule | 600×900 | tall | так |
| Library Header | 920×430 | wide (можна той самий, що Header Capsule) | так |
| Library Hero | 3840×1240 | wide, смуга карти | **ні** — жодного тексту; важливе — в центрі, краї Steam обрізає |
| Library Logo | PNG з прозорістю, 1280 завширшки та/або 720 заввишки | — | лише назва, нічого більше |
| Іконки | community icon 184×184 і client icon `.ico` | печатка `assets/ui/icon.png` | ні |

Правила Valve для капсул: на картинці лише назва гри — без цитат, «Wishlist now», знижок, нагород і дат; назва
читається на тлі ([Graphical Assets](https://partner.steamgames.com/doc/store/assets/standard),
[Library Assets](https://partner.steamgames.com/doc/store/assets/libraryassets)).

- [ ] **[код]** У `tools/store/key_art.py` (гілка `screenshot`) додати `--only steam`: усі капсули з таблиці в
      `__art/promo/steam/en/` з назвою «Kingdom of Cossacks» і в `__art/promo/steam/uk/` з «Держава Козаків», плюс Library Logo
      з прозорістю й Hero без тексту.
- [ ] Перевірити очима: зменшити Small Capsule до 231×87 — назва читається.
- [ ] **[браузер]** Edit Store Page → **Graphical Assets**: англійські — за замовчуванням, українські — для мови
      Ukrainian (кожна капсула має перемикач мови).
- [ ] **[браузер]** Library Assets → поставити Logo на Hero в прев'ю (зліва знизу чи по центру — як краще видно).

### 3.2. Скриншоти

Кадри — ті самі, що в Google Play, але **без підписів** ([кадри магазинів](README.md#кадри-магазинів)),
плюс один з інтерфейсом будівництва. Мінімум 1920×1080, 16:9.

| № | Файл у `__art/promo/common/screenshots/2026-11-09/picked/` | Для всіх віків |
|---|---|---|
| 1 | `01c_eyes_smoke.png` | ні — бій |
| 2 | `02_city.png` | **так** |
| 3 | `03_campaign_en.png`; для української — `03_campaign.png` | **так** |
| 4 | `05b_economy_farm.png` | **так** |
| 5 | `06_word.png` | **так** |
| 6 | `07_players.png` | ні — бій |
| 7 | `08_kodak.png` | ні — бій |
| 8 | новий: смуга будівництва відкрита, місто на половині розвитку, 3840×2160 | **так** |

- [ ] **[ПК]** Зняти кадр 8: `tools/screenshots.ps1` у гілці `screenshot` ([кадри магазинів](README.md#кадри-магазинів)),
      нову серію — у нову підтеку з датою, старі не чіпати.
- [ ] **[ПК]** Зменшити кадри 3840×2160 до 1920×1080 у `__art/promo/steam/screenshots/`. Steam приймає й 4K, але 1080p
      важить менше й показується так само.
- [ ] **[браузер]** Graphical Assets → Screenshots: залити в порядку таблиці; позначити **Suitable for all ages**
      кадри з «так» (Valve вимагає щонайменше чотири без насильства). Кадр 3 — окремо для англійської й української.

### 3.3. Трейлер

- [ ] **[браузер]** Edit Store Page → Trailers: залити `__art/promo/common/video/2026-11-11/promo_play_en.mp4` (оригінал, не
      `_vscode`-копію). Для сторінки «Незабаром» 30 с досить; YouTube-посилання Steam не приймає — лише файл.
- [ ] Головний трейлер 60–75 с —
      до Next Fest: на шляху А — до 18.01 (Valve того дня бере трейлери для ролика фесту), на шляху Б — до травня.
      Ставити першим, 30-секундний — другим.

## 4. Подача сторінки й «Незабаром»

- [ ] **[браузер]** Перевірити, що заповнено все в **Your Store Presence** (у Steamworks зелені галочки): Basic Info,
      тексти uk+en, теги, капсули, бібліотека, скриншоти, трейлер, Content Survey, системні вимоги.
- [ ] Перечитати сторінку очима гравця (кнопка Preview): жодної назви референсу, жодних обіцянок того, чого немає в
      грі ([стратегія, розділ 2](release-strategy.md#2-спільне-для-всіх-магазинів)).
- [ ] **[браузер]** **Mark as ready for review** — щонайменше за 7 робочих днів до бажаної дати; у грудні — до
      середини місяця.
- [ ] Відповісти на зауваження Valve, якщо будуть, і подати знову.
- [ ] Після схвалення — **Post as Coming Soon**: сторінка публічна, вішлисти пішли.

Одразу після публікації:

- [ ] Сайт: кнопка «До списку бажань» на першому екрані — віджет Steam ([site.md](site.md)).
- [ ] itch.io: поле App store links → Steam ([itch.io](itch/README.md#1-акаунт-і-сторінка)).
- [ ] YouTube: посилання на Steam в описах роликів; ролики — загальнодоступні ([youtube.md](youtube.md)).
- [ ] Пост у девлозі (Telegram, DOU, itch) з посиланням на сторінку.
- [ ] Steam → сторінка гри → **Post an announcement**: перша новина, щоб у підписників сторінки щось з'явилося.

## 5. Збірка і SteamPipe

App ID: `<вписати після розділу 1>`, depot Windows: `<App ID + 1>` (Steamworks створює його сам).

### 5.1. Один раз: Steamworks

- [ ] **[браузер]** Steamworks Settings → Installation → **General Installation**: Launch Option — Executable
      `kingdom_of_cossacks.exe`, Launch Type «Launch (Default)», Operating System — Windows, CPU — 64-bit.
- [ ] **[браузер]** SteamPipe → **Depots**: перейменувати depot за замовчуванням на «Kingdom of Cossacks Windows»,
      OS — Windows, мова — усі.
- [ ] **[браузер]** **Publish** → Prepare for Publishing → Publish to Steam (кожна зміна налаштувань Steamworks
      діє лише після цього).
- [ ] **[браузер]** Перевірити, що depot є в пакетах гри (Associated Packages & DLC): у пакеті для продажу й у
      Developer Comp — інакше збірка не поставиться навіть собі.

### 5.2. Один раз: SteamCMD

- [ ] **[ПК]** Завантажити Steamworks SDK (Steamworks → SDK Downloads) і розпакувати поза репозиторієм, наприклад
      у `C:\steamworks_sdk`.
- [ ] **[ПК]** Запустити один раз `C:\steamworks_sdk\tools\ContentBuilder\builder\steamcmd.exe`: він докачає себе
      і закриється (`quit`).
- [ ] **[ПК]** Створити `C:\steamworks_sdk\tools\ContentBuilder\scripts\app_build_<App ID>.vdf`:

```text
"AppBuild"
{
	"AppID" "<App ID>"
	"Desc" "<версія з project.godot>"
	"ContentRoot" "C:\ProjectsNew\kingdom_of_cossacks\build\windows\"
	"BuildOutput" "..\output\"
	"SetLive" "beta"
	"Depots"
	{
		"<App ID + 1>"
		{
			"FileMapping"
			{
				"LocalPath" "*"
				"DepotPath" "."
				"Recursive" "1"
			}
			"FileExclusion" "*.pdb"
		}
	}
}
```

`SetLive "beta"` сам ставить нову збірку на гілку `beta`: так кожну версію спершу пробують у себе. Гілку
`default`, яку отримують гравці, Valve автоматично ставити не дає — лише руками (5.3). Гілку `beta` створити в
SteamPipe → Builds → Branches перед першою заливкою. Перевірити сценарій без заливки — додати рядок
`"Preview" "1"`.

### 5.3. Кожна версія

- [ ] Зелений `tools/check.ps1`, версія піднята ([README випуску](README.md#як-випустити-нову-версію)).
- [ ] Зібрати Windows-версію у `build/windows/` ([README випуску](README.md#збірка-для-windows)).
- [ ] У `.vdf` поправити `Desc` на нову версію.
- [ ] **[ПК]** Залити (перший раз попросить пароль і код Steam Guard, далі пам'ятає вхід):

```powershell
& C:\steamworks_sdk\tools\ContentBuilder\builder\steamcmd.exe +login <акаунт студії> +run_app_build ..\scripts\app_build_<App ID>.vdf +quit
```

- [ ] Журнал — у `C:\steamworks_sdk\tools\ContentBuilder\output\*.log`, якщо щось не так.
- [ ] **[браузер]** SteamPipe → Builds: збірка з'явилася на `beta`.
- [ ] **[ПК]** Клієнт Steam → гра → Properties → Betas → `beta`. Поставити, запустити, пройти перші хвилини
      місії, вийти й зайти знову — збереження на місці (`%APPDATA%\kingdom_of_cossacks`).
- [ ] **[браузер]** Builds → ця збірка → **Set build live on branch: default** → Preview Change → Set Build Live.
      До релізу `default` бачать лише учасники Steamworks.

## 6. ПК-доробки в коді

Valve нічого з цього не вимагає, але без цього відгуки будуть «мобільний порт», а демо на Next Fest програє.
Порядок — за важливістю. Кожен пункт — **[код]**, з тестом чи тест-картою, і документ області оновлюється разом з
кодом.

| № | Що | Зараз | Зробити | Потрібно до |
|---|---|---|---|---|
| К1 | Повний екран | у налаштуваннях немає; гра стартує у вікні 1280×720 | Налаштування «Вікно / На весь екран» (без рамки), за замовчуванням — на весь екран; Alt+Enter і F11 перемикають; пишеться в `settings.cfg` | Playtest |
| К2 | Esc у головному меню й на карті кампанії | нічого не робить ([roadmap](../roadmap.md)) | Esc — назад або «Вийти з гри?» | Playtest |
| К3 | Steam Cloud | — | без коду, розділ 7 | Playtest |
| К4 | Бібліотека Steamworks | немає | Погодити бібліотеку (нижче). Ініціалізація поза симуляцією; без запущеного Steam (збірка itch.io) гра працює як є — `RestartAppIfNecessary` не викликати, щоб та сама збірка йшла й на itch.io. `steam_api64.dll` — поруч з exe | Досягнення |
| К5 | Досягнення | немає | 15–25 штук, набір — той самий, що для Google Play ([стратегія 3.1](release-strategy.md#31-технічні-вимоги)). Розблоковує пристрій гравця поза симуляцією — не наказ `GameCommand`; тест-карти, автотест і `--mission` нічого не розблоковують. Назви й описи uk+en і значки 256×256 заводяться в Steamworks → Stats & Achievements | Реліз |
| К6 | Геймпад | немає зовсім | Етап 1 без коду: Steamworks → Steam Input → офіційна конфігурація «геймпад як клавіатура й миша» — Steam Deck дасть «Playable». Етап 2: справжній геймпад у Godot (дії в Input Map, фокус кнопок, підказки кнопок геймпада) — для «Verified» | Етап 1 — реліз; етап 2 — після |
| К7 | Steam Deck | не перевірено | Текст не дрібніший за 9 px при 1280×800 (інтерфейс розрахований на висоту 720, тож на Deck він ×1,1 — перевірити найдрібніший шрифт); 30 fps при 800p | Запит на перевірку Deck |
| К8 | Демо | немає | Окремий пресет експорту «Windows demo» з тегом можливості `demo`; у грі `OS.HasFeature("demo")` лишає дві перші місії кампанії й обмежену вільну гру ([стратегія 5.1](release-strategy.md#51-технічне)); збереження ті самі, тож прогрес переходить у повну гру | Next Fest |
| К9 | Linux | немає | Пресет експорту Linux, другий depot; перевірка на Deck | Після релізу |

**Бібліотека Steamworks** — рішення погодити до К4, бо це нова залежність
([бібліотеки](../conventions/libraries.md)). Офіційної C#-збірки GodotSteam немає (лише сторонні C#-обгортки до
GDExtension), тож варіанти: **Steamworks.NET** — найпоширеніша обгортка Steamworks для C#, повний API; або
**Facepunch.Steamworks** — зручніший C#-стиль, але менший API. Для досягнень і хмари вистачить будь-якої;
рекомендовано Steamworks.NET як найзрілішу.

## 7. Steam Cloud без коду

Auto-Cloud: Steam сам забирає файли збережень після виходу з гри й повертає їх на іншому ПК чи Deck
([Steam Cloud](https://partner.steamgames.com/doc/features/cloud)). Код гри не змінюється.

- [ ] **[браузер]** Steamworks Settings → Application → **Steam Cloud**: Byte quota per user — `52428800`
      (50 МБ), Number of files per user — `20`. Save.
- [ ] **[браузер]** Root Paths (у тій самій сторінці, Auto-Cloud):

| Root | Subdirectory | Pattern | OS | Recursive |
|---|---|---|---|---|
| WinAppDataRoaming | `kingdom_of_cossacks` | `campaign.json` | [Cross-Platform] | ні |
| WinAppDataRoaming | `kingdom_of_cossacks` | `mission.json` | [Cross-Platform] | ні |
| WinAppDataRoaming | `kingdom_of_cossacks` | `free_play.cfg` | [Cross-Platform] | ні |

`settings.cfg` не синхронізується навмисно: графіка своя для кожного пристрою (Deck і потужний ПК). `logs\`,
`shader_cache\` і `mission.json.tmp` теж лишаються локально ([збереження](../architecture/saves.md)).

- [ ] **[браузер]** Коли буде Linux-збірка (К9): Root Overrides → Original Root WinAppDataRoaming, OS Linux, New Root
      **LinuxXdgDataHome** — Godot на Linux пише ту саму теку в `~/.local/share/kingdom_of_cossacks`.
- [ ] **[браузер]** Publish.
- [ ] **[ПК]** Перевірити: консоль клієнта Steam (`steam://open/console`) → `testappcloudpaths <App ID>` і
      `set_spew_level 4 4` → запустити гру, зберегтися, вийти — у консолі видно заливку. На другому ПК (чи після
      видалення `%APPDATA%\kingdom_of_cossacks`) — збереження повертається. Наприкінці `testappcloudpaths 0` і
      `set_spew_level 0 0`. Журнал — `<тека Steam>\logs\cloud_log.txt`.
- [ ] **[браузер]** Basic Info → Features: **Steam Cloud**.

## 8. Steam Playtest і демо

### 8.1. Playtest — відгуки про ПК-керування

Безкоштовний: на сторінці гри з'являється кнопка «Request access», і гравці отримують гру без покупки. Відгуків
у магазині плейтест не дає — лише відгуки, які гравці пишуть самі в обговореннях чи девлогу.

- [ ] **[браузер]** App Admin гри → **Create Playtest**: з'являється окремий застосунок зі своїм depot.
- [ ] **[ПК]** Друга копія `.vdf` з App ID плейтесту; залити ту саму збірку.
- [ ] **[браузер]** Playtest → кількість місць (100–500 для початку) → увімкнути.
- [ ] Посилання на плейтест — у девлог, Telegram, itch; збирати відгуки про миш, клавіші й вікно (К1–К2).

### 8.2. Демо для Next Fest

- [ ] **[код]** К8: пресет «Windows demo» і обмеження в грі.
- [ ] **[браузер]** Головна сторінка гри в Steamworks → розділ з пакетами, DLC і демо → **Create Demo**: окремий
      застосунок, внеску не треба.
- [ ] **[браузер]** Сторінка демо: найпростіше — без своєї сторінки, кнопка «Download Demo» на сторінці гри.
- [ ] **[ПК]** Третя копія `.vdf` з App ID демо, `ContentRoot` — тека збірки демо.
- [ ] **[браузер]** Release checklist демо → на перевірку: на шляху А — до 01.02 (краще до 18.01, щоб потрапити в
      Press Preview), на шляху Б — щонайменше за 3 тижні до фесту.
- [ ] **[браузер]** Зареєструватися на Next Fest (посилання — на сторінці фесту в [переліку подій](https://partner.steamgames.com/doc/marketing/upcoming_events)).
      Для червня реєструватися й на Real-Time Strategy Fest (10–17.05).
- [ ] Під час фесту: трансляція 30 хв через Steam Broadcasting на сторінці гри, новина-анонс, відповіді в обговореннях.

## 9. Реліз

### 9.1. Ціна

- [ ] **[браузер]** App Admin → **Pricing** → Propose pricing: **6,99 USD**, решту валют — кнопка рекомендованих
      Steam регіональних цін (для України не перераховувати за курсом). Ціну Valve схвалює окремо — подати
      щонайменше за тиждень до релізу.
- [ ] **[браузер]** **Launch Discount**: 10–15 % ([стратегія, «Ціна»](release-strategy.md#ціна)), на 7 днів. Valve
      дозволяє 10–40 %, 7–14 днів, і налаштувати її можна **лише до релізу** — праворуч від дати релізу на головній
      сторінці застосунку. Ціну після цього не підвищувати: після підвищення 30 днів без знижок.

### 9.2. Дата

- [ ] Вівторок–четвер, 10:00 за тихоокеанським часом (20:00 за Києвом), не в тиждень великого розпродажу
      (розділ 0). Вписати в Basic Info → Release date точну дату.
- [ ] Щонайменше за 2 тижні до неї сторінка «Незабаром» має бути публічною (на обох шляхах це вже давно так).

### 9.3. Перевірка збірки

- [ ] Збірка релізу — на `default` (5.3). Позначені функції (Cloud, досягнення, контролер) — справді є.
- [ ] **[браузер]** App Admin → **Release checklist**: усе зелене → **Mark as ready for review** для збірки — за 7
      робочих днів до дати.
- [ ] Відповісти на зауваження Valve, якщо будуть.

### 9.4. Ключі

- [ ] **[браузер]** Steamworks → Request Product Keys: для преси, стрімерів і кураторів
      ([стратегія 8.3–8.4](release-strategy.md#83-медіа-й-прес-розсилка)) — розіслати за 2 тижні до релізу.
- [ ] **[браузер]** **Curator Connect**: 50 ключів кураторам містобудівників і стратегій.

### 9.5. День релізу

- [ ] **[браузер]** О 10:00 PT — кнопка **Release App** на сторінці застосунку. Steam сам розсилає листи всім, хто
      додав гру до списку бажань.
- [ ] Новина на сторінці гри, пости в девлозі й спільнотах ([стратегія 8](release-strategy.md#8-просування)).
- [ ] Оновлення мобільної версії того ж дня з посиланням на Steam (крос-промо).
- [ ] Перші два тижні — відповідати на кожен відгук; мета — 10+ відгуків (статус «Позитивні»).

## 10. Після релізу

- [ ] **[браузер]** Steamworks → **Steam Hardware Compatibility Review**: запит на перевірку Steam Deck (після
      К6 етапу 1 й К7).
- [ ] Linux-збірка й другий depot (К9), Root Override у Cloud (розділ 7).
- [ ] Розпродажі: реєстрація в переліку подій Steam. Перші 30 днів після релізу знижок немає (крім знижки запуску);
      між звичайними знижками — 30 днів, сезонні розпродажі (весняний, літній, осінній, зимовий) — без цієї паузи.
- [ ] Кожне оновлення — SteamPipe (5.3) і новина на сторінці гри.
- [ ] Microsoft Store з тією самою збіркою ([стратегія 7](release-strategy.md#7-microsoft-store)).
