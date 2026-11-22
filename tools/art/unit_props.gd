extends SceneTree
## Пози зброї й речей воїнів по станах: бібліотека анімацій scenes/units/props/<тип>.tres для вузлів
## Props (AnimationPlayer) і PropsTree (AnimationTree) у сцені воїна.
##
## Кліпи Tripo робились без зброї: кисть у стійці, ході й пострілі повернута як заманеться, тож жорстко
## прикріплений мушкет чи пальник десь та дивиться вбік. Тут для кожного стану й кожного ключа (кадру кліпу)
## рахується, як повернути зброю в кисті, щоб у просторі воїна вона лягла як треба: мушкет у стійці й ході —
## прямо вгору біля правої ноги, у пострілі — дулом уперед на ціль; пальник у стійці й ході — вогнем угору,
## у пострілі — вогнем до запалу гармати. Позиція й так іде за кистю (BoneAttachment3D), ключі — лише
## положення, поворот і масштаб зброї в кисті. Плюс прості доріжки (видимість кобзи, віддача гармати, дим).
##
## Граф PropsTree той самий, що й у моделі (state still / moving / die [/ act], action ← attack), тож UnitView
## веде обидва дерева разом, а довжина attack дорівнює довжині кліпу дії моделі (одна швидкість; стежить ModelsTest).
## Бібліотеку можна правити й у редакторі (вузол Props → Animation), але наступний запуск перезапише її.
##
## Запуск (без вікна), після зміни кліпів, зброї чи налаштувань нижче:
##   godot --headless --path . --script res://tools/art/unit_props.gd [-- cossack royal ...]
## Друкує ще й розрахункові точки (запал гармати, куди лягає кобза) — щоб звірити розташування в сценах.

const OUT_DIR := "res://scenes/units/props/"

## Мушкет: приклад біля (−0,5; 0,1), дуло біля (0,5; 0,85) — див. handoff, «зброя».
const MUSKET := {"node": "Model/RightHand/Musket", "butt": Vector3(-0.5, 0.1, 0), "tip": Vector3(0.5, 0.85, 0)}
## Пальник: держак біля (−0,5; 0,05), гніт у вилці біля (0,45; 0,9).
const LINSTOCK := {"node": "Model/RightHand/Linstock", "butt": Vector3(-0.5, 0.05, 0), "tip": Vector3(0.45, 0.9, 0)}

## Напрямки — у просторі воїна: +Z — уперед (на ціль), +Y — угору, +X — ліворуч від воїна.
## grip — у якому місці зброї (частка від приклада до дула) кисть; up — куди дивиться «верх» профілю зброї.
const UNITS := {
	"cossack": {
		"weapon": MUSKET,
		"still": {"dir": Vector3(0.0, 1, 0.12), "up": Vector3(0, 0, -1), "grip": 0.42},
		"moving": {"dir": Vector3(0.0, 1, 0.3), "up": Vector3(0, 0, -1), "grip": 0.42},
		"attack": {"dir": Vector3(0.04, -0.06, 1), "up": Vector3.UP, "grip": 0.28},
	},
	"royal": {
		"weapon": MUSKET,
		"still": {"dir": Vector3(0.0, 1, 0.12), "up": Vector3(0, 0, -1), "grip": 0.42},
		"moving": {"dir": Vector3(0.0, 1, 0.3), "up": Vector3(0, 0, -1), "grip": 0.42},
		"attack": {"dir": Vector3(0.04, -0.06, 1), "up": Vector3.UP, "grip": 0.25},
	},
	"gunner": {
		"weapon": LINSTOCK,
		"still": {"dir": Vector3(0.0, 1, 0.1), "up": Vector3(0, 0, -1), "grip": 0.38},
		"moving": {"dir": Vector3(0.0, 1, 0.3), "up": Vector3(0, 0, -1), "grip": 0.38},
		# Кліп дії грає задом наперед (attack у графі — play_mode backward): спершу гніт до запалу —
		# постріл, — потім пальник відводиться вгору. vent — запал гармати в просторі воїна (гармата в сцені стоїть так, щоб запал був тут).
		"attack": {"vent": Vector3(-0.12, 0.9, 1.24), "lift": Vector3(0.0, 0.8, 0.6), "lift_from": 0.2, "lift_to": 0.55,
			"up": Vector3.UP, "grip": 0.36},
		"extra": "cannon",
	},
	"royal_gunner": {
		"weapon": LINSTOCK,
		"still": {"dir": Vector3(0.0, 1, 0.1), "up": Vector3(0, 0, -1), "grip": 0.38},
		"moving": {"dir": Vector3(0.0, 1, 0.3), "up": Vector3(0, 0, -1), "grip": 0.38},
		"attack": {"vent": Vector3(-0.18, 0.9, 1.28), "lift": Vector3(0.0, 0.8, 0.6), "lift_from": 0.2, "lift_to": 0.55,
			"up": Vector3.UP, "grip": 0.36},
		"extra": "cannon",
	},
	"kobzar": {
		"extra": "kobza",
	},
}

