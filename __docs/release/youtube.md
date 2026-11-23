# YouTube

Канал студії **Shpak Studio** — https://www.youtube.com/@shpakstudio. Тут трейлери, короткі ролики й девлог. Канал
веде розробник у браузері, графіка й тексти — звідси.

## Канал

| Що | Як стоїть |
|---|---|
| Акаунт | shpakstudio.ua@gmail.com, той самий, що для Play Console |
| Назва й хендл | **Shpak Studio**, **@shpakstudio** — однаково на всіх платформах |
| Фото профілю | `__art/promo/common/avatar.png` |
| Банер | `__art/promo/youtube/banner.jpg` |
| Опис | українською — основний, англійською — переклад (нижче) |
| Пошта для зв'язку | shpakstudio.ua@gmail.com |
| Посилання | сайт гри; магазини — щойно з'являться |
| Ключові слова | `Shpak Studio, Держава Козаків, Kingdom of Cossacks, козаки, стратегія, містобудівник, cossacks, city builder, indie game` |

Опис каналу — студії, а не однієї гри: кожна нова гра додається своїм рядком під «Державою Козаків».

```text
Шпак невеликий, а гніздо в'є сам.

Shpak Studio – ігри з України: трейлери, ролики з ігор і щоденник розробки.

«Держава Козаків» – містобудівник і стратегія про козацьке повстання 1648 року.

Пошта: shpakstudio.ua@gmail.com
```

```text
Shpak is Ukrainian for starling: a small bird that builds its own nest.

Shpak Studio – games from Ukraine: trailers, gameplay videos and a devlog.

Kingdom of Cossacks – a city builder and strategy game about the Cossack uprising of 1648.

Contact: shpakstudio.ua@gmail.com
```

Графіка лежить у `__art/promo/youtube/` (тека не в git); робить її `python -E -P tools/store/key_art.py --only youtube`
з гілки `screenshot` ([Ключовий арт](key-art.md)). Банер — ключовий арт без напису: телефон показує лише смугу
посередині, і назва закрила б фігурки на карті. Аватар — іконка гри на розмитому тлі з неї ж, бо YouTube обрізає його
колом. `banner_areas.jpg` і `avatar_circle.jpg` поруч — лише перевірки, їх не завантажувати.

## Опубліковано

| Ролик | Мова | Посилання | Видимість |
|---|---|---|---|
| Трейлер (промо-ролик Google Play, 30 с) | українська | https://youtu.be/whLM8h1D1ig | за посиланням |
| Трейлер (промо-ролик Google Play, 30 с) | англійська | https://youtu.be/NJkfgAt0YZ8 | за посиланням |

Після кожної публікації — новий рядок сюди.

**Трейлер.** Мовні версії — два окремі відео, бо заклики й титул у ролику вже написані своєю мовою. Файли —
`__art/promo/common/video/2026-11-11/promo_play_<мова>.mp4` (не `_vscode`-копії: у них звук MP3 лише для перегляду у
VS Code), обкладинки — `__art/promo/youtube/<мова>/thumbnail.jpg`. Посилання на ролик своєї мови йде в Play Console
(Store listing → Video), а id — на сайт (`links.json` → `trailerYoutubeId`, [Сайт](site.md)).

