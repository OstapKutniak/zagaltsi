# The main menu's clearing: a stump, a log and a fire pit around the campfire, seen from the menu camera.
#   blender -b out/Archer_Rigged.blend --python scripts/rebake.py --python scripts/menu_scene.py [-- --export]
#   (env ACTIONS=Archer_Menu_Sit,Archer_Menu_SitBack for rebake)
# Writes out/menu/plate_raw.png (the clearing without characters: the base of the painted foreground),
# out/menu/preview_*.png (with both archers seated) and, with --export, out/menu/SM_RiguliteMenu_Props.fbx.
# The numbers below are shared with Unity (ArcherMenu.cs): Unity (x, y, z) = Blender (-x, z, -y).
import bpy, bmesh, math, os, random, sys
from mathutils import Vector, Matrix, noise
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rs

OUT = r"D:\Temp\Work_Process\Rigulite_Archer\out\menu"
os.makedirs(OUT, exist_ok=True)


def U(x, y, z):                 # Unity point -> Blender
    return Vector((-x, -z, y))


CAM_POS, CAM_AT, CAM_FOV = U(0, 1.30, -5.0), U(0, 0.62, 0), 28.0
FIRE = U(-0.55, 0, 0.05)
LOG_C, LOG_LEN, LOG_R = U(-1.45, 0.075, 0.40), 1.5, 0.10
LOG_ANGLE = math.radians(45)
STUMP_C = U(0.42, 0, 0.12)
P1 = (U(-1.45, 0, 0.40), (0.7071, -0.7071), "Archer_Menu_Sit")
P2F = (-0.95, -0.31)
P2 = (U(0.42 + 0.11 * P2F[0], 0, 0.12 + 0.11 * P2F[1]), P2F, "Archer_Menu_SitBack")
random.seed(7)

sc = bpy.context.scene
arm = bpy.data.objects["Archer_Rig"]
rs.fix_images()
for o in bpy.data.objects:
    if o.type == "MESH" and not o.name.startswith("Archer_"):
        o.hide_render = True
    if o.type == "LIGHT":
        o.hide_render = True


# ------------------------------------------------------------------ materials
def mat(name, build):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    bsdf = nt.nodes["Principled BSDF"]
    bsdf.inputs["Roughness"].default_value = 1.0
    for k in ("Specular IOR Level", "Specular"):
        if k in bsdf.inputs:
            bsdf.inputs[k].default_value = 0.0
    build(nt, bsdf)
    return m


def ramp(nt, src, stops):
    r = nt.nodes.new("ShaderNodeValToRGB")
    el = r.color_ramp.elements
    el[0].position, el[0].color = stops[0][0], (*stops[0][1], 1)
    el[1].position, el[1].color = stops[-1][0], (*stops[-1][1], 1)
    for p, c in stops[1:-1]:
        e = el.new(p)
        e.color = (*c, 1)
    nt.links.new(src, r.inputs["Fac"])
    return r.outputs["Color"]


def noise_tex(nt, scale, detail=4.0, stretch=(1, 1, 1), coord="Object"):
    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = stretch
    nt.links.new(tc.outputs[coord], mp.inputs["Vector"])
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = scale
    n.inputs["Detail"].default_value = detail
    nt.links.new(mp.outputs["Vector"], n.inputs["Vector"])
    return n.outputs["Fac"]


def bark(stretch):
    def build(nt, bsdf):
        c = ramp(nt, noise_tex(nt, 9.0, 6.0, stretch), [(0.32, (0.045, 0.028, 0.02)), (0.5, (0.12, 0.075, 0.045)), (0.68, (0.24, 0.16, 0.10))])
        nt.links.new(c, bsdf.inputs["Base Color"])
    return build


def cut(axis):
    def build(nt, bsdf):
        tc = nt.nodes.new("ShaderNodeTexCoord")
        w = nt.nodes.new("ShaderNodeTexWave")
        w.wave_type = "RINGS"
        w.rings_direction = axis
        w.inputs["Scale"].default_value = 9.0
        w.inputs["Distortion"].default_value = 1.4
        w.inputs["Detail"].default_value = 2.0
        nt.links.new(tc.outputs["Object"], w.inputs["Vector"])
        c = ramp(nt, w.outputs["Fac"], [(0.25, (0.33, 0.21, 0.11)), (0.75, (0.62, 0.44, 0.24))])
        nt.links.new(c, bsdf.inputs["Base Color"])
    return build


def stone(nt, bsdf):
    c = ramp(nt, noise_tex(nt, 14.0, 5.0), [(0.3, (0.10, 0.10, 0.12)), (0.7, (0.30, 0.29, 0.30))])
    nt.links.new(c, bsdf.inputs["Base Color"])


