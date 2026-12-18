"""Genera el icono de Play Store de Tinted Showdown (tema "Salpicón").

Why: el proyecto no tenía icono; se arma desde los sprites/fuente ya usados en la UI
(Assets/Resources/UI/Salpicon, Lilita One) para que tienda y juego se vean iguales.
Salidas por variante en docs/store/graphics/<variante>/:
  icon_512.png        -> ficha Play Store (512x512, opaco)
  adaptive_bg_432.png -> capa background del adaptive icon (opaca)
  adaptive_fg_432.png -> capa foreground (transparente; contenido dentro de la zona segura 264 px)
  legacy_512.png      -> icono legacy (= bg + fg, esquinas cuadradas; el launcher recorta)
Uso: python make_icon.py [A|B|C ...]   (sin args = todas)
"""
import os
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", "..", ".."))
SPR = os.path.join(ROOT, "Assets", "Resources", "UI", "Salpicon")
FONT = os.path.join(ROOT, "Assets", "UI", "Fonts", "LilitaOne-Regular.ttf")

# Paleta = SalpiconTheme.cs (no cambiar aquí sin cambiarla allá).
INK = (27, 26, 51, 255)
PAPER = (238, 241, 246, 255)
RED, BLUE, GREEN, YELLOW = (232, 65, 60, 255), (47, 125, 246, 255), (34, 184, 100, 255), (255, 198, 41, 255)

S = 1024  # se dibuja a 1024 y se reduce: bordes más limpios


def load(name):
    return Image.open(os.path.join(SPR, name)).convert("RGBA")


def tint(mask_img, color):
    """Pinta un sprite blanco (máscara en alfa) con un color plano."""
    out = Image.new("RGBA", mask_img.size, color)
    out.putalpha(mask_img.getchannel("A"))
    return out


def outlined(sprite, ink_px, shadow=(0, 0)):
    """Contorno de tinta + sombra dura (look de la UI). Devuelve imagen con margen."""
    pad = ink_px + max(abs(shadow[0]), abs(shadow[1])) + 4
    w, h = sprite.size
    base = Image.new("RGBA", (w + pad * 2, h + pad * 2), (0, 0, 0, 0))
    a = Image.new("L", base.size, 0)
    a.paste(sprite.getchannel("A"), (pad, pad))
    grown = a.filter(ImageFilter.MaxFilter(ink_px * 2 + 1)) if ink_px else a
    ink = Image.new("RGBA", base.size, INK)
    if shadow != (0, 0):
        sh = Image.new("L", base.size, 0)
        sh.paste(grown, shadow)
        base.paste(ink, (0, 0), sh)
    base.paste(ink, (0, 0), grown)
    base.alpha_composite(sprite, (pad, pad))
    return base


def place(canvas, img, cx, cy, size=None, rot=0):
    if size:
        img = img.copy()
        img.thumbnail((size, size), Image.LANCZOS)
    if rot:
        img = img.rotate(rot, expand=True, resample=Image.BICUBIC)
    canvas.alpha_composite(img, (int(cx - img.width / 2), int(cy - img.height / 2)))


def paper_bg(splats):
    """Fondo papel con splats de esquina. splats = [(sprite, color, cx, cy, size, rot)]."""
    bg = Image.new("RGBA", (S, S), PAPER)
    for name, col, cx, cy, size, rot in splats:
        place(bg, tint(load(name), col), cx, cy, size, rot)
    return bg


def text_sprite(txt, size, color):
    font = ImageFont.truetype(FONT, size)
    l, t, r, b = font.getbbox(txt)
    im = Image.new("RGBA", (r - l + 8, b - t + 8), (0, 0, 0, 0))
    ImageDraw.Draw(im).text((4 - l, 4 - t), txt, font=font, fill=color)
    return im


def crosshair_mask(size, ring=0.30, thick=0.075, tick=0.17, dot=0.09):
    """Mira vectorial (aro + 4 marcas + punto) como máscara blanca; nítida a cualquier tamaño.
    Why: icon_weapon.png es de 128 px y escalado a 1024 se veía dentado."""
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    c, r, t = size / 2, ring * size, thick * size
    d.ellipse((c - r - t / 2, c - r - t / 2, c + r + t / 2, c + r + t / 2), outline=(255, 255, 255, 255), width=int(t))
    for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
        a, b = r - tick * size * 0.35, r + tick * size
        x0, y0, x1, y1 = c + dx * a, c + dy * a, c + dx * b, c + dy * b
        d.rectangle((min(x0, x1) - (t / 2 if dy else 0), min(y0, y1) - (t / 2 if dx else 0),
                     max(x0, x1) + (t / 2 if dy else 0), max(y0, y1) + (t / 2 if dx else 0)), fill=(255, 255, 255, 255))
    if dot:
        q = dot * size
        d.ellipse((c - q, c - q, c + q, c + q), fill=(255, 255, 255, 255))
    return im


