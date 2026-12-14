from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(r"D:\jianmo\大作业\SpaceStationVR")
OUT = ROOT / "Assets" / "_Project" / "Integration" / "Textures"
S = 1024
rng = np.random.default_rng(20261214)

y, x = np.mgrid[0:S, 0:S].astype(np.float32)
# Seamless technical fabric: fine twill weave + broad stitched panel seams.
weave = 0.5 + 0.5 * np.sin(x * np.pi * 2.0 / 5.0) * np.sin(y * np.pi * 2.0 / 5.0)
weave += 0.22 * np.sin((x + y) * np.pi * 2.0 / 13.0)
weave /= 1.22
broad = rng.normal(0, 1, (S // 8, S // 8))
broad = np.array(Image.fromarray(((broad - broad.min()) / (broad.max() - broad.min()) * 255).astype(np.uint8)).resize((S, S), Image.Resampling.BICUBIC), dtype=np.float32) / 255.0
tone = 0.73 + 0.08 * weave + 0.07 * (broad - 0.5)

seam = np.zeros((S, S), dtype=np.float32)
stitch = np.zeros((S, S), dtype=np.float32)
for c in (0, S // 2):
    seam[:, max(0, c - 6):c + 6] = 1.0
    seam[max(0, c - 3):c + 3, :] = 1.0
for k in range(0, S, 18):
    stitch[k:k + 8, 8:22] = 1.0
    stitch[k:k + 8, S // 2 + 8:S // 2 + 22] = 1.0
tone *= (1.0 - 0.10 * seam)
tone += 0.035 * stitch

albedo = np.dstack([
    np.clip(tone * 0.76, 0, 1),
    np.clip(tone * 0.72, 0, 1),
    np.clip(tone * 0.66, 0, 1),
]).astype(np.float32)
albedo = np.clip((albedo - .5) * .55 + .5, 0, 1)
Image.fromarray((albedo * 255).astype(np.uint8), "RGB").save(OUT / "S5_SoftFabric_AlbedoVar.png")

height = 0.55 * weave + 0.06 * broad
height -= 0.45 * seam
height += 0.10 * stitch
gy, gx = np.gradient(height)
strength = 1.4
normal = np.dstack([-gx * strength, -gy * strength, np.ones_like(height)])
normal /= np.linalg.norm(normal, axis=2, keepdims=True)
Image.fromarray(((normal * .5 + .5) * 255).astype(np.uint8), "RGB").save(OUT / "S5_SoftFabric_Normal.png")

ao = np.clip(0.84 + 0.10 * weave - 0.18 * seam, 0, 1)
smooth = np.clip(0.17 + 0.06 * broad - 0.05 * seam, 0, 1)
wear = np.clip(0.5 + 0.22 * (broad - .5) + 0.12 * stitch, 0, 1)
mask = np.dstack([np.zeros_like(ao), ao, smooth, wear])
Image.fromarray((mask * 255).astype(np.uint8), "RGBA").save(OUT / "S5_SoftFabric_Mask.png")
print("S5_SoftFabric textures written")
