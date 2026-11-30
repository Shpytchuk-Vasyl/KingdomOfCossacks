@tool
extends EditorPlugin
## Підключає до експорту manifest_export.gd. Плагін — на GDScript, а не на C#: редактор вмикає плагіни ще до збірки
## C#, і C#-плагін на свіжому клоні (збірки ще немає) редактор вимкнув би сам — а з ним і рядок маніфесту, мовчки.

var _export: EditorExportPlugin


func _enter_tree() -> void:
	_export = preload("res://addons/android_export/manifest_export.gd").new()
	add_export_plugin(_export)


func _exit_tree() -> void:
	remove_export_plugin(_export)
	_export = null
