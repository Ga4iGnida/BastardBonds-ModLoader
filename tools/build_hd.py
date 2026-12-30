#!/usr/bin/env python3
"""
Local 4K HD asset & smooth font generator for Bastard Bonds HD Remaster mod.
Reads ONLY from the user's own Steam installation and writes generated PNGs into
<Game>/Mods/hd-remaster/cache/. Zero original assets are ever redistributed.
"""
import argparse
import os
import shutil
import subprocess
import sys
import tempfile
import UnityPy
from PIL import Image, ImageDraw, ImageFilter, ImageFont

FONT_PRESETS = {
    "palatino": "palab.ttf",
    "georgia": "georgiab.ttf",
    "segoe": "segoeuib.ttf",
}

TARGET_ASSETS = [
    ("sharedassets1.assets", {"TITLE_STANDARD", "TitleImage_Hairshirt", "TITLE_LOGO"}),
    ("sharedassets5.assets", {"BB_Lukatt_COMPILED"}),
    ("sharedassets6.assets", {"TrialBG", "TrialOL"}),
    ("sharedassets14.assets", None),  # all 1280x720 scenes
]

# Same non-pixel map label rects used by ru-localization (zero game pixels stored).
MAP_LABEL_RECTS = [
    (8, 42, 244, 114), (892, 0, 1122, 69), (4, 630, 178, 714),
    (232, 195, 328, 222), (418, 110, 522, 146), (577, 155, 675, 191),
    (794, 148, 882, 184), (456, 215, 532, 241), (508, 260, 592, 288),
    (837, 224, 916, 260), (926, 272, 1014, 308), (1018, 280, 1130, 308),
    (224, 308, 340, 344), (357, 324, 447, 360), (22, 378, 148, 402),
    (176, 422, 248, 466), (437, 403, 567, 445), (613, 365, 683, 399),
    (698, 304, 774, 338), (696, 412, 766, 446), (820, 464, 896, 500),
    (972, 438, 1064, 474), (106, 568, 216, 592), (302, 548, 398, 572),
    (452, 509, 536, 551), (584, 548, 672, 572), (760, 590, 856, 626),
    (909, 547, 1015, 577), (496, 656, 686, 680),
]


def find_realesrgan(hint):
    candidates = []
    if hint:
        candidates.append(hint)
    env_p = os.environ.get("REALESRGAN_EXE")
    if env_p:
        candidates.append(env_p)
    here = os.path.dirname(os.path.abspath(__file__))
    candidates += [
        os.path.join(here, "realesrgan", "realesrgan-ncnn-vulkan.exe"),
        os.path.abspath(os.path.join(here, "..", "..", "tools", "realesrgan", "realesrgan-ncnn-vulkan.exe")),
    ]
    which = shutil.which("realesrgan-ncnn-vulkan")
    if which:
        candidates.append(which)
    for c in candidates:
        if c and os.path.isfile(c):
            return c
    return None


def upscale_image(src_png, dst_png, target_w, target_h, esrgan_exe, model="realesrgan-x4plus"):
    with tempfile.TemporaryDirectory() as td:
        if esrgan_exe:
            raw_out = os.path.join(td, "esrgan.png")
            cmd = [esrgan_exe, "-i", src_png, "-o", raw_out, "-n", model, "-s", "4", "-f", "png"]
            res = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
            if res.returncode == 0 and os.path.isfile(raw_out):
                im = Image.open(raw_out).convert("RGBA")
                if im.size != (target_w, target_h):
                    im = im.resize((target_w, target_h), Image.Resampling.LANCZOS)
                im.save(dst_png, "PNG", optimize=False)
                return "esrgan"
        # Clean fallback (Lanczos + subtle unsharp mask)
        im = Image.open(src_png).convert("RGBA")
        im = im.resize((target_w, target_h), Image.Resampling.LANCZOS)
        rgb = im.convert("RGB").filter(ImageFilter.UnsharpMask(radius=1.4, percent=110, threshold=2))
        r, g, b = rgb.split()
        a = im.split()[3]
        Image.merge("RGBA", (r, g, b, a)).save(dst_png, "PNG", optimize=False)
        return "lanczos"


