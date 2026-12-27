# -*- coding: utf-8 -*-
"""Generate the Lianyin BiliDown application icon and brand raster (original artwork by ManYi/LuLu)."""
from __future__ import annotations
import math, os
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
RES = os.path.join(ROOT, "resources")
os.makedirs(RES, exist_ok=True)
S = 1024
SS = 2  # supersample
W = S * SS


def lerp(a, b, t):
    return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))


def make_gradient(size):
    img = Image.new("RGB", (size, size))
    px = img.load()
    c1 = (96, 96, 255)
    c2 = (169, 99, 245)
    c3 = (250, 112, 166)
    for y in range(size):
        for x in range(size):
            t = (x + y) / (2 * size)
            if t < 0.5:
                c = lerp(c1, c2, t * 2)
            else:
                c = lerp(c2, c3, (t - 0.5) * 2)
            px[x, y] = c
    return img


def rounded_mask(size, radius):
    m = Image.new("L", (size, size), 0)
    d = ImageDraw.Draw(m)
    d.rounded_rectangle((0, 0, size - 1, size - 1), radius=radius, fill=255)
    return m


def main():
    base = make_gradient(W).convert("RGBA")
    # Soft radial highlight top-left
    glow = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((-W * 0.25, -W * 0.45, W * 0.85, W * 0.65), fill=(255, 255, 255, 64))
    glow = glow.filter(ImageFilter.GaussianBlur(W * 0.10))
    base = Image.alpha_composite(base, glow)
    # Soft bottom-right pink glow
    glow2 = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    g2 = ImageDraw.Draw(glow2)
    g2.ellipse((W * 0.45, W * 0.5, W * 1.2, W * 1.25), fill=(255, 190, 220, 78))
    glow2 = glow2.filter(ImageFilter.GaussianBlur(W * 0.11))
    base = Image.alpha_composite(base, glow2)

    # Ripple arcs (sound / starlight ripples), clipped by rounded square later
    arcs = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    ad = ImageDraw.Draw(arcs)
    cx, cy = W * 0.20, W * 0.86
    for i, r in enumerate((0.26, 0.40, 0.54, 0.68)):
        rr = W * r
        width = int(W * (0.018 - i * 0.0025))
        ad.arc((cx - rr, cy - rr, cx + rr, cy + rr), start=272, end=360,
               fill=(255, 255, 255, int(88 - i * 16)), width=max(2, width))
    base = Image.alpha_composite(base, arcs)

    # Main glyph: a soft glass disc with a play triangle + sound dot (readable at 16 px)
    disc = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    dd = ImageDraw.Draw(disc)
    c = W * 0.5
    R = W * 0.292
    # shadow
    shadow = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shadow)
    sd.ellipse((c - R, c - R + W * 0.022, c + R, c + R + W * 0.022), fill=(38, 20, 86, 88))
    shadow = shadow.filter(ImageFilter.GaussianBlur(W * 0.022))
    base = Image.alpha_composite(base, shadow)
    dd.ellipse((c - R, c - R, c + R, c + R), fill=(255, 255, 255, 242))
    # inner glossy rim
    dd.ellipse((c - R + W * 0.018, c - R + W * 0.018, c + R - W * 0.018, c + R - W * 0.018),
               outline=(255, 255, 255, 180), width=int(W * 0.006))
    base = Image.alpha_composite(base, disc)

    # play triangle with rounded points
    tri = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    td = ImageDraw.Draw(tri)
    pts = [(c - W * 0.082, c - W * 0.138), (c - W * 0.082, c + W * 0.138), (c + W * 0.150, c)]
    td.polygon(pts, fill=(108, 92, 236, 255))
    # round the corners by drawing circles at vertices and along edges
    for (x, y) in pts:
        rr = W * 0.036
        td.ellipse((x - rr, y - rr, x + rr, y + rr), fill=(108, 92, 236, 255))
    # gradient tint on triangle (pink toward lower right)
    tri_mask = tri.split()[3]
    tri_grad = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    tg = tri_grad.load()
    for y in range(0, W, 2):
        for x in range(0, W, 2):
            t = max(0.0, min(1.0, (x + y - W * 0.75) / (W * 0.6)))
            col = lerp((104, 92, 240), (238, 92, 162), t)
            for dx in (0, 1):
                for dy in (0, 1):
                    if x + dx < W and y + dy < W:
                        tg[x + dx, y + dy] = (col[0], col[1], col[2], 255)
    tri_grad.putalpha(tri_mask)
    base = Image.alpha_composite(base, tri_grad)

    # sparkle star top-right
    star = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    sd = ImageDraw.Draw(star)
    def sparkle(sx, sy, r, alpha=225):
        pts = []
        for k in range(8):
            ang = -math.pi / 2 + k * math.pi / 4
            rr = r if k % 2 == 0 else r * 0.26
            pts.append((sx + math.cos(ang) * rr, sy + math.sin(ang) * rr))
        sd.polygon(pts, fill=(255, 255, 255, alpha))
    sparkle(W * 0.775, W * 0.215, W * 0.060, 232)
    sparkle(W * 0.865, W * 0.30, W * 0.026, 190)
    sparkle(W * 0.20, W * 0.23, W * 0.028, 170)
    base = Image.alpha_composite(base, star)

    # rounded corners
    mask = rounded_mask(W, int(W * 0.225))
    out = Image.new("RGBA", (W, W), (0, 0, 0, 0))
    out.paste(base, (0, 0), mask)
    out = out.resize((S, S), Image.LANCZOS)

    out.save(os.path.join(RES, "app-icon.png"))
    out.resize((256, 256), Image.LANCZOS).save(os.path.join(RES, "logo-256.png"))
    out.resize((512, 512), Image.LANCZOS).save(os.path.join(RES, "logo-512.png"))
    sizes = [(16, 16), (20, 20), (24, 24), (32, 32), (40, 40), (48, 48), (64, 64), (128, 128), (256, 256)]
    out.save(os.path.join(RES, "app.ico"), format="ICO", sizes=sizes)
    print("icon generated:", os.path.join(RES, "app.ico"))


if __name__ == "__main__":
    main()
