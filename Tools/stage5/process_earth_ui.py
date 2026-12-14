from __future__ import annotations

import math
import random
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter
from scipy import ndimage

ROOT = Path(r"D:\jianmo\大作业\SpaceStationVR")
SRC = ROOT / "Docs" / "stage5" / "evidence" / "source_assets"
TEX = ROOT / "Assets" / "_Project" / "Stage5" / "Textures"
TEX.mkdir(parents=True, exist_ok=True)
EVID = ROOT / "Docs" / "stage5" / "evidence"
EVID.mkdir(parents=True, exist_ok=True)

SIZE = (4096, 2048)


def resize_rgb(path: Path, size=SIZE) -> Image.Image:
    im = Image.open(path).convert("RGB")
    return im.resize(size, Image.Resampling.LANCZOS)


def wrap_binary(mask: np.ndarray, func, **kwargs) -> np.ndarray:
    padded = np.pad(mask, ((2, 2), (8, 8)), mode="wrap")
    out = func(padded, **kwargs)
    return out[2:-2, 8:-8]


def build_land_mask(day: np.ndarray) -> np.ndarray:
    rgb = day.astype(np.float32)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    ocean = (b > r * 1.12 + 6.0) & (b > g * 1.05 + 3.0) & (b > 42.0)
    land = ~ocean
    land = wrap_binary(land, ndimage.binary_closing, structure=np.ones((5, 5)), iterations=2)
    land = wrap_binary(land, ndimage.binary_opening, structure=np.ones((2, 2)), iterations=1)
    return land.astype(np.uint8) * 255


def process_earth() -> None:
    print("Earth: resize day/night/cloud to 4096x2048")
    day_im = resize_rgb(SRC / "8k_earth_daymap.jpg")
    night_im = resize_rgb(SRC / "8k_earth_nightmap.jpg")
    cloud_im = resize_rgb(SRC / "8k_earth_clouds.jpg")

    day_im = ImageEnhance.Color(day_im).enhance(1.04)
    day_im = ImageEnhance.Contrast(day_im).enhance(1.02)

    day = np.asarray(day_im, dtype=np.uint8)
    land = build_land_mask(day)
    rgba = np.dstack([day, land])
    Image.fromarray(rgba, "RGBA").save(TEX / "Earth_Day_4K_LandMask.png", optimize=True)

    # Real night-lights are amplified only in the shader; preserve their detail here.
    night = np.asarray(night_im, dtype=np.uint8)
    Image.fromarray(night, "RGB").save(TEX / "Earth_Night_4K.png", optimize=True)

    cloud = np.asarray(cloud_im.convert("L"), dtype=np.uint8)
    # Slight contrast keeps thin cloud filaments without turning the shell opaque.
    cloud = np.clip((cloud.astype(np.float32) - 18.0) * 1.12, 0, 255).astype(np.uint8)
    Image.fromarray(cloud, "L").save(TEX / "Earth_Clouds_4K.png", optimize=True)

    # Evidence contact sheet: real 4K sources versus previous procedural 2K.
    old = Image.open(ROOT / "Assets/_Project/Integration/Materials/Tex_Earth_DeepBlue.png").convert("RGB").resize((1024, 512))
    cur = day_im.resize((1024, 512), Image.Resampling.LANCZOS)
    sheet = Image.new("RGB", (1024, 1080), (6, 10, 16))
    sheet.paste(old, (0, 28))
    sheet.paste(cur, (0, 570))
    d = ImageDraw.Draw(sheet)
    d.text((12, 8), "BEFORE - old 2K procedural Earth", fill=(190, 205, 215))
    d.text((12, 550), "AFTER - 4K downsample of licensed 8K Blue Marble (CC BY 4.0)", fill=(190, 225, 235))
    sheet.save(EVID / "earth_source_compare.png")


def rounded_clipped_panel(size: int, fill, border, inner, cut: int = 10) -> Image.Image:
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((1, 1, size - 2, size - 2), radius=7, fill=fill, outline=border, width=2)
    # technical clipped corners
    for (x, y, sx, sy) in ((0, 0, 1, 1), (size - 1, 0, -1, 1), (0, size - 1, 1, -1), (size - 1, size - 1, -1, -1)):
        d.polygon([(x, y), (x + sx * cut, y), (x, y + sy * cut)], fill=(0, 0, 0, 0))
    d.line((cut + 3, 9, size - cut - 3, 9), fill=inner, width=1)
    d.line((9, cut + 3, 9, size - cut - 3), fill=inner, width=1)
    return im


