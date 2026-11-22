@tool
extends "res://scripts/import/model_post_import.gd"
## Двосторонні моделі (складки сітки, двосторонній матеріал у самому GLB): те саме, що model_post_import.gd, і ще
## матеріали двосторонні.
## Складка — трикутник, що після Retopo Tripo ліг лицем усередину; ззовні рушій його не малює, і в даху
## видно землю. Двосторонній матеріал малює його й ззовні, а нормаль для зворотного боку рушій сам розвертає,
## тож світло правильне. Коли складку можна виправити в самому GLB (вершини трикутника ні з ким
## не спільні) — краще так, а цей скрипт — для решти.
## Ще карта нормалей увімкнена без своєї текстури (рушій бере пласку типову, тож вигляд той самий) і канал
## шорсткості зелений: так ключ шейдера збігається з будівлями Tripo з PBR (pbr_post_import.gd, теж двосторонні),
## і рушій не компілює для однієї моделі окремий шейдер — на телефоні це ~5 МБ
## (__docs/developer-guide/performance.md, «Пам'ять»).
## Підключено в import_script/path таких моделей (Advanced Import → Import Script): barracks_2 (складки),
## kharakternyk (двосторонній у GLB: плащ і капелюх тонкі, з одним боком світилися б наскрізь).


func _post_import(scene: Node) -> Object:
	super._post_import(scene)
	for material in materials(scene):
		material.cull_mode = BaseMaterial3D.CULL_DISABLED
		material.normal_enabled = true
		material.roughness_texture_channel = BaseMaterial3D.TEXTURE_CHANNEL_GREEN
	return scene