def build_font_atlas(cache_dir, preset_name, ttf_filename, base_font_metrics):
    win_fonts = os.path.join(os.environ.get("WINDIR", r"C:\Windows"), "Fonts")
    ttf_path = os.path.join(win_fonts, ttf_filename)
    if not os.path.isfile(ttf_path):
        print(f"  [font] SKIP {preset_name}: {ttf_path} not found")
        return

    # 4x supersampled atlas (crisp anti-aliased glyphs at 2560x1440 and 4K!)
    scale = 4
    atlas_w, atlas_h = 2048, 2048
    pad = 8
    font_px = int(round(13.2 * scale))  # matched to FONT_XBOX_PRE cap/body height
    tt = ImageFont.truetype(ttf_path, font_px)

    # Full ASCII + Russian Cyrillic + common punctuation
    chars = [chr(c) for c in range(32, 127)]
    chars += list("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя«»—–…№•")

    # Build golden RPG vertical gradient matching Bastard Bonds UI palette
    grad_h = 20 * scale
    grad_colors = []
    stops = [
        (0.00, (255, 224, 128)),
        (0.25, (255, 248, 170)),
        (0.50, (255, 255, 218)),
        (0.75, (255, 232, 146)),
        (1.00, (226, 170, 74)),
    ]
    for y in range(grad_h):
        t = y / float(max(1, grad_h - 1))
        for i in range(len(stops) - 1):
            t0, c0 = stops[i]
            t1, c1 = stops[i + 1]
            if t0 <= t <= t1:
                u = (t - t0) / (t1 - t0)
                grad_colors.append((
                    int(c0[0] + (c1[0] - c0[0]) * u),
                    int(c0[1] + (c1[1] - c0[1]) * u),
                    int(c0[2] + (c1[2] - c0[2]) * u),
                    255,
                ))
                break

    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    metrics_lines = ["# idx\twidth\tvx\tvy\tvw\tvh\tux\tuy\tuw\tuh"]

    cx, cy = pad, pad
    row_h = 0
    for ch in chars:
        code = ord(ch)
        if ch == " ":
            adv = base_font_metrics.get(code, 6.0)
            metrics_lines.append(f"{code}\t{adv:.3f}\t0\t0\t{adv:.3f}\t-13\t0.001\t0.001\t0.001\t0.001")
            continue

        bbox = tt.getbbox(ch)
        if not bbox:
            continue
        adv_px = tt.getlength(ch)
        # Natural TTF kerning, clamped to original FONT_XBOX_PRE advance so nothing ever overflows.
        orig_adv = base_font_metrics.get(code)
        nat_adv = max(4.0, (adv_px / scale) + 0.5)
        logical_adv = min(nat_adv, orig_adv) if (orig_adv is not None and code < 127) else nat_adv
        # Measure cell slightly padded for clean dark outline + anti-aliasing
        outline = max(2, int(round(0.95 * scale)))
        cell_w = int(max(12, bbox[2] - bbox[0] + outline * 2 + 4))
        cell_h = int(max(grad_h, bbox[3] + outline * 2 + 6))
        if cx + cell_w + pad >= atlas_w:
            cx = pad
            cy += row_h + pad
            row_h = 0
        if cy + cell_h + pad >= atlas_h:
            raise RuntimeError(f"Font atlas overflow at char {ch!r}")

        # Render glyph mask into temp cell
        mask = Image.new("L", (cell_w, cell_h), 0)
        dm = ImageDraw.Draw(mask)
        gx = outline + 2 - bbox[0]
        gy = outline + 2
        dm.text((gx, gy), ch, font=tt, fill=255)

        # Soft dark brown RPG outline (matching FONT_XBOX palette #522F22)
        shadow = mask.filter(ImageFilter.MaxFilter(outline * 2 + 1))
        shadow = shadow.filter(ImageFilter.GaussianBlur(radius=0.9))
        shadow_rgba = Image.new("RGBA", (cell_w, cell_h), (48, 26, 18, 0))
        shadow_rgba.putalpha(shadow.point(lambda p: min(255, int(p * 1.1))))

        # Fill golden vertical gradient inside crisp antialiased glyph mask
        fill_rgba = Image.new("RGBA", (cell_w, cell_h), (0, 0, 0, 0))
        px = fill_rgba.load()
        mk = mask.load()
        top_y = max(0, min(cell_h - 1, gy + bbox[1]))
        bot_y = max(top_y + 1, min(cell_h, gy + bbox[3]))
        span = max(1, bot_y - top_y)
        for yy in range(cell_h):
            gi = int((yy - top_y) / float(span) * (len(grad_colors) - 1))
            gi = max(0, min(len(grad_colors) - 1, gi))
            cr, cg, cb, _ = grad_colors[gi]
            for xx in range(cell_w):
                a = mk[xx, yy]
                if a > 0:
                    px[xx, yy] = (cr, cg, cb, a)

        cell = Image.alpha_composite(shadow_rgba, fill_rgba)
        atlas.paste(cell, (cx, cy), cell)

        # Compute exact Unity CharacterInfo UV (bottom-up!) and logical vert rect
        ux = cx / float(atlas_w)
        uy = (atlas_h - (cy + cell_h)) / float(atlas_h)
        uw = cell_w / float(atlas_w)
        uh = cell_h / float(atlas_h)
        vw = cell_w / float(scale)
        vh = cell_h / float(scale)
        # Align visual width closely with logical advance without distorting height
        target_vw = min(vw, logical_adv + 2.2) if orig_adv is not None and code < 127 else vw
        metrics_lines.append(f"{code}\t{logical_adv:.3f}\t-1.0\t0.0\t{target_vw:.3f}\t-{vh:.3f}\t{ux:.6f}\t{uy:.6f}\t{uw:.6f}\t{uh:.6f}")

        cx += cell_w + pad
        if cell_h > row_h:
            row_h = cell_h

    png_path = os.path.join(cache_dir, f"FONT_HD_{preset_name}.png")
    txt_path = os.path.join(cache_dir, f"FONT_HD_{preset_name}.txt")
    atlas.save(png_path, "PNG", optimize=False)
    with open(txt_path, "w", encoding="utf-8") as fh:
        fh.write("\n".join(metrics_lines) + "\n")
    print(f"  [font] Built {preset_name} -> {png_path} ({atlas_w}x{atlas_h}, {len(metrics_lines)-1} glyphs)")