def mixrgb(nt, kind, a, b, fac=None):
    m = nt.nodes.new("ShaderNodeMixRGB")
    m.blend_type = kind
    if fac is None:
        m.inputs["Fac"].default_value = 1.0
    else:
        nt.links.new(fac, m.inputs["Fac"])
    nt.links.new(a, m.inputs["Color1"])
    nt.links.new(b, m.inputs["Color2"])
    return m.outputs["Color"]


def ground(nt, bsdf):
    g = ramp(nt, noise_tex(nt, 2.2, 5.0), [(0.3, (0.035, 0.085, 0.03)), (0.5, (0.07, 0.15, 0.045)), (0.72, (0.13, 0.22, 0.06))])
    fine = ramp(nt, noise_tex(nt, 90.0, 2.0, (1, 0.25, 1)), [(0.35, (0.6, 0.6, 0.6)), (0.7, (1.25, 1.25, 1.25))])
    grass = mixrgb(nt, "MULTIPLY", g, fine)
    # trodden earth around the fire, charred in the middle
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    dist = nt.nodes.new("ShaderNodeVectorMath")
    dist.operation = "DISTANCE"
    dist.inputs[1].default_value = FIRE
    nt.links.new(geo.outputs["Position"], dist.inputs[0])
    wn = nt.nodes.new("ShaderNodeMath")
    wn.operation = "MULTIPLY"
    wn.inputs[1].default_value = 0.5
    nt.links.new(noise_tex(nt, 5.0, 3.0), wn.inputs[0])
    wob = nt.nodes.new("ShaderNodeMath")
    wob.operation = "ADD"
    nt.links.new(dist.outputs["Value"], wob.inputs[0])
    nt.links.new(wn.outputs[0], wob.inputs[1])
    earth = ramp(nt, wob.outputs[0], [(0.55, (0.0, 0.0, 0.0)), (0.75, (0.5, 0.5, 0.5)), (1.0, (1, 1, 1))])
    dirt = ramp(nt, noise_tex(nt, 30.0, 3.0), [(0.3, (0.07, 0.045, 0.03)), (0.7, (0.17, 0.115, 0.07))])
    both = mixrgb(nt, "MIX", dirt, grass, earth)
    char = ramp(nt, dist.outputs["Value"], [(0.10, (0.012, 0.01, 0.01)), (0.30, (1, 1, 1))])
    nt.links.new(mixrgb(nt, "MULTIPLY", both, char), bsdf.inputs["Base Color"])


M_BARK_V, M_BARK_H = mat("M_Menu_BarkV", bark((1, 1, 0.12))), mat("M_Menu_BarkH", bark((0.12, 1, 1)))
M_CUT_Z, M_CUT_X = mat("M_Menu_CutZ", cut("Z")), mat("M_Menu_CutX", cut("X"))
M_STONE, M_GROUND = mat("M_Menu_Stone", stone), mat("M_Menu_Ground", ground)


def obj_from(name, bm, mats, loc, rot_z=0.0, smooth=True):
    me = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    if smooth:
        for p in me.polygons:
            p.use_smooth = True
    o = bpy.data.objects.new(name, me)
    o.location = loc
    o.rotation_euler = (0, 0, rot_z)
    sc.collection.objects.link(o)
    return o


def lathe(bm, rings, seg, axis="Z", wobble=0.0, seed=0.0):
    """rings: [(height, radius or radius_fn(angle))] -> a closed surface of revolution; the two caps get material 1"""
    loops = []
    for h, r in rings:
        loop = []
        for i in range(seg):
            a = 2 * math.pi * i / seg
            rr = r(a) if callable(r) else r
            rr *= 1 + wobble * noise.noise(Vector((math.cos(a) * 1.7 + seed, math.sin(a) * 1.7, h * 6.0)))
            p = (rr * math.cos(a), rr * math.sin(a), h) if axis == "Z" else (h, rr * math.cos(a), rr * math.sin(a))
            loop.append(bm.verts.new(p))
        loops.append(loop)
    for a, b in zip(loops, loops[1:]):
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((a[i], a[j], b[j], b[i]))
    for loop, flip in ((loops[0], True), (loops[-1], False)):
        f = bm.faces.new(list(reversed(loop)) if flip else loop)
        f.material_index = 1
    return loops


def join(bm, part, m=None):
    if m is not None:
        part.transform(m)
    me = bpy.data.meshes.new("t")
    part.to_mesh(me)
    part.free()
    bm.from_mesh(me)
    bpy.data.meshes.remove(me)


