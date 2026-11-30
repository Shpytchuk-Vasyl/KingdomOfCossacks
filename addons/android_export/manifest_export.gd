@tool
extends EditorExportPlugin
## Wi-Fi не обов'язковий. Дозволи ACCESS_WIFI_STATE і CHANGE_WIFI_MULTICAST_STATE (пошук ігор у мережі) Google Play
## читає як вимогу android.hardware.wifi і не пускає гру на пристрої без Wi-Fi: частину ПК з Google Play Games,
## Chromebook, Android XR. Явний uses-feature з required="false" цю вимогу знімає; без Wi-Fi гра працює, а мережева —
## лише якщо пристрій у локальній мережі іншим шляхом. Щоб рушій на таких пристроях не падав на старті, релізний
## шаблон зібрано з tools/godot_template/no_wifi_startup.patch.
## Маніфести android/build/src/debug і src/release Godot переписує на кожному експорті, тому рядок дає плагін, а не
## правка в android/. Діє лише з Gradle-збіркою — пресет «Android».

const WIFI_OPTIONAL := '<uses-feature tools:node="replace" android:name="android.hardware.wifi" android:required="false" />'


func _get_name() -> String:
	return "KingdomOfCossacksManifest"


func _supports_platform(platform: EditorExportPlatform) -> bool:
	return platform is EditorExportPlatformAndroid


func _get_android_manifest_element_contents(_platform: EditorExportPlatform, _debug: bool) -> String:
	return WIFI_OPTIONAL