## Вузол графа моделі з кліпом кожного стану.
const NODES := {"still": "idle", "moving": "walk", "die": "fall", "act": "sing", "attack": "attack"}

const IDLE_STEP := 0.2
const STEP := 1.0 / 15.0


## Перший кадр: дерево сцени вже живе (глобальні перетворення рахуються лише в ньому).
func _process(_delta: float) -> bool:
	var only := OS.get_cmdline_user_args()
	DirAccess.make_dir_recursive_absolute(ProjectSettings.globalize_path(OUT_DIR))
	for type in UNITS:
		if only.is_empty() or type in only:
			build(type, UNITS[type])
	quit()
	return true


func build(type: String, config: Dictionary) -> void:
	var view: Node3D = load("res://scenes/units/%s.tscn" % type).instantiate()
	view.set_script(null)
	get_root().add_child(view)
	var model := view.get_node("Model") as Node3D
	var tree := model.get_node("AnimationTree") as AnimationTree
	tree.active = false
	var player := tree.get_node(tree.anim_player) as AnimationPlayer
	var graph := tree.tree_root as AnimationNodeBlendTree
	# Стани — входи переходу state (still, moving, die, у кобзаря ще act) і дія attack, якщо є.
	var transition := graph.get_node("state") as AnimationNodeTransition
	var states: Array[String] = []
	for i in transition.input_count:
		states.append(transition.get_input_name(i))
	if graph.has_node("attack"):
		states.append("attack")
	var clips := {}
	for state in states:
		var node := graph.get_node(NODES[state]) as AnimationNodeAnimation
		clips[state] = {"clip": String(node.animation), "backward": node.play_mode == AnimationNodeAnimation.PLAY_MODE_BACKWARD}

	# Зброя — два вузли: <зброя> у стійці, ході й падінні та <зброя>Aim у дії; між ними перемикається
	# видимість. Плавний перехід повороту з «угору» в «уперед» у кисті, що сама крутиться, проходив би
	# крізь дивні пози (мушкет дулом у землю), тож кожен вузол має лише свої пози, а інший у цей час схований.
	var solved := {}
	if config.has("weapon"):
		for state in states:
			var length := player.get_animation(clips[state]["clip"]).length
			solved[state] = solve(view, player, config, state, clips[state]["clip"], clips[state]["backward"], length)

	var library := AnimationLibrary.new()
	for state in states:
		var clip: String = clips[state]["clip"]
		var length := player.get_animation(clip).length
		var anim := Animation.new()
		anim.length = length if state != "die" else 0.1
		anim.loop_mode = Animation.LOOP_LINEAR if state in ["still", "moving", "act"] else Animation.LOOP_NONE
		if config.has("weapon"):
			var base: String = config["weapon"]["node"]
			var aiming: bool = state == "attack"
			weapon_tracks(anim, base, solved["still"].slice(0, 1) if aiming else solved[state])
			weapon_tracks(anim, base + "Aim", solved["attack"] if aiming else solved["attack"].slice(0, 1))
			visible_track(anim, base, not aiming)
			visible_track(anim, base + "Aim", aiming)
		match config.get("extra", ""):
			"cannon":
				cannon_tracks(anim, state)
			"kobza":
				kobza_tracks(anim, state)
		library.add_animation(state, anim)
		print("%s %s: кліп %s %.2f с, доріжок %d" % [type, state, clip, length, anim.get_track_count()])

	var path := OUT_DIR + type + ".tres"
	var error := ResourceSaver.save(library, path)
	print("%s → %s (%s)" % [type, path, error_string(error)])
	if config.get("extra", "") == "kobza":
		kobza_report(view, player, clips)
	view.free()


## Ключі зброї в кисті ([час, перетворення в кисті]): положення, поворот і масштаб.
func weapon_tracks(anim: Animation, path: String, keys: Array) -> void:
	var pos := anim.add_track(Animation.TYPE_POSITION_3D)
	var rot := anim.add_track(Animation.TYPE_ROTATION_3D)
	var scl := anim.add_track(Animation.TYPE_SCALE_3D)
	for track in [pos, rot, scl]:
		anim.track_set_path(track, path)
	for key in keys:
		var t: float = key[0]
		var local: Transform3D = key[1]
		anim.position_track_insert_key(pos, t, local.origin)
		anim.rotation_track_insert_key(rot, t, local.basis.get_rotation_quaternion())
		anim.scale_track_insert_key(scl, t, local.basis.get_scale())


