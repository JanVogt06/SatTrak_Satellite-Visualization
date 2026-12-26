"""Reduces the satellite models to small coloured shapes that can be drawn by the thousand.

Usage: blender -b --factory-startup -P tools/build-satellite-shapes.py -- \
    unity/Assets/StreamingAssets/models unity/Assets/Project/Data/Satellites/shapes.bytes [preview folder]
"""
import glob
import heapq
import os
import struct
import sys

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

MAGIC = b"SHP1"
DETAILS = (420, 60)
WELDED = 7000
SAMPLES = ((1 / 3, 1 / 3), (0.6, 0.2), (0.2, 0.6), (0.2, 0.2))


def load(path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    depsgraph = bpy.context.evaluated_depsgraph_get()
    vertices, triangles, colours = [], [], []
    offset = 0
    for item in meshes:
        mesh = item.evaluated_get(depsgraph).to_mesh()
        mesh.calc_loop_triangles()
        count = len(mesh.vertices)
        points = np.empty(count * 3, np.float32)
        mesh.vertices.foreach_get("co", points)
        matrix = np.array(item.matrix_world)
        points = points.reshape(-1, 3) @ matrix[:3, :3].T + matrix[:3, 3]
        faces = len(mesh.loop_triangles)
        indices = np.empty(faces * 3, np.int32)
        mesh.loop_triangles.foreach_get("vertices", indices)
        loops = np.empty(faces * 3, np.int32)
        mesh.loop_triangles.foreach_get("loops", loops)
        slots = np.empty(faces, np.int32)
        mesh.loop_triangles.foreach_get("material_index", slots)
        uv = np.zeros((len(mesh.loops), 2), np.float32)
        if mesh.uv_layers.active:
            flat = np.empty(len(mesh.loops) * 2, np.float32)
            mesh.uv_layers.active.data.foreach_get("uv", flat)
            uv = flat.reshape(-1, 2)
        colour = np.full((faces, 3), 0.6, np.float32)
        for slot in np.unique(slots):
            material = item.material_slots[slot].material if slot < len(item.material_slots) else None
            chosen = slots == slot
            colour[chosen] = face_colours(material, uv[loops.reshape(-1, 3)[chosen]])
        vertices.append(points)
        triangles.append(indices.reshape(-1, 3) + offset)
        colours.append(colour)
        offset += count
    vertices = np.concatenate(vertices)
    low, high = vertices.min(0), vertices.max(0)
    vertices = (vertices - (low + high) / 2) / (high - low).max()
    return vertices, np.concatenate(triangles), np.concatenate(colours)


def face_colours(material, uv):
    if material is None or not material.use_nodes:
        return np.array([0.6, 0.6, 0.6])
    shader = next((n for n in material.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if shader is None:
        return np.array([0.6, 0.6, 0.6])
    socket = shader.inputs["Base Color"]
    image = find_image(socket)
    if image is None or image.size[0] == 0:
        return to_srgb(np.array(socket.default_value[:3]))
    width, height = image.size
    pixels = np.empty(width * height * 4, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(height, width, 4)
    total = np.zeros((len(uv), 3))
    for a, b in SAMPLES:
        point = uv[:, 0] * (1 - a - b) + uv[:, 1] * a + uv[:, 2] * b
        x = (np.mod(point[:, 0], 1) * (width - 1)).astype(int)
        y = (np.mod(point[:, 1], 1) * (height - 1)).astype(int)
        total += pixels[y, x, :3]
    return total / len(SAMPLES)


def find_image(socket):
    pending = [link.from_node for link in socket.links]
    while pending:
        node = pending.pop()
        if node.type == "TEX_IMAGE":
            return node.image
        pending += [link.from_node for i in node.inputs for link in i.links]
    return None


def to_srgb(c):
    return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(np.maximum(c, 0), 1 / 2.4) - 0.055)


def weld(vertices, triangles, limit):
    size = 0.002
    while True:
        _, keep, cells = np.unique(np.round(vertices / size).astype(int), axis=0, return_index=True, return_inverse=True)
        faces = cells.reshape(-1)[triangles]
        faces = faces[(faces[:, 0] != faces[:, 1]) & (faces[:, 1] != faces[:, 2]) & (faces[:, 0] != faces[:, 2])]
        _, first = np.unique(np.sort(faces, 1), axis=0, return_index=True)
        if len(first) <= limit:
            return vertices[keep], faces[np.sort(first)]
        size *= 1.25


def is_flat(a, b):
    return np.dot(a, b) > 0.7 * np.linalg.norm(a) * np.linalg.norm(b)


class Simplifier:
    """Quadric edge collapse that also accepts loose sheets and edges shared by many faces."""

    def __init__(self, vertices, triangles):
        self.points = [tuple(p) for p in vertices.astype(float).tolist()]
        self.faces = {i: tuple(t) for i, t in enumerate(triangles.tolist())}
        self.around = [set() for _ in self.points]
        self.quadrics = [[0.0] * 10 for _ in self.points]
        self.version = [0] * len(self.points)
        self.heap = []
        edges = {}
        for i, face in self.faces.items():
            a, b, c = (np.array(self.points[v]) for v in face)
            normal = np.cross(b - a, c - a)
            length = np.linalg.norm(normal)
            for v in face:
                self.around[v].add(i)
            for k in range(3):
                edge = tuple(sorted((face[k], face[(k + 1) % 3])))
                edges.setdefault(edge, []).append(normal)
            if length < 1e-12:
                continue
            self.add_plane(face, normal / length, a, length / 2)
            for v in face:
                self.add_point(v, length * 0.002)
        for (u, v), normals in edges.items():
            if len(normals) == 2 and is_flat(*normals):
                continue
            a, b = np.array(self.points[u]), np.array(self.points[v])
            for normal in normals:
                side = np.cross(b - a, normal)
                length = np.linalg.norm(side)
                if length > 1e-12:
                    self.add_plane((u, v), side / length, a, float(np.dot(b - a, b - a)) * 0.5 / len(normals))
        for u, v in edges:
            self.push(u, v)

    def add_plane(self, corners, normal, point, weight):
        x, y, z = normal.tolist()
        d = -float(np.dot(normal, point))
        plane = [x * x, x * y, x * z, x * d, y * y, y * z, y * d, z * z, z * d, d * d]
        for v in corners:
            q = self.quadrics[v]
            for k in range(10):
                q[k] += plane[k] * weight

    def add_point(self, v, weight):
        x, y, z = self.points[v]
        q = self.quadrics[v]
        for k, value in ((0, 1), (4, 1), (7, 1), (3, -x), (6, -y), (8, -z), (9, x * x + y * y + z * z)):
            q[k] += value * weight

    def push(self, u, v):
        q = [a + b for a, b in zip(self.quadrics[u], self.quadrics[v])]
        a, b, c, d, e, f, g, h, i, j = q
        det = a * (e * h - f * f) - b * (b * h - f * c) + c * (b * f - e * c)
        scale = (a + e + h) ** 3
        if abs(det) > 1e-9 * scale and scale > 0:
            x = -(d * (e * h - f * f) - b * (g * h - f * i) + c * (g * f - e * i)) / det
            y = -(a * (g * h - i * f) - d * (b * h - f * c) + c * (b * i - g * c)) / det
            z = -(a * (e * i - g * f) - b * (b * i - g * c) + d * (b * f - e * c)) / det
        else:
            x, y, z = ((p + r) / 2 for p, r in zip(self.points[u], self.points[v]))
        cost = (a * x * x + e * y * y + h * z * z + j
                + 2 * (b * x * y + c * x * z + f * y * z + d * x + g * y + i * z))
        heapq.heappush(self.heap, (cost, self.version[u], self.version[v], u, v, (x, y, z), q))

    def reduce(self, target):
        while len(self.faces) > target and self.heap:
            _, first, second, u, v, point, q = heapq.heappop(self.heap)
            if self.version[u] != first or self.version[v] != second:
                continue
            self.points[u], self.quadrics[u] = point, q
            self.version[u] += 1
            self.version[v] = -1
            for i in list(self.around[v]):
                face = tuple(u if w == v else w for w in self.faces[i])
                self.faces[i] = face
                self.around[u].add(i)
            self.around[v] = set()
            seen = set()
            for i in list(self.around[u]):
                face = self.faces[i]
                key = tuple(sorted(face))
                if len(set(face)) < 3 or key in seen:
                    for w in set(face):
                        self.around[w].discard(i)
                    del self.faces[i]
                seen.add(key)
            for w in {w for i in self.around[u] for w in self.faces[i]} - {u}:
                self.push(u, w)
        points = np.array(self.points)
        return points[np.array(list(self.faces.values()))]


def paint(corners, tree, colours):
    result = np.empty((len(corners), 3))
    for i, (a, b, c) in enumerate(corners):
        total = np.zeros(3)
        outward = np.cross(b - a, c - a)
        outward *= 0.02 / max(np.linalg.norm(outward), 1e-12)
        for s, t in SAMPLES:
            _, _, face, _ = tree.find_nearest(Vector(a * (1 - s - t) + b * s + c * t + outward))
            total += colours[face]
        result[i] = total / len(SAMPLES)
    return result


def preview(shapes, path):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    columns = 7
    for i, (_, corners, colours) in enumerate(shapes):
        mesh = bpy.data.meshes.new("p")
        points = corners.reshape(-1, 3)
        mesh.from_pydata(points.tolist(), [], np.arange(len(points)).reshape(-1, 3).tolist())
        layer = mesh.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        for loop, colour in zip(layer.data, np.repeat(colours, 3, 0)):
            loop.color_srgb = (*colour, 1)
        item = bpy.data.objects.new("p", mesh)
        item.location = ((i % columns) * 1.15, 0, -(i // columns) * 1.15)
        item.rotation_euler = (0.5, 0.0, 0.6)
        scene.collection.objects.link(item)
    rows = (len(shapes) + columns - 1) // columns
    camera = bpy.data.cameras.new("c")
    camera.type = "ORTHO"
    camera.ortho_scale = columns * 1.15
    view = bpy.data.objects.new("c", camera)
    view.location = ((columns - 1) * 1.15 / 2, -10, -(rows - 1) * 1.15 / 2)
    view.rotation_euler = (np.pi / 2, 0, 0)
    scene.collection.objects.link(view)
    scene.camera = view
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.color_type = "VERTEX"
    scene.display.shading.light = "STUDIO"
    scene.render.resolution_x = 1540
    scene.render.resolution_y = 220 * rows
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    folder, target = sys.argv[sys.argv.index("--") + 1:][:2]
    previews = sys.argv[sys.argv.index("--") + 3:]
    details = [[] for _ in DETAILS]
    for path in sorted(glob.glob(os.path.join(folder, "*.glb"))):
        name = os.path.splitext(os.path.basename(path))[0]
        vertices, triangles, colours = load(path)
        tree = BVHTree.FromPolygons(vertices.tolist(), triangles.tolist())
        simplifier = Simplifier(*weld(vertices, triangles, WELDED))
        for level, count in enumerate(DETAILS):
            corners = simplifier.reduce(count)
            details[level].append((name, corners, paint(corners, tree, colours)))
        print("SHAPE", name, len(triangles), [len(d[-1][1]) for d in details], flush=True)

    os.makedirs(os.path.dirname(target), exist_ok=True)
    with open(target, "wb") as out:
        out.write(MAGIC + struct.pack("<ii", len(details[0]), len(DETAILS)))
        for shapes in zip(*details):
            name = shapes[0][0].encode()
            out.write(struct.pack("<i", len(name)) + name)
            for _, corners, colours in shapes:
                unity = np.stack((-corners[..., 0], corners[..., 2], -corners[..., 1]), -1)[:, ::-1]
                out.write(struct.pack("<i", len(corners)))
                out.write(np.clip(np.round(unity * 32767 * 0.9), -32767, 32767).astype("<i2").tobytes())
                out.write(np.clip(np.round(colours * 255), 0, 255).astype("u1").tobytes())
    for level, shapes in enumerate(details if previews else []):
        preview(shapes, os.path.join(previews[0], f"shapes{level}.png"))


main()
