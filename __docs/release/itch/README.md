# itch.io

Гра на itch.io — збірка для Windows, безкоштовно.

| | |
|---|---|
| Профіль студії | https://shpakstudio.itch.io/ |
| Сторінка гри | https://shpakstudio.itch.io/kingdom-of-cossacks |
| Девлог | https://shpakstudio.itch.io/kingdom-of-cossacks/devlog |
| Керування | https://itch.io/dashboard (вхід — shpakstudio.ua@gmail.com) |

Інтерфейс itch.io лише англійською, тож назви полів нижче — англійською.

## 1. Акаунт і сторінка

Профіль: **Shpak Studio**, аватар `__art/promo/common/avatar.png`, посилання на сайт і YouTube-канал, двофакторний
вхід увімкнений. Виплати (Payouts) і податкова анкета не налаштовані — вони не потрібні, доки гра безкоштовна.

Що стоїть на сторінці гри (Dashboard → гра → **Edit game**):

| Поле | Значення | Чому |
|---|---|---|
| Title | **Kingdom of Cossacks / Держава Козаків** | Пошук itch.io — англійською |
| Short description or tagline | `A city builder and strategy game about the Cossack uprising of 1648` | Той самий рядок, що в описі YouTube-каналу |
| Kind of project | Downloadable | |
| Release status | In development | Чесно щодо ранньої збірки |
| Pricing | No payments | «$0 or donate» — пізніше, після налаштування Payouts |
| Uploads | канал `windows`, файл `kingdom-of-cossacks-windows.zip` | Заливає butler (розділ 2), руками не додавати |
| Genre | Strategy | |
| Tags | `3D`, `Base Building`, `City Builder`, `Economy`, `Godot`, `Historical`, `Management`, `Real time strategy`, `Singleplayer`, `Ukraine` | До 10; «Strategy» уже є в жанрі |
| App store links | Google Play і Steam — коли з'являться | |
| Community | Comments | Відгуки гравців під сторінкою |
| Visibility & access | Public | |
| Cover image | `__art/promo/itch/en/cover.png` (630×500; з українською назвою — `uk/`) | |
| Gameplay video or trailer | https://youtu.be/NJkfgAt0YZ8 — англійський трейлер | |
| Screenshots | `__art/promo/common/screenshots_captioned/en/phone/1_eyes.png` … `7_chaikas.png`, у цьому порядку | |

Обкладинки робить `python -E -P tools/store/key_art.py --only itch` з гілки `screenshot`
([Ключовий арт](../key-art.md)).

### Generative AI disclosure

Позначено **Code** і **Graphics** — itch.io показує це як «AI Assisted». Моделі будівель і воїнів згенеровано в Tripo,
ключовий арт і обкладинки — теж генерація. **Sound** — ні: звук і музику синтезує код самої гри.

З такою позначкою гра не видна гравцям з фільтром «No AI». Зняти її не можна: за приховування itch.io знімає
сторінки зі списків і пошуку.

### Опис

Тексти взято з сайту; нові тут лише рядки про стан гри, вимоги й зворотний зв'язок. Англійська частина перша, бо
більшість відвідувачів itch.io — не з України. У редакторі назви особливостей — жирним, заголовок «Українською» —
стилем Header 2. Тире — коротке «–», як на сайті.

```text
Ukraine, 1648. Cossacks and peasants rise against the Crown, and you are a Sotnyk the Hetman has trusted with his people. Build your town, raise an army and free your homeland.

“A state is not built with sabres”
Everyone has a job: felling timber, grinding flour, brewing mead. And when life turns hard, they down tools and riot.

“We are attacked!”
Don’t wait for the squad to sort it out: take over any warrior and lead him yourself.

“No king – but the szlachta are still here”
Ten missions based on the real events of 1648, each opening with a letter from the Hetman.

“Without blood”
A kobzar takes an enemy building by word – without a single shot.

“No fortress will ask a Cossack where his chaika is bound”
Chaikas fire broadsides from the river and land Cossacks right under the walls.

“Good luck, Pan Sotnyk!”
Free play against rival towns – or with friends over Wi-Fi, phones and PCs in one game.

“Our children will learn to read”
In Ukrainian and English.

No ads. Plays offline.

The game is in development: this is an early Windows build, and the Android version is on its way to Google Play. Bugs and ideas – in the comments below or at shpakstudio.ua@gmail.com.

Requirements: Windows 10 or 11 (64-bit), a graphics card with Vulkan or DirectX 12. If Windows warns about an unknown publisher, choose “More info” → “Run anyway”: the game is not signed with a certificate.

One Cossack, one laptop and the whole of 1648.

Українською

Україна, 1648 рік. Козаки й селяни повстають проти Корони, а ти – сотник, якому гетьман довірив людей. Збудуй своє місто, збери військо й звільни рідний край.

«Шаблями держави не збудуєш»
Кожен житель при ділі: рубає ліс, меле борошно, варить мед. А як людям зле – кидають роботу й бунтують.

«На нас напали!»
Не чекай, поки загін розбереться: візьми будь-якого воїна на себе й веди його сам.

«Короля нема, а шляхта є»
Десять місій за справжніми подіями 1648 року, і перед кожною – лист гетьмана.

«Без крові»
Кобзар бере ворожу будівлю словом – без жодного пострілу.

«Жодна фортеця не спитає козака, куди пливе його чайка»
Чайки бʼють бортовим залпом з річки й висаджують козаків під самі мури.

«Хай щастить, пане сотнику!»
Вільна гра проти міст-суперників – або з друзями по Wi-Fi, телефони й ПК в одній грі.

«Наші діти вчитимуться читати»
Гра українською й англійською.

Без реклами. Без інтернету.

Гра в розробці: це рання збірка для Windows, а версія для Android готується до Google Play. Помилки й ідеї – у коментарях нижче або на shpakstudio.ua@gmail.com.

Вимоги: Windows 10 або 11 (64-біт), відеокарта з Vulkan або DirectX 12. Якщо Windows попередить про невідомого видавця, гру можна запустити з того самого вікна: вона не підписана сертифікатом.

Один козак, один ноутбук і цілий 1648 рік.
```

