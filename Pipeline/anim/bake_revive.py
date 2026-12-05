# Needs the work PC's rig_common.py, pose_lib.py, anims.py next to it (blender_scripts.zip in the exchange folder).
# Output: out/SK_RiguliteArcher_Revive.fbx -> Assets/RiguliteArcher/Models (ArcherReviveSetup wires it).
# blender -b Archer_Rigged.blend --python bake_revive.py -- [render|export] [every] [views]
import bpy, sys, os, importlib, math
from mathutils import Vector
SCRIPTS = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, SCRIPTS)
import rig_common, pose_lib, anims, revive
for m in (rig_common, pose_lib, anims, revive):
    importlib.reload(m)
from pose_lib import init_rest, bake

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
mode = argv[0] if argv else "render"
every = int(argv[1]) if len(argv) > 1 else 3
views = argv[2].split(",") if len(argv) > 2 else ["game", "side", "front"]
ROOT = os.path.dirname(SCRIPTS)
OUT = os.path.join(ROOT, "out")
os.makedirs(OUT, exist_ok=True)

arm = bpy.data.objects["Archer_Rig"]
init_rest(arm)
if "Archer_Revive" in bpy.data.actions:
    bpy.data.actions.remove(bpy.data.actions["Archer_Revive"])
act = bake(arm, "Archer_Revive", revive.revive(), (0, revive.LEN - 1))
arm.animation_data.action = act
sc = bpy.context.scene
sc.render.fps = 30
sc.frame_start, sc.frame_end = 0, revive.LEN - 1
print("BAKED", act.name, tuple(act.frame_range))
for fr in (14, 40, 60):
    sc.frame_set(fr)
    mw = arm.matrix_world
    pb = arm.pose.bones
    print("POSE f%d" % fr, {n: tuple(round(v, 3) for v in (mw @ pb[n].head)) for n in ("Hips", "RightLowerLeg", "RightFoot", "LeftLowerLeg", "LeftFoot", "LeftHand", "RightHand", "Head")})

# the bow is put away while he revives (the game stows the weapon)
for o in bpy.data.objects:
    if o.name == "Arrow" or o.name.startswith("Bow") or o.name == "Archer_Bow" or (o.parent and o.parent.name == "Archer_Bow"):
        o.hide_render = True
        o.hide_viewport = True

if mode == "export":
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "Archer_Revive.blend"), copy=True)
    bpy.ops.object.select_all(action='DESELECT')
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm
    path = os.path.join(OUT, "SK_RiguliteArcher_Revive.fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={'ARMATURE'},
        apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
        use_armature_deform_only=False, add_leaf_bones=False, primary_bone_axis='Y',
        secondary_bone_axis='X', bake_anim=True, bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, path_mode='STRIP', embed_textures=False)
    print("EXPORTED", path)
    sys.exit(0)

# ---------------------------------------------------------------- render a contact sheet
sc.render.engine = 'BLENDER_WORKBENCH'
sh = sc.display.shading
sh.light = 'STUDIO'
sh.color_type = 'TEXTURE'
sh.show_object_outline = True
sc.render.resolution_x = sc.render.resolution_y = int(os.environ.get("RES", "320"))
sc.render.image_settings.file_format = 'PNG'
if sc.world:
    sc.world.color = (0.25, 0.27, 0.3)
ATLAS = r"H:\Claude_Work\from_home\rigulite_archer\Textures\Archer_Atlas_BaseColor_2k.png"
for im in bpy.data.images:
    if im.source == 'FILE':
        im.filepath = ATLAS
        im.reload()
bpy.ops.mesh.primitive_plane_add(size=3, location=(0, 0, 0))
g = bpy.context.active_object
mat = bpy.data.materials.new("ground"); g.data.materials.append(mat)
mat.diffuse_color = (0.45, 0.47, 0.42, 1)
# the fallen friend: a body-sized lump lying in front of him (feet towards him)
bpy.ops.mesh.primitive_uv_sphere_add(radius=1, location=(0.0, -0.62, 0.11))
f = bpy.context.active_object
f.scale = (0.17, 0.33, 0.11)
fm = bpy.data.materials.new("friend"); fm.diffuse_color = (0.5, 0.35, 0.7, 1); f.data.materials.append(fm)
bpy.ops.mesh.primitive_uv_sphere_add(radius=0.2, location=(0.0, -0.95, 0.18))
bpy.context.active_object.data.materials.append(fm)


def cam(name, loc, target, ortho=None, lens=50):
    c = bpy.data.cameras.new(name)
    o = bpy.data.objects.new(name, c)
    sc.collection.objects.link(o)
    o.location = loc
    d = Vector(target) - Vector(loc)
    o.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    if ortho:
        c.type = 'ORTHO'; c.ortho_scale = ortho
    c.lens = lens
    return o


CAMS = {
    "game": cam("game", (1.3, -2.6, 2.6), (0, -0.25, 0.3), lens=50),   # the game's camera, about 50 deg down
    "side": cam("side", (3.0, -0.2, 0.45), (0, -0.2, 0.45), ortho=1.9),  # from his left
    "front": cam("front", (0.9, -3.0, 0.6), (0, -0.2, 0.4), ortho=1.9),
}
rdir = os.path.join(OUT, "render")
os.makedirs(rdir, exist_ok=True)
for fn in os.listdir(rdir):
    os.remove(os.path.join(rdir, fn))
frames = list(range(0, revive.LEN, every))
if revive.PUSH not in frames:
    frames.append(revive.PUSH)
frames.sort()
for v in views:
    sc.camera = CAMS[v]
    for fr in frames:
        sc.frame_set(fr)
        sc.render.filepath = os.path.join(rdir, f"{v}_{fr:03d}.png")
        bpy.ops.render.render(write_still=True)
print("RENDERED", rdir)
