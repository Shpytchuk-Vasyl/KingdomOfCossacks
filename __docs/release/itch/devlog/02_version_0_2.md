# Девлог itch.io: версія 0.2

Публікувати після тестування збірки 0.2: спершу `butler push` ([Нова версія](../README.md#2-нова-версія)), потім пост.

Поля поста:

| Поле | Що ставити |
|---|---|
| Title | `Version 0.2 – no more freezing on Windows` |
| Type | Update |
| Thumbnail | `__art/promo/itch/en/cover.png` |
| Tags | `update`, `windows`, `godot`, `city-builder`, `strategy` |
| Картинки в тексті | `assets/advisor/sotnychykha.png` — після абзацу про новий портрет Ганни. Українська частина — без картинок |

Текст поста — усе нижче риски. Скопіювати з перегляду (Ctrl+Shift+V у VS Code), як і перший пост.

---

> “Building has stalled: everyone is busy.”

Hanna says that when work stops in your town. On some PCs the whole game used to stall – right on the loading screen.
Version 0.2 fixes that, and Hanna herself has a new look.

### No more freezing on “Loading…”

On PCs without Vulkan – older graphics drivers, virtual machines – Windows runs the game on DirectX 12, and there it
could hang on “Loading…” when a mission started, with Windows saying the game was not responding. The game now loads
missions differently on DirectX 12, and the freeze is gone. If 0.1 froze for you, please give 0.2 a try and tell me
how it went.

The Windows build also moved from .NET 8 to .NET 9 – the same version the Android build runs on. There's still nothing
to install: .NET comes inside the game folder.

### A new Hanna

Your wife and advisor has a new portrait: a young sotnyk's wife in a golden brocade ochipok – the cap married women
wore – a blue velvet bodice and coral beads.

<!-- картинка: assets/advisor/sotnychykha.png -->

### Smaller fixes

- **Safer campaign saves.** Progress is written to a new file first and only then replaces the old one, so a crash or
  a power cut in the middle of saving no longer ruins it.
- **Wi-Fi games check versions.** Players with different builds can no longer start a game together that would fall
  apart halfway. The lobby marks such games and shows each side's version.
- **Panels stay put.** The Town book, Army and Trade panels update in place: the list no longer jumps back to the top
  while you scroll, and a button no longer vanishes between press and release.
- **Hanna's timing at ×2 and ×3.** On faster speeds she used to speak up too early, before a problem had really set
  in. Now she waits as long as she does at normal speed.

### What's next

Google Play, then Steam. I'm still looking for Android testers – how to join is in the previous post. Bugs and ideas
go in the comments below; a screenshot of anything strange helps a lot.

Good luck, Pan Sotnyk!

## Українською

> «Будівництво стоїть: усі жителі зайняті.»

Так каже Ганна, коли в місті зупиняється робота. На деяких ПК зупинялася вся гра – просто на екрані завантаження.
Версія 0.2 це виправляє, а сама Ганна отримала новий вигляд.

### Гра більше не зависає на «Завантаження…»

На ПК без Vulkan – зі старими драйверами відеокарти, у віртуальних машинах – Windows запускає гру на DirectX 12, і
там вона могла зависнути на «Завантаження…» на початку місії, а Windows казала, що гра не відповідає. Тепер на
DirectX 12 гра вантажить місії інакше, і зависання немає. Якщо 0.1 у тебе зависала – спробуй 0.2 і напиши, як пішло.

А ще збірка для Windows перейшла з .NET 8 на .NET 9 – ту саму версію, на якій працює збірка для Android. Ставити
нічого не треба, як і раніше: .NET лежить у теці гри.

### Нова Ганна

Твоя дружина й порадниця має новий портрет: молода сотничиха в очіпку із золотої парчі, синій оксамитовій корсетці й
коралях.

### Дрібніші виправлення

- **Збереження кампанії надійніші.** Прогрес спершу пишеться в новий файл і лише тоді заміняє старий, тож збій чи
  вимкнене світло посеред запису більше його не псує.
- **Гра по Wi-Fi звіряє версії.** Гравці з різними збірками більше не почнуть разом гру, яка розвалиться посередині.
  Лобі позначає такі ігри й показує версію кожного.
- **Панелі не стрибають.** Книга міста, Військо й Торгівля оновлюються на місці: список не скидається догори, поки
  гортаєш, а кнопка не зникає між натиском і відпусканням.
- **Ганна на ×2 і ×3.** На прискоренні вона раніше озивалася зарано, ще до того, як біда справді наставала. Тепер
  чекає стільки ж, скільки на звичайній швидкості.

### Що далі

Google Play, потім Steam. Тестерів на Android досі шукаю – як долучитися, написано в попередньому пості. Помилки й
ідеї – у коментарях нижче; знімок екрана з чимось дивним дуже допомагає.

Хай щастить, пане сотнику!