### Метадані

| Поле | Значення |
|---|---|
| Made with | Godot |
| Average session | A few minutes |
| Inputs | Keyboard, Mouse |
| Languages | English, Ukrainian |
| Multiplayer | Local multiplayer (гра в одній мережі Wi-Fi) |
| Player count | 1–4 |
| Links | сайт гри, YouTube-канал |

## 2. Нова версія

Збірку заливає butler — утиліта itch.io: вона порівнює теку з попередньою версією й надсилає лише зміни, а застосунок
itch у гравців сам докачує оновлення.

**Один раз на новому ПК** — поставити butler:

1. Завантажити архів для Windows з https://itchio.itch.io/butler і розпакувати, наприклад, у `C:\butler`.
2. Додати `C:\butler` у змінну `Path` і відкрити новий термінал; `butler version` друкує версію.
3. `butler login` — відкриває браузер; ключ після входу лежить у профілі користувача Windows, а не в репозиторії.

**Кожна версія:**

1. Підняти версію й зібрати Windows-збірку — [Як випустити нову версію](../README.md#як-випустити-нову-версію).
2. Перевірити, що піде на itch.io, нічого не заливаючи (`--userversion` — нова версія з `project.godot`):

   ```powershell
   butler push build/windows shpakstudio/kingdom-of-cossacks:windows --userversion 0.2 --dry-run
   ```

3. Залити — та сама команда без `--dry-run`. Заливається тека `build/windows`, а не ZIP. Обробка триває до пів
   години; у Edit game → Uploads біля файлу з'являється «Version 0.2».
4. Скачати гру зі сторінки, розпакувати й запустити, як гравець.
5. Якщо змінилися вимоги чи стан гри — оновити опис (вище і на сторінці).
6. Написати пост у девлог (розділ 3).

## 3. Девлог

Девлог — пости на сторінці гри: https://shpakstudio.itch.io/kingdom-of-cossacks/devlog. Вони потрапляють у стрічку
тих, хто стежить за грою чи студією, тож кожна нова збірка — з постом.

**Про що писати:**

- **Нова збірка** — що нового, що ще сире, що далі. Зразок — [перший пост](devlog/01_first_build.md).
- **Між збірками** — про саму розробку: історична деталь і як вона стала механікою, як працює «Контроль», як
  генеруються моделі, цифри після релізу в магазинах. Такі пости приводять людей, які ще не грали.

**Як писати.** Як у першому пості: на початку — рядок з гри в лапках, далі коротко й по ділу, звертання на «ти»,
наприкінці — «Good luck, Pan Sotnyk!» / «Хай щастить, пане сотнику!». Спершу англійська, нижче — «Українською».
300–600 слів, одна-дві картинки чи GIF. Особисті дані гравців (пошта, Google-акаунт) — лише листом, не в коментарях.

**Як опублікувати:**

1. Написати пост файлом `devlog/<номер>_<коротка_назва>.md`: зверху — таблиця полів поста, нижче риски — сам текст.
   Так текст лишається в репозиторії, і з нього ж беруться дописи для YouTube і Telegram.
2. Dashboard → гра → вкладка **Devlog** → **Create devlog post**.
3. Поля:
   - **Title** — англійською: для збірки «Version 0.2 – <головне в ній>», для решти — сама тема.
   - **Type** — Release для збірки, яка вперше виходить до гравців; для інших — тип, що найближчий до теми, зі
     списку itch.io.
   - **Thumbnail** — обкладинка `__art/promo/itch/en/cover.png` або кадр з гри.
   - **Tags** — п'ять, як у першому пості: `godot`, `city-builder`, `strategy`, `historical` і тег про сам пост
     (`release`, `update`…).
4. Текст скопіювати з перегляду Markdown у VS Code (Ctrl+Shift+V): тоді жирний шрифт, заголовки й списки
   переносяться в редактор itch. Картинки вставити в редакторі на місця з коментарів `<!-- картинка: … -->`.
5. Опублікувати, відкрити пост як гравець і перевірити картинки й посилання.
6. Коротко переказати пост дописом на YouTube ([Дописи](../youtube.md#дописи)) з посиланням на нього і додати рядок у
   таблицю нижче.

| № | Файл | Назва на itch.io |
|---|---|---|
| 1 | [01_first_build.md](devlog/01_first_build.md) | Version 0.1 – the first public build |
| 2 | [02_version_0_2.md](devlog/02_version_0_2.md) | Version 0.2 – no more freezing on Windows (ще не опубліковано) |