Назва: «Держава Козаків – трейлер» / «Kingdom of Cossacks – Trailer». Опис — лист гетьмана, той самий, що в
[Google Play](google-play.md#опис): YouTube показує під роликом перші два рядки, і «Пане сотнику! Пишу з Січі…»
тягне розгорнути решту.

```text
Пане сотнику!

Пишу з Січі. Тут сніг по коліна, вітер з Дніпра і кількасот козаків, які чомусь вірять, що я знаю, що роблю.

Чаплинський забрав у мене Суботів, а у вас – хутір. Шляхта певна, що на цьому все. Хай поки так і думає.

У Корони є гусарія з крилами за плечима, гармати й магнати на перинах. У нас – сокири, шаблі й один рік.

Якщо вийде, у грудні нам дзвонитимуть дзвони Софії. Якщо ні – ніхто й не згадає, що ми були.

Як це зробити, не питайте: я й сам не знаю. Знаю тільки, що починати треба з першої хати.

Приїжджайте. І Ганну беріть – без неї ви й табору не поставите, я вас знаю.

Богдан Хмельницький
Січ, січня 1648 року

P. S. Листа спаліть. Знайдуть коронні – не жити нам обом.

#ДержаваКозаків #стратегія #містобудівник
```

```text
Pan Sotnyk!

I write from the Sich. Snow up to the knees, wind off the Dnipro, and a few hundred Cossacks who for some reason believe I know what I'm doing.

Chaplynsky took Subotiv from me, and your khutir from you. The szlachta are sure that's the end of it. Let them think so. For now.

The Crown has hussars with wings on their backs, cannons, and magnates on feather beds. We have axes, sabres and one year.

If we pull it off, come December the bells of St Sophia will ring for us. If not, no one will remember we were ever here.

Don't ask me how. I don't know myself. All I know is that it starts with the first khata.

Come. And bring Hanna – without her you couldn't so much as pitch a camp. I know you.

Bohdan Khmelnytsky
The Sich, January 1648

P.S. Burn this letter. If the Crown's men find it, we're both dead.

#KingdomOfCossacks #strategy #citybuilder
```

Теги:

```text
Держава Козаків, Kingdom of Cossacks, козаки, гра про козаків, стратегія, містобудівник, українська гра, 1648, Хмельниччина, Shpak Studio
```

```text
Kingdom of Cossacks, Держава Козаків, cossacks, cossack game, strategy, city builder, Ukrainian game, 1648, Khmelnytsky Uprising, Shpak Studio
```

## Як опублікувати новий ролик

1. **Файл.** Горизонтальний — 1920×1080; вертикальний 9:16 YouTube сам показує як Shorts (розділ нижче). Музика й
   звуки — лише з гри: тоді перевірці авторських прав нема за що зачепитися.
2. **Studio → Створити → Завантажити відео.**
3. **Назва** — «Держава Козаків – <що в ролику>», англійською — «Kingdom of Cossacks – <…>».
4. **Опис** — один-два рядки про те, що в ролику, нижче — посилання, в кінці — три хештеги (YouTube показує їх над
   назвою):

   ```text
   <що в ролику>

   Windows (itch.io): https://shpakstudio.itch.io/kingdom-of-cossacks
   Сайт: https://shpytchuk-vasyl.github.io/KingdomOfCossacksSite/

   #ДержаваКозаків #стратегія #містобудівник
   ```

5. **Мова.** Якщо в самому ролику є текст чи голос — окреме відео на кожну мову, як трейлер. Якщо ролик без слів —
   одне відео, а англійські назву й опис додати перекладом: Studio → Субтитри → ролик → «Додати мову» → англійська →
   «Назва й опис».
6. **Обкладинка** 1280×720 — кадр з гри з назвою, великими літерами, щоб читалася в маленькому розмірі.
7. **Налаштування** — як у таблиці нижче; теги — з трейлера плюс два-три про сам ролик (поле сховане під «Показати
   більше»).
8. **Після публікації** — рядок у таблицю «Опубліковано»; посилання на ролик — у девлог itch.io, якщо він про
   оновлення гри.

| Поле | Значення | Чому |
|---|---|---|
| Аудиторія | «Ні, це відео не для дітей» | Позначка «для дітей» вимикає коментарі |
| Вікові обмеження | ні | Play не приймає відео з віковим обмеженням |
| Змінений або синтетичний вміст | ні | Правило про реалістичні зображення людей і подій, а в ролику гра |
| Категорія | Ігри, поле «Назва гри» порожнє | Гри ще немає в довіднику YouTube |
| Дозволити вбудовування | так | Інакше ролик не покажуть ні Play, ні сайт |
| Кінцева заставка, підказки | без них у трейлерах | Заставка закрила б фінальний титр |
| Видимість | трейлери — **«За посиланням»**, доки немає сторінки Google Play чи Steam; решта — загальнодоступні | Трейлер закінчується закликом «Шукай на своїй платформі», а під ним мають бути посилання |

### Shorts

Короткий вертикальний ролик 15–40 с з запису гри робить одна команда — відрізок, кадрування в 9:16 і текст-хук
зверху шрифтом гри:

```powershell
powershell -File tools/video/make_short.ps1 -In build/video/siege.mp4 -Start 00:01:12 -Length 22 -Hook "Ніхто не робить ігри про Хмельниччину" -Out build/video/short_siege.mp4
```

Записати гру для нього — Godot Movie Maker (`--write-movie`) або OBS. Перший кадр — текст-хук, без логотипа й
чорного екрана. Завантажувати так само, як звичайний ролик; ті самі хештеги.

### Дописи

Допис — коротка новина на вкладці «Дописи» каналу: кнопка **«Створити»** вгорі YouTube → **«Створити допис»**. Текст, картинка або
опитування. Для чого: нова збірка, пост у девлозі, кадр з гри, питання до гравців. Картинки — кадри з
`__art/promo/common/screenshots_captioned/<мова>/`. Текст — скорочений пост з девлогу itch.io з посиланням на нього.

## Коли з'являться магазини

1. Нагорі опису кожного трейлера — по рядку на магазин, щоб посилання стояли першими під закликом ролика:

   ```text
   Google Play: https://play.google.com/store/apps/details?id=com.cossacks.kingdom
   Steam: <посилання на сторінку>
   ```

2. Видимість обох трейлерів — «Загальнодоступне»; посилання на відео не змінюється.
3. Ті самі посилання — у «Посилання» каналу.