def body_mask(size):
    """Silueta de jugador (cabeza + hombros) vectorial, misma forma que icon_body.png."""
    im = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    w = (255, 255, 255, 255)
    d.ellipse((size * 0.31, size * 0.06, size * 0.69, size * 0.44), fill=w)
    d.pieslice((size * 0.12, size * 0.52, size * 0.88, size * 1.28), 180, 360, fill=w)
    return im


# ---- Variantes -------------------------------------------------------------
# Zona segura adaptive: círculo de 264/432 del lado -> en 1024 ≈ diámetro 626 centrado.

def variant_A():
    """'TS' en Lilita, cada letra de un color, sobre splat de tinta; esquinas con splats."""
    bg = paper_bg([
        ("splat0.png", RED, 110, 120, 420, 20),
        ("splat1.png", BLUE, 920, 110, 400, -30),
        ("splat2.png", GREEN, 110, 910, 400, 140),
        ("splat3.png", YELLOW, 915, 915, 430, 200),
    ])
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    t = outlined(text_sprite("T", 430, RED), 16, (14, 18))
    s = outlined(text_sprite("S", 430, BLUE), 16, (14, 18))
    place(fg, t, 400, 500, rot=6)
    place(fg, s, 630, 530, rot=-6)
    return bg, fg


def variant_B():
    """Mira (arma) blanca con tinta sobre splat de 4 colores superpuestos."""
    bg = paper_bg([
        ("splat3.png", YELLOW, 150, 150, 330, 0),
        ("splat0.png", GREEN, 880, 880, 330, 90),
    ])
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    for name, col, dx, dy, rot in [("splat0.png", RED, -95, -85, 10), ("splat1.png", BLUE, 95, -80, -20),
                                   ("splat2.png", GREEN, -90, 95, 200), ("splat3.png", YELLOW, 95, 95, 120)]:
        place(fg, outlined(tint(load(name), col), 10), 512 + dx, 512 + dy, 360, rot)
    cross = outlined(crosshair_mask(470), 18, (12, 14))
    place(fg, cross, 512, 512)
    return bg, fg


def variant_C():
    """El duelo: jugador azul dentro de la mira azul (= anotas punto), fondo split rojo/amarillo."""
    bg = Image.new("RGBA", (S, S), PAPER)
    d = ImageDraw.Draw(bg)
    d.polygon([(0, 0), (S, 0), (0, S)], fill=YELLOW)
    d.polygon([(S, 0), (S, S), (0, S)], fill=RED)
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    disc = Image.new("RGBA", (420, 420), (0, 0, 0, 0))
    ImageDraw.Draw(disc).ellipse((0, 0, 419, 419), fill=PAPER)  # fondo limpio dentro del aro
    place(fg, disc, 512, 512)
    place(fg, outlined(tint(crosshair_mask(620, ring=0.34, thick=0.06, tick=0.14, dot=0), BLUE), 14, (10, 12)), 512, 512)
    place(fg, outlined(tint(body_mask(260), BLUE), 14, (10, 12)), 512, 500)
    return bg, fg


VARIANTS = {"A": variant_A, "B": variant_B, "C": variant_C}


# ---- Variantes 2ª ronda (Alejandro pidió "más opciones", 2026-12-16) --------

def quartered(mask_img, colors, angle=45):
    """Rellena una máscara con 4 cuñas de color (los 4 colores del juego) girando desde `angle`."""
    w, h = mask_img.size
    fill = Image.new("RGBA", (w, h), colors[0])
    d = ImageDraw.Draw(fill)
    big = max(w, h) * 2
    for i, col in enumerate(colors):
        d.pieslice((w / 2 - big, h / 2 - big, w / 2 + big, h / 2 + big), angle + i * 90, angle + (i + 1) * 90, fill=col)
    fill.putalpha(mask_img.getchannel("A"))
    return fill


def variant_D():
    """Duelo: dos jugadores enfrentados (rojo vs azul), fondo partido azul/rojo, chispa amarilla al medio."""
    bg = Image.new("RGBA", (S, S), BLUE)
    ImageDraw.Draw(bg).polygon([(S * 0.58, 0), (S, 0), (S, S), (S * 0.42, S)], fill=RED)
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    place(fg, outlined(tint(load("splat0.png"), YELLOW), 12, (8, 10)), 512, 470, 260, 15)
    place(fg, outlined(tint(body_mask(300), RED), 16, (12, 14)), 340, 560)   # rojo sobre azul
    place(fg, outlined(tint(body_mask(300), BLUE), 16, (12, 14)), 690, 560)  # azul sobre rojo
    return bg, fg


