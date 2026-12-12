"""生成 GamepadMouse 的图标（PNG + 多尺寸 ICO）。

用法：python make_icon.py
输出：<repo>/icon.ico（16~256 多尺寸）、<repo>/icon.png（256，给站点/README 用）
"""

import os
import sys

from PIL import Image, ImageDraw, ImageFilter

sys.stdout.reconfigure(encoding="utf-8")

S = 1024
OUT_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))

TOP = (18, 206, 112)
BOTTOM = (4, 138, 74)
WHITE = (255, 255, 255, 255)


def lerp(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def rounded_tile(size):
    """圆角方块 + 竖直渐变 + 顶部高光。"""
    grad = Image.new("RGBA", (size, size))
    gd = ImageDraw.Draw(grad)
    for y in range(size):
        gd.line([(0, y), (size, y)], fill=lerp(TOP, BOTTOM, y / (size - 1)) + (255,))

    mask = Image.new("L", (size, size), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, size - 1, size - 1], radius=int(size * 0.225), fill=255)

    tile = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    tile.paste(grad, (0, 0), mask)

    # 顶部内高光
    shine = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sd = ImageDraw.Draw(shine)
    sd.rounded_rectangle(
        [int(size * 0.06), int(size * 0.05), size - int(size * 0.06), int(size * 0.42)],
        radius=int(size * 0.16),
        fill=(255, 255, 255, 26),
    )
    shine = shine.filter(ImageFilter.GaussianBlur(size * 0.03))
    tile = Image.alpha_composite(tile, Image.composite(shine, Image.new("RGBA", (size, size), (0, 0, 0, 0)), mask))
    return tile


def gamepad(size):
    """白色手柄剪影：机身 + 两个握把 + 两个摇杆孔。"""
    layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(layer)

    cx, cy = size / 2, size * 0.52
    body_w = size * 0.62
    body_h = size * 0.30
    grip_r = size * 0.145

    left = cx - body_w / 2
    right = cx + body_w / 2
    top = cy - body_h / 2
    bottom = cy + body_h / 2

    # 机身
    d.rounded_rectangle([left, top, right, bottom], radius=body_h * 0.42, fill=WHITE)
    # 两侧握把（圆形，和机身自然融合）
    d.ellipse([left - grip_r * 0.45, cy - grip_r, left + grip_r * 1.15, cy + grip_r], fill=WHITE)
    d.ellipse([right - grip_r * 1.15, cy - grip_r, right + grip_r * 0.45, cy + grip_r], fill=WHITE)

    # 摇杆：挖成渐变绿，读起来像"两个摇杆"
    stick_r = size * 0.062
    for sx in (cx - size * 0.135, cx + size * 0.135):
        d.ellipse([sx - stick_r, cy - stick_r * 0.35, sx + stick_r, cy + stick_r * 1.65],
                  fill=(6, 148, 82, 255))
        d.ellipse([sx - stick_r * 0.42, cy + stick_r * 0.05, sx + stick_r * 0.42, cy + stick_r * 0.9],
                  fill=(255, 255, 255, 235))

    # 左下十字键
    arm = size * 0.022
    span = size * 0.052
    dx, dy = cx - size * 0.245, cy + size * 0.005
    d.rectangle([dx - arm, dy - span, dx + arm, dy + span], fill=(6, 148, 82, 255))
    d.rectangle([dx - span, dy - arm, dx + span, dy + arm], fill=(6, 148, 82, 255))

    # 右下两颗按键
    for ox, oy, r in ((0.235, -0.035, 0.030), (0.300, 0.030, 0.030)):
        px, py = cx + size * ox, cy + size * oy
        rr = size * r
        d.ellipse([px - rr, py - rr, px + rr, py + rr], fill=(6, 148, 82, 255))

    return layer


def build(size):
    tile = rounded_tile(size)
    pad = gamepad(size)

    # 阴影
    shadow = pad.filter(ImageFilter.GaussianBlur(size * 0.022))
    shadow_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    shadow_layer.paste((0, 0, 0, 90), (0, int(size * 0.022)), shadow)

    tile = Image.alpha_composite(tile, shadow_layer)
    tile = Image.alpha_composite(tile, pad)
    return tile


def main():
    big = build(S)

    png_path = os.path.join(OUT_DIR, "icon.png")
    big.resize((256, 256), Image.LANCZOS).save(png_path)

    ico_path = os.path.join(OUT_DIR, "icon.ico")
    sizes = [(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)]
    big.resize((256, 256), Image.LANCZOS).save(ico_path, format="ICO", sizes=sizes)

    print("icon.png ->", png_path)
    print("icon.ico ->", ico_path, "(", os.path.getsize(ico_path), "bytes )")


if __name__ == "__main__":
    main()