# ------------------------------------------------------------------ the props
def make_stump():
    bm = bmesh.new()
    away = math.atan2(-P2F[1], -P2F[0])                          # where the feet of the one sitting are: no root there

    def roots(r, k):
        return lambda a: r * (1 + k * max(0.0, math.cos(2.5 * (a - away) + math.pi)) ** 6)
    lathe(bm, [(0.0, roots(0.245, 0.24)), (0.035, roots(0.232, 0.11)), (0.09, 0.218), (0.15, 0.212), (0.166, 0.209), (0.172, 0.196)],
          32, "Z", 0.05, 3.0)
    return obj_from("Menu_Stump", bm, [M_BARK_V, M_CUT_Z], STUMP_C)


def make_log():
    bm = bmesh.new()
    h = LOG_LEN / 2
    rings = [(-h, LOG_R * 0.86), (-h + 0.015, LOG_R * 0.97)]
    rings += [(-h + 0.05 + (LOG_LEN - 0.1) * i / 9.0, LOG_R * (1.0 + 0.05 * math.sin(i * 1.7))) for i in range(10)]
    rings += [(h - 0.015, LOG_R * 0.97), (h, LOG_R * 0.86)]
    lathe(bm, rings, 22, "X", 0.07, 11.0)
    # a broken-off branch near the far end
    stub = bmesh.new()
    lathe(stub, [(0.0, 0.034), (0.07, 0.029), (0.11, 0.024)], 10, "Z", 0.05, 5.0)
    join(bm, stub, Matrix.Translation((-0.42, 0.0, LOG_R * 0.85)) @ Matrix.Rotation(math.radians(28), 4, "X") @ Matrix.Rotation(math.radians(-20), 4, "Y"))
    return obj_from("Menu_Log", bm, [M_BARK_H, M_CUT_X], LOG_C, LOG_ANGLE)


def make_firepit():
    bm = bmesh.new()
    n = 9
    for i in range(n):
        a = 2 * math.pi * (i + 0.15 * random.uniform(-1, 1)) / n
        s = bmesh.new()
        bmesh.ops.create_icosphere(s, subdivisions=2, radius=1.0)
        sx, sy, sz = random.uniform(0.06, 0.085), random.uniform(0.05, 0.07), random.uniform(0.04, 0.055)
        for v in s.verts:
            v.co *= 1 + 0.16 * noise.noise(v.co * 1.6 + Vector((i * 3.1, 0, 0)))
            v.co = Vector((v.co.x * sx, v.co.y * sy, v.co.z * sz))
        join(bm, s, Matrix.Translation((0.245 * math.cos(a), 0.245 * math.sin(a), sz * 0.55)) @ Matrix.Rotation(a + math.pi / 2 + random.uniform(-0.3, 0.3), 4, "Z"))
    k = len(bm.faces)
    # firewood leaning together
    for i in range(5):
        a = 2 * math.pi * i / 5 + 0.4
        s = bmesh.new()
        lathe(s, [(0.0, 0.024), (0.30, 0.02)], 8, "Z", 0.06, i * 2.0)
        tilt = math.radians(58 + random.uniform(-6, 6))
        join(bm, s, Matrix.Translation((0.15 * math.cos(a), 0.15 * math.sin(a), 0.01)) @ Matrix.Rotation(a + math.pi / 2, 4, "Z") @ Matrix.Rotation(tilt, 4, "X"))
    bm.faces.ensure_lookup_table()
    for i, f in enumerate(bm.faces):
        f.material_index = 0 if i < k else (2 if f.material_index == 1 else 1)
    return obj_from("Menu_Firepit", bm, [M_STONE, M_BARK_V, M_CUT_Z], Vector((FIRE.x, FIRE.y, 0)))


stump, log, pit = make_stump(), make_log(), make_firepit()
bm = bmesh.new()
bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=9.0)
ground_o = obj_from("Menu_Ground", bm, [M_GROUND], Vector((0, -3.0, 0)), 0.0, False)

if "--export" in sys.argv:
    bpy.ops.object.select_all(action="DESELECT")
    for o in (stump, log, pit):
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT, "SM_RiguliteMenu_Props.fbx"), use_selection=True, object_types={"MESH"},
        apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y", bake_anim=False,
        mesh_smooth_type="FACE", use_mesh_modifiers=False, path_mode="STRIP", embed_textures=False)
    print("exported props")

