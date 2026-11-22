"""Сцени зброї в кадрі від першої особи: scenes/units/first_person/<тип>.tscn.

Модель зброї ставиться так, щоб її руків'я й кінець лягли в задані точки рамки камери
(камера дивиться в −Z, праворуч +X, угору +Y, метри). Запуск з кореня проєкту:
    python tools/art/first_person_viewmodels.py
Сцени можна правити й у редакторі — тоді цей скрипт їх перезапише, тож правити краще тут."""
import numpy as np

# Зброя Tripo: руків'я біля (−0,5; 0; 0), кінець — біля (0,5; 1; 0), площина XY. Кобза: корпус у −X, гриф у +X.
DIAGONAL = (np.array([-0.5, 0.0, 0.0]), np.array([0.5, 1.0, 0.0]), np.array([0.0, 0.0, 1.0]))
KOBZA = (np.array([-0.3, 0.0, 0.0]), np.array([0.5, 0.0, 0.0]), np.array([0.0, 1.0, 0.0]))

# тип: (glb, модель, руків'я в кадрі, кінець у кадрі, куди дивиться площина моделі в кадрі)
SPECS = {
    'cossack': ('weapon_musket', DIAGONAL, (0.17, -0.19, -0.12), (0.09, -0.11, -0.66), (1, 0, 0)),
    'kharakternyk': ('weapon_pistol', DIAGONAL, (0.13, -0.13, -0.22), (0.10, -0.10, -0.38), (1, 0, 0)),
    'gunner': ('weapon_linstock', DIAGONAL, (0.20, -0.30, -0.22), (0.10, -0.02, -0.62), (1, 0, 0)),
    'cavalry': ('weapon_sabre', DIAGONAL, (0.17, -0.16, -0.24), (0.11, 0.06, -0.46), (1, 0, 0)),
    'kobzar': ('instrument_kobza', KOBZA, (0.10, -0.24, -0.40), (0.26, -0.13, -0.46), (0, 0, 1)),
}


def frame(u, n):
    u = u / np.linalg.norm(u)
    n = n - u * np.dot(n, u)
    n = n / np.linalg.norm(n)
    return np.column_stack([u, n, np.cross(u, n)])


def transform(model, hold, tip, plane):
    h, t, n = model
    hold, tip, plane = np.array(hold, float), np.array(tip, float), np.array(plane, float)
    rotation = frame(tip - hold, plane) @ frame(t - h, n).T
    scale = np.linalg.norm(tip - hold) / np.linalg.norm(t - h)
    basis = rotation * scale
    origin = hold - basis @ h
    # Transform3D у .tscn: стовпці бази (x, y, z), потім початок.
    # Transform3D у .tscn — рядки бази, потім початок.
    b = basis
    flat = [b[0, 0], b[0, 1], b[0, 2], b[1, 0], b[1, 1], b[1, 2], b[2, 0], b[2, 1], b[2, 2], *origin]
    return ', '.join(f'{v:.4f}' for v in flat)


for unit, (glb, model, hold, tip, plane) in SPECS.items():
    text = f'''[gd_scene format=3]

[ext_resource type="PackedScene" path="res://assets/models/generated/{glb}.glb" id="1_weapon"]

[node name="ViewModel" type="Node3D"]

[node name="Weapon" parent="." instance=ExtResource("1_weapon")]
transform = Transform3D({transform(model, hold, tip, plane)})
'''
    path = f'scenes/units/first_person/{unit}.tscn'
    open(path, 'w', encoding='utf-8', newline='\n').write(text)
    print(path)
