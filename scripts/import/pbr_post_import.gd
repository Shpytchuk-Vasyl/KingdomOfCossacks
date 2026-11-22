@tool
extends "res://scripts/import/model_post_import.gd"
## Будівлі Tripo з PBR (normal map + metallic/roughness): те саме, що model_post_import.gd, і ще без
## текстури metallic/roughness — метал 0, шорсткість ROUGHNESS. Tripo запікає майже рівну шорсткість
## (~0,95) і шум металу ~0,1: у світлі гри різниці на око немає, а будівля бере дві текстури (колір і
## normal map) замість трьох — легше для телефона. Normal map лишається.
## Канал шорсткості — зелений у всіх (і там, де текстури шорсткості в GLB не було): він входить у ключ шейдера, тож так
## усі будівлі з normal map ділять один шейдер, а не тримають окремий на модель (~5 МБ на телефоні,
## __docs/developer-guide/performance.md, «Пам'ять»).
## Підключено в import_script/path цих моделей (Advanced Import → Import Script); нову PBR-модель — так само.

const ROUGHNESS := 0.95


func _post_import(scene: Node) -> Object:
	super._post_import(scene)
	for material in materials(scene):
		material.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_GREEN
		if material.metallic_texture != null:
			material.metallic_texture = null
			material.roughness_texture = null
			material.metallic = 0.0
			material.roughness = ROUGHNESS
	return scene