def variant_E():
    """Salpicón protagonista: una sola mancha grande partida en los 4 colores, sin texto."""
    bg = Image.new("RGBA", (S, S), PAPER)
    for cx, cy, r in ((150, 170, 22), (880, 820, 30), (840, 160, 16), (190, 860, 18)):
        ImageDraw.Draw(bg).ellipse((cx - r, cy - r, cx + r, cy + r), fill=INK)  # gotitas sueltas
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    splat = load("splat1.png").resize((640, 575), Image.LANCZOS)
    place(fg, outlined(quartered(splat, [RED, BLUE, GREEN, YELLOW], 20), 16, (14, 18)), 512, 512, rot=-10)
    return bg, fg


def brush_sprite(length, width, tip_color):
    """Pincel vectorial horizontal (mango de tinta, virola gris, punta de color) apuntando a la derecha."""
    im = Image.new("RGBA", (length, width), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    hw = width / 2
    d.rounded_rectangle((0, hw - width * 0.22, length * 0.55, hw + width * 0.22), radius=width * 0.22, fill=YELLOW)
    d.rectangle((length * 0.52, hw - width * 0.32, length * 0.68, hw + width * 0.32), fill=(170, 176, 196, 255))
    d.polygon([(length * 0.68, hw - width * 0.42), (length * 0.9, hw - width * 0.36), (length, hw),
               (length * 0.9, hw + width * 0.36), (length * 0.68, hw + width * 0.42)], fill=tip_color)
    return im


def variant_F():
    """Pincel-arma: arco de pintura de 4 bandas (arcoíris del juego) que sale de la punta del pincel."""
    import math
    bg = paper_bg([("splat2.png", YELLOW, 150, 860, 300, 30), ("splat0.png", BLUE, 880, 150, 260, 0)])
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    cx, cy, end = 470, 640, 315  # centro del arco y ángulo final (PIL: grados horarios desde las 3)
    stroke = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(stroke)
    band = 46
    for i, col in enumerate((RED, YELLOW, GREEN, BLUE)):  # de afuera hacia adentro
        r = 270 - i * band
        d.arc((cx - r, cy - r, cx + r, cy + r), 175, end, fill=col, width=band + 1)
    place(fg, outlined(stroke, 14, (10, 12)), 512, 512)
    # pincel: punta tocando el final del arco, mango hacia arriba-derecha
    rm = 270 - 1.5 * band - band / 2
    tx, ty = cx + rm * math.cos(math.radians(end)), cy + rm * math.sin(math.radians(end))
    blen = 320
    ux, uy = math.cos(math.radians(-50)), math.sin(math.radians(-50))  # dirección mango (pantalla)
    place(fg, outlined(brush_sprite(blen, 120, GREEN), 12, (8, 10)), tx + ux * blen / 2, ty + uy * blen / 2, rot=-130)
    return bg, fg


def variant_G():
    """Neón: fondo de tinta, mira con 4 cuartos de color y halo brillante."""
    bg = Image.new("RGBA", (S, S), INK)
    fg = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    cross = quartered(crosshair_mask(640, ring=0.30, thick=0.08, tick=0.16, dot=0.08), [RED, BLUE, GREEN, YELLOW], 45)
    glow = cross.filter(ImageFilter.GaussianBlur(28))
    place(fg, glow, 512, 512)
    place(fg, glow, 512, 512)  # dos pasadas = halo más intenso
    place(fg, cross, 512, 512)
    return bg, fg


VARIANTS.update({"D": variant_D, "E": variant_E, "F": variant_F, "G": variant_G})


def export(key):
    bg, fg = VARIANTS[key]()
    out = os.path.join(HERE, key)
    os.makedirs(out, exist_ok=True)
    full = bg.copy()
    full.alpha_composite(fg)
    full.convert("RGB").convert("RGBA").resize((512, 512), Image.LANCZOS).save(os.path.join(out, "icon_512.png"))
    full.resize((512, 512), Image.LANCZOS).save(os.path.join(out, "legacy_512.png"))
    bg.resize((432, 432), Image.LANCZOS).save(os.path.join(out, "adaptive_bg_432.png"))
    fg.resize((432, 432), Image.LANCZOS).save(os.path.join(out, "adaptive_fg_432.png"))
    return full


if __name__ == "__main__":
    keys = [k.upper() for k in sys.argv[1:]] or list(VARIANTS)
    for k in keys:
        if k not in VARIANTS:
            sys.exit(f"Variante desconocida: {k} (usar {', '.join(VARIANTS)})")
        export(k)
        print("ok", k)
