# Android

Як зібрати APK і AAB для Google Play, чим їх підписати, навіщо полегшений рушій, як поставити гру на телефон чи в
емулятор і передати їй прапорці. Що ще потрібно для Google Play — у [стратегії випуску](../release/release-strategy.md).

**Правило:** не ставити гру на телефон і не запускати емулятор, поки про це не попросить користувач. Телефони —
його, і на них лежать його збереження.

## Що потрібно

| Що | Де |
|---|---|
| JDK 17 (Microsoft OpenJDK 17.0.21.21) | `C:\Program Files\Microsoft\jdk-17.0.21.21-hotspot` |
| Android SDK: platform-tools, build-tools 35.0.0 і 36.1.0, platforms android-35 і android-36, NDK 29.0.14206865, emulator | `%LOCALAPPDATA%\Android\Sdk` |
| Шаблони експорту Godot 4.7.2 mono | `%APPDATA%\Godot\export_templates\4.7.2.stable.mono` |
| Полегшений рушій для релізу | `build/godot_template/android_source.zip` у проєкті (не в git; зібрати — [Полегшений рушій](#полегшений-рушій)) |
| Debug-ключ підпису | `%APPDATA%\Godot\keystores\debug.keystore` |
| Ключ завантаження Google Play | `__keys/kingdom_upload.keystore` у проєкті, не в git ([Ключі](#ключі)) |

Шляхи до JDK, SDK і debug-ключа прописано в налаштуваннях редактора (`%APPDATA%\Godot\editor_settings-4.7.tres`:
`export/android/java_sdk_path`, `export/android/android_sdk_path`, `export/android/debug_keystore`). На іншому ПК їх
задають у редакторі: Editor Settings → Export → Android.

## Пресети

Обидва пресети — у `export_presets.cfg` (файл у git; паролів у ньому немає).

| | `Android` | `Android emulator` |
|---|---|---|
| Архітектура | arm64-v8a | x86_64 |
| Gradle-збірка | так, з полегшеним рушієм (`gradle_build/android_source_template`) | ні, звичайний шаблон |
| Рендер | Vulkan, Mobile | OpenGL (ознака `emulator` → `rendering_method.emulator="gl_compatibility"` у `project.godot`) |
| APK за замовчуванням | `build/android/kingdom_of_cossacks.apk` | `build/android/kingdom_of_cossacks_x86_64.apk` |

Спільне: пакет `com.cossacks.kingdom`, назва «Держава Козаків», версія `version/name` / `version/code`, мінімальний
Android 7.0 (`gradle_build/min_sdk="24"`: без нього Gradle бере вищу версію, і Huawei на Android 8.1 збірки не бере),
бібліотеки нестиснуті й не розпаковуються на телефоні (`compress_native_libraries=false`, інакше рушій лежав би на
телефоні двічі).

**Що йде в APK.** Режим експорту — усі ресурси (`all_resources`), бо гра бере багато ресурсів за обчисленими шляхами
(`scenes/units/<тип>.tscn`, моделі з `models.json`, значки за назвою). `include_filter="*.json"` додає дані. Зайве
виключає `exclude_filter`: документи, тести, інструменти, `build/`, сцени й дані для розробки (полігон, вітрина,
галерея, тест-карти) і файли моделей, яких гра не бере. `tests/core/ExportTest.cs` падає, якщо фільтр зачепив потрібний
грі файл або пропустив файл для розробки. Нову модель з виключеної теки — спершу прибрати з фільтра.

**C#.** Шаблон Godot для Android уміє лише .NET 9, тож ціль — `net9.0` (`kingdom_of_cossacks.csproj`), і та сама
для ПК: у мережевій грі ПК і телефон мають ту саму версію .NET, а тести збираються під неї ж. Ціль
`DropStaticNativeLibs` викидає з пакета статичні `.a` (гра вантажить `.so`), у релізі немає `.pdb` (`DebugType=none`
для `ExportRelease`), тож номери рядків у стеку помилок дає лише debug-збірка.

## Шаблон Gradle-збірки

Тека `android/` — згенерована, у `.gitignore`. Її відтворює прапорець `--install-android-build-template` у команді
експорту; `android/.build_version` пам'ятає, з якого шаблону її зроблено. Руками в `android/` нічого не правимо.

**Маніфест.** Маніфести `android/build/src/debug` і `src/release` Godot переписує на кожному експорті з опцій пресету.
Те, чого серед опцій немає, дописує плагін редактора `addons/android_export/` (увімкнено в `project.godot`,
`[editor_plugins]`): `<uses-feature android:name="android.hardware.wifi" android:required="false" />`. Без цього рядка
Google Play з дозволів `ACCESS_WIFI_STATE` і `CHANGE_WIFI_MULTICAST_STATE` вважає Wi-Fi обов'язковим і не показує гру
пристроям без нього (частина ПК з Google Play Games, Chromebook, Android XR). Плагін діє лише з Gradle-збіркою, тобто в
пресеті `Android`. Плагін — на GDScript: редактор вмикає плагіни до збірки C#, і C#-плагін на свіжому клоні вимкнувся б
сам. Перевірити зібраний APK:

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\build-tools\36.1.0\aapt2.exe" dump badging build/android/kingdom_of_cossacks_release.apk | Select-String wifi
```

Має бути `uses-feature-not-required: name='android.hardware.wifi'`, а не `uses-implied-feature`.

## Зібрати

**Реліз** — так гру ставимо на телефони. Підписується тим самим debug-ключем, щоб нова версія ставилась поверх старої
й не губила збереження:

```powershell
$env:GODOT_ANDROID_KEYSTORE_RELEASE_PATH = "$env:APPDATA\Godot\keystores\debug.keystore"
$env:GODOT_ANDROID_KEYSTORE_RELEASE_USER = "androiddebugkey"
$env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD = "android"
& $env:GODOT_BIN --headless --path . --install-android-build-template --export-release "Android" build/android/kingdom_of_cossacks_release.apk
```

**Debug** — для замірів і прапорців з файлу аргументів (реліз їх не читає). Підписується ключем з налаштувань
редактора, рушій — звичайний:

```powershell
& $env:GODOT_BIN --headless --path . --install-android-build-template --export-debug "Android" build/android/kingdom_of_cossacks.apk
& $env:GODOT_BIN --headless --path . --export-debug "Android emulator" build/android/kingdom_of_cossacks_x86_64.apk
```

Після Gradle-експорту Godot чекає демона Gradle і не виходить, хоча APK уже готовий: закрий Godot і виконай
`android\build\gradlew --stop`.

**Google Play** — AAB, підписаний ключем завантаження ([Ключі](#ключі)). Формат задає пресет, а з командного рядка його
не перемкнути, тож на час збірки в пресеті `Android` ставимо `gradle_build/export_format=1` (у редакторі: Project →
Export → Android → Gradle Build → Export Format → Export AAB), а після збірки повертаємо `0`: на телефони через `adb`
ставиться лише APK.

```powershell
$env:GODOT_ANDROID_KEYSTORE_RELEASE_PATH = "$PWD\__keys\kingdom_upload.keystore"
$env:GODOT_ANDROID_KEYSTORE_RELEASE_USER = "upload"
$env:GODOT_ANDROID_KEYSTORE_RELEASE_PASSWORD = [Net.NetworkCredential]::new('', (Read-Host -AsSecureString 'Пароль ключа')).Password
& $env:GODOT_BIN --headless --path . --install-android-build-template --export-release "Android" build/android/kingdom_of_cossacks.aab
& "C:\Program Files\Microsoft\jdk-17.0.21.21-hotspot\bin\keytool.exe" -printcert -jarfile build/android/kingdom_of_cossacks.aab
```

Останній рядок показує, чим підписано AAB: власник має бути `CN=Shpak Studio`, а не `CN=Android Debug`. Пароль
`Read-Host` не потрапляє в історію PowerShell.

## Ключі

| Ключ | Де | Чим підписує |
|---|---|---|
| Debug-ключ Godot | `%APPDATA%\Godot\keystores\debug.keystore`, однаковий у всіх, хто має Godot | APK для телефонів розробника |
| Ключ завантаження | `__keys/kingdom_upload.keystore` у проєкті, псевдонім `upload` | AAB, який заливаємо в Google Play |
| Ключ підпису застосунку | у Google (Play App Signing) | гру, яку гравці ставлять з Google Play |

Google Play перевіряє, що AAB підписано зареєстрованим ключем завантаження, знімає цей підпис і ставить свій. Ключ,
яким підписано перший AAB, і стає ключем завантаження. Загублений ключ завантаження підтримка Google замінює новим, а
ключ підпису застосунку лежить лише в Google, тож його не втратити.

Ключ завантаження створюється один раз, з кореня проєкту. `keytool` двічі питає пароль:

```powershell
& "C:\Program Files\Microsoft\jdk-17.0.21.21-hotspot\bin\keytool.exe" -genkeypair -v -keystore __keys\kingdom_upload.keystore -alias upload -keyalg RSA -keysize 2048 -validity 10000 -dname "CN=Shpak Studio, O=Shpak Studio, C=UA"
```

**Де лежить ключ.** Тека `__keys/` — у проєкті, щоб ключ мав одне відоме місце. У git з неї йде лише порожній
`.gdignore`: Godot теки не бачить, тож у збірку ключ не потрапить, а `.gitignore` не пускає в git ні її вміст, ні
файли `*.keystore` і `*.jks` деінде. Копія ключа й пароль — ще й у менеджері паролів і на окремому носії: `git clean -x`
стирає ігноровані файли разом з ключем.

**Підписи не змішуються.** Android ставить оновлення лише з тим самим підписом. Гра з Google Play (ключ Google) не
стане поверх APK, підписаного debug-ключем, і навпаки: спершу `adb uninstall com.cossacks.kingdom`, а це стирає
збереження.

**Паролі.** Паролі, введені в редакторі (Project → Export), Godot тримає не в `export_presets.cfg`, а в
`.godot/export_credentials.cfg`, а тека `.godot/` не в git. З командного рядка зручніше змінні
`GODOT_ANDROID_KEYSTORE_RELEASE_*`, як вище.

## Полегшений рушій

`tools/godot_template/` — рецепт збірки Godot 4.7.2 з вихідного коду без модулів, яких гра не використовує: рушій у
APK майже вдвічі менший, а відеопам'ять він бере меншими блоками (патч нижче). Його бере лише `--export-release`
пресета `Android`; `--export-debug` бере звичайний рушій з того самого `android_source.zip`.

| Файл | Що це |
|---|---|
| `vma_block_size.patch` | зміна рушія на C++: блоки відеопам'яті по 64 МБ замість 256 |
| `no_wifi_startup.patch` | зміна Java-частини рушія: гра не падає на старті на пристрої без Wi-Fi |
| `kingdom_of_cossacks_profile.py` | прапорці SCons і вимкнені модулі, кожен з причиною; у шапці — команди збирання |
| `kingdom_of_cossacks.gdbuild` | профіль збірки: вимкнені класи |
| `make_source_zip.py` | складає `android_source.zip`: наш release-рушій плюс офіційний debug-AAR |
| `audit_binds.py` | шукає реєстрації методів під `#ifdef` макросів, які наш профіль змінює |
| `check_binds_in_so.py` | перевіряє, що в зібраній `.so` є кожен метод, який шукає GodotSharp |

**Правило C#:** GodotSharp у статичному конструкторі класу шукає всі його методи й падає з
`NativeMethodBindNotFoundException`, якщо бракує хоч одного. Тому можна вимикати лише цілі модулі й класи, а не
перемикачі, що вирізають методи з класів, які лишаються (`disable_physics_*`, `disable_navigation_*`, `disable_xr`,
`disable_3d`, `disable_advanced_gui`). Після кожного перезбирання — `check_binds_in_so.py`.

**Патч блоків відеопам'яті.** Vulkan-рушій Godot бере відеопам'ять у драйвера через VMA (Vulkan Memory Allocator)
блоками: типово 32 → 64 → 128 → 256 МБ на кожен тип пам'яті, і один порожній блок VMA тримає, не віддаючи драйверу.
На телефоні відеопам'ять — це RAM застосунку (`Graphics` у `dumpsys meminfo`), тож щойно текстури й буфери гри
переростали перші блоки (~224 МБ — наприклад, коли відкривається меню будівництва), пам'ять гри стрибала на 256 МБ і
вже не поверталась. `vma_block_size.patch` задає `preferredLargeHeapBlockSize` = 64 МБ у
`RenderingDeviceDriverVulkan::_initialize_allocator`: сходинки — по 64 МБ. Накладати на чистий тег перед SCons:
`git apply <проєкт>/tools/godot_template/vma_block_size.patch` у теці вихідного коду Godot. Debug-APK і збірка для
Windows беруть офіційний рушій, тож там блоки — 256 МБ; як це міряти — [performance.md](performance.md#память).

**Патч старту без Wi-Fi.** З дозволом `CHANGE_WIFI_MULTICAST_STATE` (без нього частина телефонів не пропускає
широкомовних пакетів, і «Мережева гра» не бачить хоста) Godot ще до першого кадру бере `WifiManager` і просить у нього
`MulticastLock` (`GodotNetUtils`). На пристрої без Wi-Fi Android замість `WifiManager` дає `null`, і гра падала б на
старті — а саме такі пристрої відкриває рядок маніфесту з розділу [Маніфест](#шаблон-gradle-збірки).
`no_wifi_startup.patch` додає перевірку на `null`: замка тоді немає, а гра працює.
Патч — у Java, тож `.so` перезбирати не треба: у вихідному коді `git apply <проєкт>/tools/godot_template/no_wifi_startup.patch`,
далі лише `gradlew generateGodotMonoTemplates` (Gradle шукає `scons` у `PATH`, хоч і не запускає його) і
`make_source_zip.py`. Перед `make_source_zip.py` з архіву Gradle прибирають `libs/debug/`, якщо там лишився старий
debug-AAR: debug має бути офіційним. Debug-APK бере офіційний рушій без цього патча, тож на пристрої без Wi-Fi
ставиться лише реліз.

**Пастка:** якщо гра почне брати щось із вимкненого (модуль чи клас), у редакторі й debug-APK усе працюватиме, а в
релізі — ні. Тоді рушій перезбирають за рецептом, так само після оновлення Godot. Повернути звичайний рушій —
прибрати рядок `gradle_build/android_source_template` з пресета.

**Де лежить архів.** Пресет бере його за шляхом проєкту `res://build/godot_template/android_source.zip`, тож на
будь-якому ПК шлях той самий. Тека `build/` не в git (40 МБ двійкового файлу), тож на новому ПК архів треба зібрати за
рецептом і покласти туди (останній аргумент `make_source_zip.py`) — інакше експорт пресета `Android` пише «Custom
Android source template not found». Godot порівнює шлях і MD5 архіву з `android/.build_version`, тож після нового
архіву `--install-android-build-template` перевстановлює `android/build` сам.

## Поставити й запустити

Телефон: «Параметри розробника → Налагодження USB», кабель. Далі:

```powershell
$adb = "$env:LOCALAPPDATA\Android\Sdk\platform-tools\adb.exe"
& $adb devices                                         # серійні номери; з кількома пристроями додавай -s <номер>
& $adb install -r build/android/kingdom_of_cossacks_release.apk
& $adb shell am start -n com.cossacks.kingdom/com.godot.game.GodotAppLauncher
& $adb logcat -s godot:*                               # лог гри
```

`install -r` ставить поверх і зберігає дані гри; `adb uninstall com.cossacks.kingdom` стирає й збереження.

**Знімок екрана і тапи.** У PowerShell 5 не перенаправляй `adb exec-out screencap -p > файл.png`: він перекодує
байти, і PNG ламається. Надійно так:

```powershell
& $adb shell screencap -p /sdcard/shot.png
& $adb pull /sdcard/shot.png build/shot.png
& $adb shell input tap 720 360                         # тап у пікселях екрана телефона
```

## Файл аргументів

Аргументи запуску до гри на Android не доходять, тому debug-збірка читає прапорці з `user://debug_args.txt`
([command-line.md](command-line.md#файл-аргументів-android)). На телефоні це `files/debug_args.txt` у даних
застосунку; покласти туди файл можна лише через `run-as`, а він працює тільки з debug-APK.

```powershell
[IO.File]::WriteAllText("$PWD\build\args.txt", "--perf --perf-quit=60 --scene=res://scenes/game.tscn --testmap=crowded")
& $adb push build/args.txt /data/local/tmp/debug_args.txt
& $adb shell chmod 644 /data/local/tmp/debug_args.txt
& $adb shell run-as com.cossacks.kingdom mkdir -p files
& $adb shell run-as com.cossacks.kingdom cp /data/local/tmp/debug_args.txt files/debug_args.txt
& $adb shell am start -n com.cossacks.kingdom/com.godot.game.GodotAppLauncher
& $adb logcat -s godot:* | Select-String perf
& $adb shell run-as com.cossacks.kingdom rm files/debug_args.txt   # обов'язково прибрати після заміру
```

Файл має бути без BOM: `Out-File -Encoding utf8` у PowerShell 5 дописує BOM, і перший прапорець тоді не впізнається.
`WriteAllText` пише без нього. На старті гра друкує в лог `[аргументи] з user://debug_args.txt: …`.

## Емулятор

AVD `cossacks` — Android 15 (API 35), x86_64. Запуск і встановлення:

```powershell
& "$env:LOCALAPPDATA\Android\Sdk\emulator\emulator.exe" -avd cossacks -gpu host
& $adb install -r build/android/kingdom_of_cossacks_x86_64.apk
```

Емулятор без вікна не показує кадрів Vulkan, тому для нього окремий пресет з OpenGL. Що на ньому можна перевірити, а
що ні, — нижче й у [performance.md](performance.md#чого-не-скаже-емулятор).

## Відомі обмеження

- **Емулятор сам закриває гру** через 30–75 с після запуску (`FORTIFY: pthread_mutex_lock called on a destroyed mutex`:
  хтось викликає `exit()` не з головного потоку), і в меню, і в місті. На телефонах і ПК такого немає. Меню й карту
  України на емуляторі перевіряти можна, місто — лише на телефоні.
- **На емуляторі ліс і трава чорні**: шейдер листя з відтінком через `INSTANCE_CUSTOM` у режимі Compatibility (OpenGL)
  працює не так, як на Vulkan.
- **На Huawei DRA-L21** (Android 8.1) Vulkan застарий, і Godot сам переходить на OpenGL. Дерева там чорні, трава й
  будівлі звичайні; причину не досліджено.
- **Huawei ховає лог застосунку** в logcat — лог гри з нього не прочитати ([network-testing.md](network-testing.md)).
- C# на Android Godot позначає як експериментальний.