func visible_track(anim: Animation, path: String, shown: bool) -> void:
	var track := anim.add_track(Animation.TYPE_VALUE)
	anim.track_set_path(track, path + ":visible")
	anim.value_track_set_update_mode(track, Animation.UPDATE_DISCRETE)
	anim.track_insert_key(track, 0, shown)


## Пози зброї в кисті для кожного ключа стану: поза кліпу показує, де кисть, а зброю повертаємо так,
## щоб у просторі воїна вона лягла як сказано в UNITS.
func solve(view: Node3D, player: AnimationPlayer, config: Dictionary, state: String,
		clip: String, backward: bool, length: float) -> Array:
	var weapon: Dictionary = config["weapon"]
	var spec: Dictionary = config["still" if state == "die" else state]
	var node := view.get_node(weapon["node"]) as Node3D
	var attachment := node.get_parent() as BoneAttachment3D
	var skeleton := attachment.get_node(attachment.external_skeleton) as Skeleton3D
	var bone := skeleton.find_bone(attachment.bone_name)
	var to_view := view.global_transform.affine_inverse()

	var butt: Vector3 = weapon["butt"]
	var tip: Vector3 = weapon["tip"]
	var axis := (tip - butt).normalized()
	var side := Vector3(0, 0, 1)
	var local_frame := Basis(axis, side.cross(axis), side)
	var grip: Vector3 = butt.lerp(tip, spec["grip"])

	var times: Array[float] = []
	if state == "die":
		times = [0.0]
	else:
		var step := IDLE_STEP if length > 4.0 else STEP
		var t := 0.0
		while t < length - 0.001:
			times.append(t)
			t += step
		times.append(length)

	var keys := []
	player.play(clip)
	for t in times:
		player.seek(length - t if backward else t, true)
		var hand := to_view * skeleton.global_transform * skeleton.get_bone_global_pose(bone)
		# Шкала зброї в просторі воїна — як у сцені (вузол лишається таким, як його виставили).
		var size := (hand.basis * node.transform.basis).get_scale().x
		var palm := hand.origin + hand.basis.y.normalized() * 0.06
		var dir := direction(spec, palm, t)
		var up: Vector3 = spec["up"]
		up = (up - dir * up.dot(dir)).normalized()
		var view_frame := Basis(dir, up, dir.cross(up))
		var basis := (view_frame * local_frame.inverse()).scaled(Vector3.ONE * size)
		var desired := Transform3D(basis, palm - basis * grip)
		if spec.has("vent"):
			# Поки гніт біля запалу, пальник ковзає в кисті так, щоб гніт був точно на запалі.
			var touch := 1.0 - smoothstep(spec["lift_from"], spec["lift_to"], t)
			desired.origin = desired.origin.lerp(spec["vent"] - basis * tip, touch)
		keys.append([t, hand.affine_inverse() * desired])
		if t == times[0] and spec.has("vent"):
			print("  %s: гніт у першому кадрі дії — (%.2f; %.2f; %.2f) у просторі воїна" % [view.scene_file_path, (desired * tip).x, (desired * tip).y, (desired * tip).z])
	return keys


## Куди дивиться зброя: сталий напрямок, або (пальник у дії) спершу — гнотом точно до запалу, потім — угору.
func direction(spec: Dictionary, palm: Vector3, t: float) -> Vector3:
	if not spec.has("vent"):
		var fixed: Vector3 = spec["dir"]
		return fixed.normalized()
	var vent: Vector3 = spec["vent"]
	var to_vent := (vent - palm).normalized()
	var lift: Vector3 = spec["lift"]
	var k := smoothstep(spec["lift_from"], spec["lift_to"], t)
	return to_vent.slerp(lift.normalized(), k)