def process_ui() -> None:
    panel = rounded_clipped_panel(128, (7, 16, 24, 238), (78, 205, 224, 255), (68, 140, 162, 150), 12)
    panel.save(TEX / "UI_Panel_Industrial.png")

    btn = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    d = ImageDraw.Draw(btn)
    d.rounded_rectangle((1, 1, 126, 126), radius=6, fill=(10, 31, 42, 252), outline=(74, 190, 210, 255), width=2)
    d.line((12, 12, 116, 12), fill=(118, 232, 243, 170), width=2)
    d.line((12, 116, 116, 116), fill=(18, 94, 112, 230), width=3)
    for (x, y, sx, sy) in ((0, 0, 1, 1), (127, 0, -1, 1), (0, 127, 1, -1), (127, 127, -1, -1)):
        d.polygon([(x, y), (x + sx * 11, y), (x, y + sy * 11)], fill=(0, 0, 0, 0))
    btn.save(TEX / "UI_Button_Industrial.png")

    grid = Image.new("RGBA", (128, 128), (0, 0, 0, 0))
    dg = ImageDraw.Draw(grid)
    for i in range(0, 128, 16):
        dg.line((i, 0, i, 128), fill=(100, 210, 225, 18), width=1)
        dg.line((0, i, 128, i), fill=(100, 210, 225, 18), width=1)
    dg.line((0, 0, 128, 0), fill=(100, 210, 225, 35), width=1)
    grid.save(TEX / "UI_Grid_Fine.png")

    # Warning/nameplate icons made as tiny alpha masks; tinted by UI Image.
    icon = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
    di = ImageDraw.Draw(icon)
    di.polygon([(32, 4), (59, 56), (5, 56)], outline=(255, 190, 70, 255), width=3)
    di.line((32, 20, 32, 39), fill=(255, 190, 70, 255), width=4)
    di.rectangle((30, 45, 34, 49), fill=(255, 190, 70, 255))
    icon.save(TEX / "UI_Icon_Warning.png")


def process_wear() -> None:
    rng = random.Random(20261214)
    size = 1024
    atlas = Image.new("RGBA", (size, size), (255, 255, 255, 0))
    for tile in range(4):
        ox = (tile % 2) * 512
        oy = (tile // 2) * 512
        d = ImageDraw.Draw(atlas)
        if tile == 0:  # fine handling scratches
            for _ in range(150):
                x, y = rng.randrange(16, 496), rng.randrange(16, 496)
                ln = rng.randrange(5, 46)
                a = rng.randrange(-20, 21)
                dx, dy = math.cos(a) * ln, math.sin(a) * ln
                d.line((ox + x, oy + y, ox + x + dx, oy + y + dy),
                       fill=(210, 220, 225, rng.randrange(14, 55)), width=1)
        elif tile == 1:  # fingertip smudge clusters
            for _ in range(24):
                x, y = rng.randrange(40, 472), rng.randrange(40, 472)
                for _ in range(5):
                    rr = rng.randrange(4, 17)
                    px, py = ox + x + rng.randrange(-12, 13), oy + y + rng.randrange(-12, 13)
                    d.ellipse((px, py, px + rr, py + rr), fill=(190, 205, 210, rng.randrange(8, 26)))
        elif tile == 2:  # boot / equipment dust and edge grime
            for _ in range(1800):
                x, y = rng.randrange(8, 504), rng.randrange(8, 504)
                rr = rng.randrange(1, 5)
                d.ellipse((ox + x, oy + y, ox + x + rr, oy + y + rr),
                          fill=(90, 80, 68, rng.randrange(8, 38)))
        else:  # fabric pilling / velcro fuzz
            for _ in range(450):
                x, y = rng.randrange(10, 502), rng.randrange(10, 502)
                ln = rng.randrange(2, 14)
                d.line((ox + x, oy + y, ox + x + ln, oy + y + rng.randrange(-3, 4)),
                       fill=(230, 220, 205, rng.randrange(12, 40)), width=1)
    atlas = atlas.filter(ImageFilter.GaussianBlur(0.35))
    atlas.save(TEX / "Stage5_Wear_Atlas.png")


if __name__ == "__main__":
    process_earth()
    process_ui()
    process_wear()
    for p in sorted(TEX.glob("*.png")):
        print(f"{p.name}: {p.stat().st_size / 1024:.1f} KiB")