# ------------------------------------------------------------------ light and camera
w = sc.world or bpy.data.worlds.new("w")
sc.world = w
w.use_nodes = True
bg = w.node_tree.nodes["Background"]
bg.inputs["Color"].default_value = (0.012, 0.03, 0.06, 1)
bg.inputs["Strength"].default_value = 1.0
ld = bpy.data.lights.new("fire", "POINT")
ld.energy = float(os.environ.get("FIRE_W", "40"))
ld.color = (1.0, 0.50, 0.17)
ld.shadow_soft_size = 0.10
lo = bpy.data.objects.new("fire", ld)
lo.location = FIRE + Vector((0, 0, 0.30))
sc.collection.objects.link(lo)
fd = bpy.data.lights.new("glow", "POINT")           # the wide pool of light a fire throws around itself
fd.energy = float(os.environ.get("GLOW_W", "260"))
fd.color = (1.0, 0.56, 0.24)
fd.shadow_soft_size = 0.35
fo = bpy.data.objects.new("glow", fd)
fo.location = FIRE + Vector((0, 0, 1.15))
sc.collection.objects.link(fo)
md = bpy.data.lights.new("moon", "SUN")
md.energy = 0.35
md.color = (0.45, 0.62, 1.0)
mo = bpy.data.objects.new("moon", md)
mo.rotation_euler = (math.radians(50), 0, math.radians(200))
sc.collection.objects.link(mo)

cd = bpy.data.cameras.new("MenuCam")
cd.sensor_fit = "VERTICAL"
cd.angle_y = math.radians(CAM_FOV)
cam = bpy.data.objects.new("MenuCam", cd)
cam.location = CAM_POS
cam.rotation_euler = (CAM_AT - CAM_POS).to_track_quat("-Z", "Y").to_euler()
sc.collection.objects.link(cam)
sc.camera = cam
engines = [e.identifier for e in type(sc.render).bl_rna.properties["engine"].enum_items]
sc.render.engine = "BLENDER_EEVEE" if "BLENDER_EEVEE" in engines else "BLENDER_EEVEE_NEXT"
sc.render.resolution_x, sc.render.resolution_y, sc.render.resolution_percentage = 1920, 1080, 100
sc.render.film_transparent = False
sc.view_settings.view_transform = "Standard"
sc.render.image_settings.file_format = "PNG"
try:
    sc.eevee.taa_render_samples = 48
except Exception:
    pass


def shot(name, camera=None):
    sc.camera = camera or cam
    sc.render.filepath = os.path.join(OUT, name)
    bpy.ops.render.render(write_still=True)


# ------------------------------------------------------------------ the two archers
body = [o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("Archer_")]


def seat(a, spec):
    pos, f, action = spec
    a.location = Vector((pos.x, pos.y, 0))
    a.rotation_euler = (0, 0, math.atan2(-f[0], f[1]))
    act = bpy.data.actions[action]
    a.animation_data_create()
    a.animation_data.action = act
    if hasattr(a.animation_data, "action_slot") and len(getattr(act, "slots", [])):
        a.animation_data.action_slot = act.slots[0]


arm2 = arm.copy()
sc.collection.objects.link(arm2)
copies = []
for o in body:
    c = o.copy()
    sc.collection.objects.link(c)
    if c.parent == arm:
        c.parent = arm2
    for m in c.modifiers:
        if m.type == "ARMATURE" and m.object == arm:
            m.object = arm2
    copies.append(c)
everyone = body + copies
for o in everyone:
    o.hide_render = True
sc.frame_set(40)
if os.environ.get("PLATE", "1") == "1":
    shot("plate_raw.png")
for o in everyone:
    o.hide_render = o.name.startswith("Archer_Cuffs")          # the grade 3 outfit
seat(arm, P1)
seat(arm2, P2)
for fr in filter(None, os.environ.get("FRAMES", "40,96").split(",")):
    sc.frame_set(int(fr))
    shot("preview_%s.png" % fr)
# close looks at how each one sits
sc.frame_set(40)
c2 = bpy.data.cameras.new("close")
c2.sensor_fit = "VERTICAL"
c2.angle_y = math.radians(28)
close = bpy.data.objects.new("close", c2)
sc.collection.objects.link(close)
sc.render.resolution_x, sc.render.resolution_y = 800, 800
for tag, a in [x for x in (("p1", arm), ("p2", arm2)) if x[0] in os.environ.get("CLOSE", "p1,p2")]:
    at = a.location + Vector((0, 0, 0.45))
    to_cam = (CAM_POS - at).normalized()
    for view, turn in (("cam", 0), ("side", 80), ("back", 180)):
        d = Matrix.Rotation(math.radians(turn), 3, "Z") @ to_cam
        d = Vector((d.x, d.y, 0.22)).normalized()
        close.location = at + d * 2.9
        close.rotation_euler = (at - close.location).to_track_quat("-Z", "Y").to_euler()
        shot("close_%s_%s.png" % (tag, view), close)
print("MENU DONE")