## Гармата: віддача (відкочується на 0,1 і повертається) і дим із дула, лише в дії; в інших станах — спокій.
func cannon_tracks(anim: Animation, state: String) -> void:
	var fire := 0.08
	var recoil := anim.add_track(Animation.TYPE_POSITION_3D)
	anim.track_set_path(recoil, "Cannon/Body")
	var smoke := anim.add_track(Animation.TYPE_SCALE_3D)
	anim.track_set_path(smoke, "Cannon/Smoke")
	var flash := anim.add_track(Animation.TYPE_SCALE_3D)
	anim.track_set_path(flash, "Cannon/Flash")
	var fade := anim.add_track(Animation.TYPE_VALUE)
	anim.track_set_path(fade, "Cannon/Smoke/Puff:transparency")
	var fade2 := anim.add_track(Animation.TYPE_VALUE)
	anim.track_set_path(fade2, "Cannon/Smoke/Puff2:transparency")
	var fade3 := anim.add_track(Animation.TYPE_VALUE)
	anim.track_set_path(fade3, "Cannon/Smoke/Puff3:transparency")
	var hidden := Vector3.ONE * 0.001
	if state != "attack":
		anim.position_track_insert_key(recoil, 0, Vector3.ZERO)
		anim.scale_track_insert_key(smoke, 0, hidden)
		anim.scale_track_insert_key(flash, 0, hidden)
		for track in [fade, fade2, fade3]:
			anim.track_insert_key(track, 0, 1.0)
		return
	anim.position_track_insert_key(recoil, 0, Vector3.ZERO)
	anim.position_track_insert_key(recoil, fire, Vector3.ZERO)
	anim.position_track_insert_key(recoil, fire + 0.07, Vector3(0, 0, -0.1))
	anim.position_track_insert_key(recoil, fire + 0.6, Vector3.ZERO)
	anim.scale_track_insert_key(flash, 0, hidden)
	anim.scale_track_insert_key(flash, fire, Vector3.ONE * 0.6)
	anim.scale_track_insert_key(flash, fire + 0.05, Vector3.ONE * 1.2)
	anim.scale_track_insert_key(flash, fire + 0.12, hidden)
	anim.scale_track_insert_key(smoke, 0, hidden)
	anim.scale_track_insert_key(smoke, fire, Vector3.ONE * 0.3)
	anim.scale_track_insert_key(smoke, fire + 0.25, Vector3.ONE * 0.8)
	anim.scale_track_insert_key(smoke, anim.length, Vector3.ONE * 1.2)
	var spread := [0.55, 0.62, 0.7]
	for i in 3:
		var track: int = [fade, fade2, fade3][i]
		anim.track_insert_key(track, 0, 1.0)
		anim.track_insert_key(track, fire, spread[i])
		anim.track_insert_key(track, anim.length * 0.95, 1.0)


## Кобза: на спині (Back/Kobza) — у стійці, ході й падінні; у руках (Chest/Kobza) — лише поки грає (стан act).
func kobza_tracks(anim: Animation, state: String) -> void:
	visible_track(anim, "Model/Back/Kobza", state != "act")
	visible_track(anim, "Model/Chest/Kobza", state == "act")


## Де покласти кобзу (у просторі воїна, у позі стану): центр корпусу, куди гриф, куди дивиться дека.
## Кобза: гриф уздовж +X, корпус у −X (центр ~ −0,3), дека — +Z.
const KOBZA_PLACES := {
	"Model/Back/Kobza": {"state": "still", "center": Vector3(0.04, 0.93, -0.23), "neck": Vector3(0.45, 1, -0.05), "face": Vector3(0, 0, -1), "length": 0.75},
	"Model/Chest/Kobza": {"state": "act", "center": Vector3(-0.06, 0.86, 0.32), "neck": Vector3(0.8, 0.45, -0.05), "face": Vector3(0, 0.2, 1), "length": 0.75},
}


## Положення кобзи в кістці (рядок transform для .tscn): кістка в позі стану, кобза — туди, куди сказано вище.
func kobza_report(view: Node3D, player: AnimationPlayer, clips: Dictionary) -> void:
	var to_view := view.global_transform.affine_inverse()
	for path in KOBZA_PLACES:
		var place: Dictionary = KOBZA_PLACES[path]
		player.play(clips[place["state"]]["clip"])
		player.seek(0.5, true)
		var node := view.get_node(path) as Node3D
		var attachment := node.get_parent() as BoneAttachment3D
		var skeleton := attachment.get_node(attachment.external_skeleton) as Skeleton3D
		var bone_pose := to_view * skeleton.global_transform * skeleton.get_bone_global_pose(skeleton.find_bone(attachment.bone_name))
		var neck: Vector3 = place["neck"]
		neck = neck.normalized()
		var face: Vector3 = place["face"]
		face = (face - neck * face.dot(neck)).normalized()
		var basis := Basis(neck, face.cross(neck), face).scaled(Vector3.ONE * float(place["length"]))
		var center: Vector3 = place["center"]
		var desired := Transform3D(basis, center - basis * Vector3(-0.3, 0, 0))
		var local := bone_pose.affine_inverse() * desired
		var b := local.basis
		print("  %s: transform = Transform3D(%.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f, %.6f)" % [path,
			b.x.x, b.y.x, b.z.x, b.x.y, b.y.y, b.z.y, b.x.z, b.y.z, b.z.z, local.origin.x, local.origin.y, local.origin.z])
