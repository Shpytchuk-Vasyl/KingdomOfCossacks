@tool
extends EditorScenePostImport
## Після імпорту кожної моделі (.glb / .gltf): усім матеріалам — анізотропний фільтр із mipmaps.
## Без нього текстури під гострим кутом (камера стратегії дивиться на будівлі й людей згори-збоку) розмиваються.
## Підключено в [importer_defaults] project.godot і в import_script/path кожної моделі
## (будівлі Tripo з PBR — через pbr_post_import.gd, що розширює цей).
## GDScript, а не C#: імпорт іде й тоді, коли збірка C# ще не готова (свіжа копія, --import).


func _post_import(scene: Node) -> Object:
	for material in materials(scene):
		material.texture_filter = BaseMaterial3D.TEXTURE_FILTER_LINEAR_WITH_MIPMAPS_ANISOTROPIC
	return scene


## Усі матеріали сіток моделі.
func materials(scene: Node) -> Array[BaseMaterial3D]:
	var result: Array[BaseMaterial3D] = []
	for node in scene.find_children("*", "MeshInstance3D", true, false):
		var instance := node as MeshInstance3D
		if instance.mesh == null:
			continue
		for surface in instance.mesh.get_surface_count():
			var material := instance.mesh.surface_get_material(surface) as BaseMaterial3D
			if material != null:
				result.append(material)
	return result
