# Draws Aya's icon (her flower face, flat) and writes every size the app needs.
# Run: python make_icons.py   Needs Pillow.
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw

HERE = Path(__file__).parent
GRID = 1024
CENTRE = GRID / 2
BLUE = "#2F8FE8"
DEEP_BLUE = "#1B74CC"
WHITE = "#FFFFFF"
INK = "#13233F"
PNG_SIZES = {
    "32x32.png": 32, "64x64.png": 64, "128x128.png": 128, "128x128@2x.png": 256, "icon.png": 512,
    "Square30x30Logo.png": 30, "Square44x44Logo.png": 44, "Square71x71Logo.png": 71, "Square89x89Logo.png": 89,
    "Square107x107Logo.png": 107, "Square142x142Logo.png": 142, "Square150x150Logo.png": 150,
    "Square284x284Logo.png": 284, "Square310x310Logo.png": 310, "StoreLogo.png": 50,
}
ICO_SIZES = [16, 20, 24, 32, 40, 48, 64, 128, 256]


# The three deep petals come first, so the light ones lie evenly on top.
def petals(small):
    reach, radius = (318, 186) if small else (282, 208)
    for index in (0, 2, 4, 1, 3, 5):
        angle = math.radians(index * 60 - 90)
        yield CENTRE + reach * math.cos(angle), CENTRE + reach * math.sin(angle), radius, BLUE if index % 2 else DEEP_BLUE


# Small icons drop the white middle and use larger white eyes, which stay clear at 16 pixels.
def face(small):
    if small:
        return None, (128, 320, 128), WHITE
    return 268, (80, 188, 96), INK


# Eyes on whole pixels stay sharp in the tray.
def snapped_eyes(size):
    width, height, gap = max(2, round(size / 8)), round(size * 0.32), max(2, round(size / 8))
    gap += (size - gap) % 2
    top = (size - height) // 2
    left = (size - gap) // 2 - width
    return [(left, top, width, height), (size - left - width, top, width, height)]


def shapes(small):
    """Circles as (x, y, radius, colour), then eyes as (left, top, width, height, colour)."""
    circles = [(x, y, radius, BLUE if small else colour) for x, y, radius, colour in petals(small)]
    core, (width, height, offset), eye_colour = face(small)
    circles.append((CENTRE, CENTRE, core or 300, WHITE if core else BLUE))
    eyes = [(CENTRE + side * offset - width / 2, CENTRE - height / 2, width, height, eye_colour) for side in (-1, 1)]
    return circles, eyes


def draw(size, small=None):
    small = size <= 24 if small is None else small
    circles, eyes = shapes(small)
    detail = 16 if size <= 64 else 4
    scale = size * detail / GRID
    image = Image.new("RGBA", (size * detail, size * detail), (0, 0, 0, 0))
    pen = ImageDraw.Draw(image)
    for x, y, radius, colour in circles:
        pen.ellipse([(x - radius) * scale, (y - radius) * scale, (x + radius) * scale, (y + radius) * scale], fill=colour)
    if small:
        pixel = GRID / size
        eyes = [(*(side * pixel for side in eye), WHITE) for eye in snapped_eyes(size)]
    for left, top, width, height, colour in eyes:
        box = [left * scale, top * scale, (left + width) * scale, (top + height) * scale]
        pen.rounded_rectangle(box, radius=width * scale / 2, fill=colour)
    return image.resize((size, size), Image.Resampling.BOX)


def svg(small):
    circles, eyes = shapes(small)
    lines = [f'<circle cx="{x:.1f}" cy="{y:.1f}" r="{radius}" fill="{colour}"/>' for x, y, radius, colour in circles]
    lines += [f'<rect x="{x:g}" y="{y:g}" width="{w}" height="{h}" rx="{w / 2:g}" fill="{colour}"/>' for x, y, w, h, colour in eyes]
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {GRID} {GRID}">\n  ' + "\n  ".join(lines) + "\n</svg>\n"


def write_all():
    for name, size in PNG_SIZES.items():
        draw(size).save(HERE / name)
    (HERE / "aya-icon.svg").write_text(svg(False), encoding="utf8")
    (HERE / "aya-icon-small.svg").write_text(svg(True), encoding="utf8")
    drawings = [draw(size) for size in ICO_SIZES]
    drawings[-1].save(HERE / "icon.ico", sizes=[(size, size) for size in ICO_SIZES], append_images=drawings[:-1])
    draw(1024).save(HERE / "icon.icns")


def preview(path):
    sheet = Image.new("RGB", (1180, 640), "#F4F6FA")
    ImageDraw.Draw(sheet).rectangle([0, 320, 1180, 640], fill="#1C1C22")
    for top in (0, 320):
        left = 20
        for size in (256, 128, 64, 48, 32, 24, 20, 16):
            icon = draw(size)
            sheet.paste(icon, (left, top + 160 - size // 2), icon)
            left += size + 20
        for size in (16, 24, 32):
            icon = draw(size).resize((130, 130), Image.Resampling.NEAREST)
            sheet.paste(icon, (left, top + 95), icon)
            left += 140
    sheet.save(path)


if __name__ == "__main__":
    preview(sys.argv[2]) if sys.argv[1:2] == ["preview"] else write_all()
