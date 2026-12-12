"""把一张方形母图转成 GamepadMouse 的图标资源。

用法：python make_icon_from_image.py <源图.png|jpg> [--trim]
输出：<repo>/icon.png（256）、<repo>/icon.ico（16~256 多尺寸）
附：<workspace>/icon-preview.png 是拿来人眼检查小尺寸的放大对照图
"""

import os
import sys

from PIL import Image

sys.stdout.reconfigure(encoding="utf-8")

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SIZES = [16, 24, 32, 48, 64, 128, 256]


def main():
    if len(sys.argv) < 2:
        sys.exit("need source image path")
    src = sys.argv[1]
    im = Image.open(src).convert("RGBA")

    if im.width != im.height:
        side = min(im.width, im.height)
        left = (im.width - side) // 2
        top = (im.height - side) // 2
        im = im.crop((left, top, left + side, top + side))
        print("cropped to square:", im.size)

    base = im.resize((256, 256), Image.LANCZOS)
    png_path = os.path.join(REPO, "icon.png")
    base.save(png_path)
    print("icon.png ->", png_path)

    ico_path = os.path.join(REPO, "icon.ico")
    base.save(ico_path, format="ICO", sizes=[(s, s) for s in SIZES])
    print("icon.ico ->", ico_path, os.path.getsize(ico_path), "bytes")

    # 小尺寸放大对照图，人工确认 16/32 还认得出
    strip = Image.new("RGBA", (4 * 64 * 4 + 3 * 12, 4 * 64 + 24), (238, 241, 243, 255))
    x = 12
    for s in (16, 32, 48, 64):
        small = im.resize((s, s), Image.LANCZOS)
        big = small.resize((s * 4, s * 4), Image.NEAREST)
        strip.paste(big, (x, 12 + (4 * 64 - s * 4) // 2))
        x += s * 4 + 12
    preview = r"C:\Users\A\Documents\deepseek-harness\default-workspace\icon-preview.png"
    strip.save(preview)
    print("preview ->", preview)


if __name__ == "__main__":
    main()
