"""Génère les images de ZeLynk (PNG, ICO, icônes Android) à partir des SVG de assets/brand.

Rendu par Microsoft Edge en mode headless (profil temporaire), assemblage par Pillow.
Usage : python scripts/render-assets.py
"""
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
BRAND = ROOT / "assets" / "brand"
PNG = ROOT / "assets" / "png"
EDGE_CANDIDATES = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
]


def edge() -> str:
    for c in EDGE_CANDIDATES:
        if os.path.exists(c):
            return c
    sys.exit("Microsoft Edge introuvable")


def render(svg: Path, out: Path, w: int, h: int, tmp: Path, pad: float = 0.0, bg: str = "transparent") -> None:
    inner_w, inner_h = int(w * (1 - 2 * pad)), int(h * (1 - 2 * pad))
    html = tmp / "r.html"
    html.write_text(
        f"<!doctype html><html><body style='margin:0;background:{bg};width:{w}px;height:{h}px;"
        f"display:flex;align-items:center;justify-content:center;overflow:hidden'>"
        f"<img src='{svg.as_uri()}' style='width:{inner_w}px;height:{inner_h}px'></body></html>",
        encoding="utf-8",
    )
    shot = tmp / "shot.png"
    if shot.exists():
        shot.unlink()
    subprocess.run(
        [edge(), "--headless=new", "--disable-gpu", "--hide-scrollbars", f"--user-data-dir={tmp / 'profile'}",
         "--default-background-color=00000000", f"--window-size={w},{h}", f"--screenshot={shot}", html.as_uri()],
        check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=60,
    )
    img = Image.open(shot).convert("RGBA").crop((0, 0, w, h))
    out.parent.mkdir(parents=True, exist_ok=True)
    img.save(out)


def main() -> None:
    tmp = Path(tempfile.mkdtemp(prefix="zelynk-assets-"))
    try:
        logo, mark, mono, banner = (BRAND / f"zelynk-{n}.svg" for n in ("logo", "mark", "monochrome", "banner"))
        big = PNG / "zelynk-1024.png"
        render(logo, big, 1024, 1024, tmp)
        src = Image.open(big)
        for s in (16, 24, 32, 48, 64, 128, 256, 512):
            src.resize((s, s), Image.LANCZOS).save(PNG / f"zelynk-{s}.png")
        src.save(ROOT / "assets" / "zelynk.ico", sizes=[(s, s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)])
        render(mark, PNG / "zelynk-mark-512.png", 512, 512, tmp)
        render(banner, PNG / "zelynk-banner.png", 1280, 640, tmp)
        # Écran de démarrage : logo centré sur fond sombre
        splash = Image.new("RGBA", (1080, 1920), (8, 11, 18, 255))
        s = src.resize((420, 420), Image.LANCZOS)
        splash.alpha_composite(s, ((1080 - 420) // 2, (1920 - 420) // 2 - 120))
        splash.save(PNG / "zelynk-splash.png")

        # Android : icône adaptative (avant-plan 108 dp, zone sûre 66 dp, minSdk 26 : pas d'icône bitmap)
        res = ROOT / "apps" / "android" / "app" / "src" / "main" / "res"
        dens = {"mdpi": 1, "hdpi": 1.5, "xhdpi": 2, "xxhdpi": 3, "xxxhdpi": 4}
        fg_big = tmp / "fg.png"
        render(mark, fg_big, 1024, 1024, tmp, pad=0.19)
        mono_big = tmp / "mono.png"
        render(mono, mono_big, 1024, 1024, tmp)
        mono_fg = tmp / "monofg.png"
        render(mono, mono_fg, 1024, 1024, tmp, pad=0.19)
        for d, k in dens.items():
            folder = res / f"mipmap-{d}"
            folder.mkdir(parents=True, exist_ok=True)
            n = int(round(108 * k))
            Image.open(fg_big).resize((n, n), Image.LANCZOS).save(folder / "ic_launcher_foreground.png")
            Image.open(mono_fg).resize((n, n), Image.LANCZOS).save(folder / "ic_launcher_monochrome.png")
        # Icône de notification (silhouette blanche) : fournie avec les visuels, l'app n'envoie pas de notification.
        Image.open(mono_big).resize((96, 96), Image.LANCZOS).save(PNG / "zelynk-notification-96.png")
        src.resize((512, 512), Image.LANCZOS).save(ROOT / "apps" / "android" / "store-icon-512.png")
        print("Images générées dans", PNG)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == "__main__":
    main()
