from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[1]
SIZES = [16, 24, 32, 48, 64, 128, 256]


def draw_icon(size: int) -> Image.Image:
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    pad = max(1, size // 16)
    d.rounded_rectangle(
        [pad, pad, size - pad - 1, size - pad - 1],
        radius=max(3, size // 6),
        fill=(18, 18, 18, 255),
        outline=(255, 122, 26, 255),
        width=max(1, size // 18),
    )
    cx, cy = size // 2, size // 2 + size // 18
    shaft_w = max(2, size // 8)
    head = max(4, size // 4)
    top = size // 5
    bottom = size - size // 4
    d.rectangle([cx - shaft_w // 2, top, cx + shaft_w // 2, bottom - head // 2], fill=(255, 122, 26, 255))
    d.polygon(
        [(cx - head, bottom - head), (cx + head, bottom - head), (cx, bottom + head // 3)],
        fill=(255, 186, 92, 255),
    )
    return img


def main() -> None:
    images = [draw_icon(s) for s in SIZES]
    ico = ROOT / "windows" / "SLTDownloader" / "app.ico"
    png = ROOT / "assets" / "icon.png"
    assets = ROOT / "assets"
    assets.mkdir(exist_ok=True)
    images[-1].save(png)
    images[-1].save(ico, sizes=[(s, s) for s in SIZES])
    mipmap = ROOT / "android" / "app" / "src" / "main" / "res" / "mipmap-xxxhdpi"
    mipmap.mkdir(parents=True, exist_ok=True)
    images[-1].resize((192, 192), Image.Resampling.LANCZOS).save(mipmap / "ic_launcher.png")
    print(f"wrote {ico}")
    print(f"wrote {png}")


if __name__ == "__main__":
    main()