def erase_map_labels_rgb(img):
    """Lightweight local median/inpaint over baked English map labels for BB_Lukatt_COMPILED_CLEAN."""
    import numpy as np
    arr = np.array(img.convert("RGBA"), dtype=np.float32)
    H, W, _ = arr.shape
    for (x1, y1, x2, y2) in MAP_LABEL_RECTS:
        pad = 8
        px1, py1 = max(0, x1 - pad), max(0, y1 - pad)
        px2, py2 = min(W, x2 + pad), min(H, y2 + pad)
        sub = arr[py1:py2, px1:px2, :3]
        L = 0.299 * sub[:, :, 0] + 0.587 * sub[:, :, 1] + 0.114 * sub[:, :, 2]
        S = sub.max(axis=2) - sub.min(axis=2)
        bg = np.array(Image.fromarray(L.clip(0, 255).astype(np.uint8)).filter(ImageFilter.BoxBlur(6)), dtype=np.float32)
        ix1, iy1, ix2, iy2 = x1 - px1, y1 - py1, x2 - px1, y2 - py1
        is_big = (x2 - x1 > 160 and y2 - y1 > 60)
        m = np.zeros(L.shape, dtype=bool)
        if is_big:
            m[iy1:iy2, ix1:ix2] = (
                ((L[iy1:iy2, ix1:ix2] > bg[iy1:iy2, ix1:ix2] + 10) & (S[iy1:iy2, ix1:ix2] < 42)) |
                ((L[iy1:iy2, ix1:ix2] < bg[iy1:iy2, ix1:ix2] - 12) & (S[iy1:iy2, ix1:ix2] < 36)) |
                ((L[iy1:iy2, ix1:ix2] > 110) & (S[iy1:iy2, ix1:ix2] < 32)) |
                ((L[iy1:iy2, ix1:ix2] < 22) & (S[iy1:iy2, ix1:ix2] < 30))
            )
        else:
            m[iy1:iy2, ix1:ix2] = (
                ((L[iy1:iy2, ix1:ix2] > bg[iy1:iy2, ix1:ix2] + 16) & (S[iy1:iy2, ix1:ix2] < 40)) |
                ((L[iy1:iy2, ix1:ix2] < bg[iy1:iy2, ix1:ix2] - 16) & (S[iy1:iy2, ix1:ix2] < 36)) |
                ((L[iy1:iy2, ix1:ix2] < 42) & (S[iy1:iy2, ix1:ix2] < 24))
            )
        # Dilate mask 2px
        for _ in range(2):
            nm = m.copy()
            nm[1:] |= m[:-1]; nm[:-1] |= m[1:]; nm[:, 1:] |= m[:, :-1]; nm[:, :-1] |= m[:, 1:]
            m = nm
        # Iterative neighbor fill
        work = sub.copy()
        known = ~m
        for _ in range(24):
            if known.all():
                break
            unk = ~known
            num = np.zeros_like(work)
            den = np.zeros(L.shape, dtype=np.float32)
            for dy, dx in [(-1,0),(1,0),(0,-1),(0,1)]:
                ks = np.roll(np.roll(known, dy, axis=0), dx, axis=1)
                ws = np.roll(np.roll(work, dy, axis=0), dx, axis=1)
                if dy == -1: ks[0, :] = False
                if dy == 1: ks[-1, :] = False
                if dx == -1: ks[:, 0] = False
                if dx == 1: ks[:, -1] = False
                valid = unk & ks
                num[valid] += ws[valid]
                den[valid] += 1.0
            upd = unk & (den > 0)
            work[upd] = num[upd] / den[upd, None]
            known |= upd
        arr[py1:py2, px1:px2, :3][m] = work[m]
    return Image.fromarray(arr.clip(0, 255).astype(np.uint8), "RGBA")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("game_dir", help="Path to Bastard Bonds folder containing BB.exe")
    ap.add_argument("--size", default="4k", choices=["2k", "4k"], help="Target resolution for 16:9 scenes")
    ap.add_argument("--only", default="", help="Comma-separated texture names to build (fast preview)")
    ap.add_argument("--fonts-only", action="store_true", help="Rebuild smooth HD fonts only")
    ap.add_argument("--esrgan", default="", help="Path to realesrgan-ncnn-vulkan.exe")
    ap.add_argument("--overwrite", action="store_true")
    args = ap.parse_args()

    data_dir = os.path.join(args.game_dir, "BB_Data")
    if not os.path.isdir(data_dir):
        print(f"ERROR: BB_Data not found in {args.game_dir}")
        sys.exit(1)

    cache_dir = os.path.join(args.game_dir, "Mods", "hd-remaster", "cache")
    os.makedirs(cache_dir, exist_ok=True)

    # Read original FONT_XBOX_PRE advance widths for zero-overflow alignment
    base_metrics = {}
    env0 = UnityPy.load(os.path.join(data_dir, "sharedassets0.assets"))
    for obj in env0.objects:
        if obj.type.name == "Font":
            t = obj.read_typetree()
            if t.get("m_Name") == "FONT_XBOX_PRE":
                for r in t.get("m_CharacterRects", []):
                    base_metrics[int(r["index"])] = float(r["width"])

    print("Building smooth 4x HD font atlases (palatino, georgia, segoe)...")
    for pname, ttf in FONT_PRESETS.items():
        build_font_atlas(cache_dir, pname, ttf, base_metrics)

    if args.fonts_only:
        print("Done (fonts only).")
        return

    tw, th = (3840, 2160) if args.size == "4k" else (2560, 1440)
    scale_factor = 3 if args.size == "4k" else 2
    only_set = {x.strip().upper() for x in args.only.split(",") if x.strip()}
    esrgan_exe = find_realesrgan(args.esrgan)
    print(f"Target: {tw}x{th} ({args.size}) | Upscaler: {esrgan_exe or 'Lanczos+Unsharp fallback'}")

    built = 0
    with tempfile.TemporaryDirectory() as td:
        for asset_name, whitelist in TARGET_ASSETS:
            path = os.path.join(data_dir, asset_name)
            if not os.path.isfile(path):
                continue
            env = UnityPy.load(path)
            for obj in env.objects:
                if obj.type.name != "Texture2D":
                    continue
                d = obj.read()
                nm = d.m_Name
                if whitelist is not None and nm not in whitelist:
                    continue
                if whitelist is None and not (d.m_Width == 1280 and d.m_Height == 720):
                    continue
                if only_set and nm.upper() not in only_set:
                    continue

                out_png = os.path.join(cache_dir, f"{nm}.png")
                if not args.overwrite and os.path.isfile(out_png):
                    print(f"  [skip] {nm} (exists)")
                    continue

                if d.m_Width == 1280 and d.m_Height == 720:
                    dw, dh = tw, th
                else:
                    dw = min(4096, d.m_Width * (4 if d.m_Width <= 1024 else scale_factor))
                    dh = min(4096, d.m_Height * (4 if d.m_Width <= 1024 else scale_factor))

                src_png = os.path.join(td, f"{nm}_src.png")
                img = d.image.convert("RGBA")
                img.save(src_png, "PNG")
                mode = upscale_image(src_png, out_png, dw, dh, esrgan_exe)
                built += 1
                print(f"  [{mode:7s}] {nm:28s} {d.m_Width}x{d.m_Height} -> {dw}x{dh}")

                # Also generate clean label-free map base for ru-localization!
                if nm == "BB_Lukatt_COMPILED":
                    clean_src = os.path.join(td, "BB_Lukatt_CLEAN_src.png")
                    clean_out = os.path.join(cache_dir, "BB_Lukatt_COMPILED_CLEAN.png")
                    erase_map_labels_rgb(img).save(clean_src, "PNG")
                    cmode = upscale_image(clean_src, clean_out, dw, dh, esrgan_exe)
                    built += 1
                    print(f"  [{cmode:7s}] {'BB_Lukatt_COMPILED_CLEAN':28s} {d.m_Width}x{d.m_Height} -> {dw}x{dh}")

    print(f"Done! Built {built} HD textures into {cache_dir}")


if __name__ == "__main__":
    main()
