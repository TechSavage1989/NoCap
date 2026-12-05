"""Draws the NoCap icon (flat, no gradients) and writes assets/NoCap.png and assets/NoCap.ico.

Usage: python3 scripts/generate_icon.py
Needs Pillow. Each size is drawn at 8x and downsampled; 16-24 px use a simpler drawing.
"""
from pathlib import Path
from PIL import Image, ImageDraw

NAVY = (7, 31, 67, 255)        # tile, same navy as the other TechSavage1989 app icons
CYAN = (8, 185, 242, 255)      # border and selection
WHITE = (255, 255, 255, 255)   # viewfinder corners
ORANGE = (255, 139, 23, 255)   # annotation arrow
ROOT = Path(__file__).resolve().parents[1]


def draw(size: int) -> Image.Image:
    s = 8 * size
    u = s / 256.0
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    simple = size <= 24
    # Tile with cyan border.
    border = (14 if simple else 9) * u
    d.rounded_rectangle([4 * u, 4 * u, 252 * u, 252 * u], radius=40 * u, fill=CYAN)
    d.rounded_rectangle([4 * u + border, 4 * u + border, 252 * u - border, 252 * u - border],
                        radius=40 * u - border * 0.7, fill=NAVY)
    # Viewfinder corners.
    w = (22 if simple else 14) * u
    a, b = 52 * u, 204 * u
    arm = (58 if simple else 46) * u
    for (x, y, dx, dy) in [(a, a, 1, 1), (b, a, -1, 1), (a, b, 1, -1), (b, b, -1, -1)]:
        d.rectangle([min(x, x + dx * arm), min(y, y + dy * w), max(x, x + dx * arm), max(y, y + dy * w)], fill=WHITE)
        d.rectangle([min(x, x + dx * w), min(y, y + dy * arm), max(x, x + dx * w), max(y, y + dy * arm)], fill=WHITE)
    if simple:
        d.rectangle([98 * u, 98 * u, 158 * u, 158 * u], fill=CYAN)
    else:
        # Selected region (cyan) with an orange annotation arrow pointing at it.
        d.rectangle([92 * u, 96 * u, 170 * u, 160 * u], outline=CYAN, width=int(12 * u))
        d.line([150 * u, 186 * u, 118 * u, 140 * u], fill=ORANGE, width=int(14 * u))
        d.polygon([(104 * u, 120 * u), (140 * u, 134 * u), (116 * u, 156 * u)], fill=ORANGE)
    return im.resize((size, size), Image.LANCZOS)


def main() -> None:
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    images = [draw(n) for n in sizes]
    (ROOT / "assets").mkdir(exist_ok=True)
    images[-1].save(ROOT / "assets" / "NoCap.png")
    images[-1].save(ROOT / "assets" / "NoCap.ico", sizes=[(n, n) for n in sizes], append_images=images[:-1])
    print("wrote assets/NoCap.png and assets/NoCap.ico", sizes)


if __name__ == "__main__":
    main()
