"""Generates the MK Player brand mark: assets/MKPlayer.png (512 px) and a multi-resolution assets/MKPlayer.ico.

Design: rounded square with a blue -> violet cinematic gradient, a bold "MK" monogram, and a small play triangle
cut into the lower-right corner. Small sizes (16/24 px) drop the triangle so the monogram stays legible.
Run: python scripts/make-icon.py
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
FONT = Path(r"C:\Windows\Fonts\segoeuib.ttf")


def mark(size: int) -> Image.Image:
    scale = 4  # supersample for clean edges
    s = size * scale
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    # Gradient background
    grad = Image.new("RGBA", (s, s))
    top, bottom = (58, 140, 255), (142, 76, 255)
    px = grad.load()
    for y in range(s):
        for x in range(s):
            t = (x + y) / (2 * s)
            px[x, y] = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3)) + (255,)
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, s - 1, s - 1), radius=int(s * 0.23), fill=255)
    img.paste(grad, (0, 0), mask)
    draw = ImageDraw.Draw(img)
    small = size <= 24
    font = ImageFont.truetype(str(FONT), int(s * (0.50 if small else 0.44)))
    text = "MK"
    box = draw.textbbox((0, 0), text, font=font)
    w, h = box[2] - box[0], box[3] - box[1]
    x = (s - w) / 2 - box[0]
    y = (s - h) / 2 - box[1] - (0 if small else s * 0.05)
    draw.text((x + s * 0.012, y + s * 0.02), text, font=font, fill=(10, 14, 40, 110))  # soft shadow
    draw.text((x, y), text, font=font, fill=(255, 255, 255, 255))
    if not small:
        # Play triangle under the monogram
        cx, cy, r = s * 0.5, s * 0.80, s * 0.085
        draw.polygon([(cx - r * 0.8, cy - r), (cx - r * 0.8, cy + r), (cx + r * 1.1, cy)], fill=(255, 255, 255, 235))
    return img.resize((size, size), Image.LANCZOS)


def main() -> None:
    assets = ROOT / "assets"
    assets.mkdir(exist_ok=True)
    big = mark(512)
    big.save(assets / "MKPlayer.png")
    sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
    frames = [mark(n) for n in sizes]
    frames[-1].save(assets / "MKPlayer.ico", format="ICO", sizes=[(n, n) for n in sizes], append_images=frames[:-1])
    print("wrote", assets / "MKPlayer.png", assets / "MKPlayer.ico")


if __name__ == "__main__":
    main()
