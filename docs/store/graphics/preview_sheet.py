"""Hoja comparativa de variantes: 512, recorte circular de launcher (adaptive) y tira a 48 px.
Uso: python preview_sheet.py SALIDA.png D E F G"""
import sys
from PIL import Image, ImageDraw

out, ks = sys.argv[1], sys.argv[2:]
CW = 540
W = Image.new("RGBA", (len(ks) * CW + 20, 1000), (60, 60, 70, 255))
d = ImageDraw.Draw(W)
for i, k in enumerate(ks):
    x = i * CW + 20
    W.alpha_composite(Image.open(f"{k}/icon_512.png"), (x, 20))
    d.text((x, 540), f"{k}: 512 / launcher circular", fill="white")
    c = Image.open(f"{k}/adaptive_bg_432.png").copy()
    c.alpha_composite(Image.open(f"{k}/adaptive_fg_432.png"))
    # el launcher muestra los 72 dp centrales de 108 (288 de 432 px)
    crop = c.crop((72, 72, 360, 360)).resize((220, 220), Image.LANCZOS)
    m = Image.new("L", (220, 220), 0)
    ImageDraw.Draw(m).ellipse((0, 0, 219, 219), fill=255)
    W.paste(crop, (x + 140, 560), m)
# tira 48 px sobre fondo claro y oscuro (así se ve en la tienda / cajón de apps)
y0 = 820
d.text((20, y0 - 22), "48 px", fill="white")
for j, bgc in enumerate([(240, 240, 240, 255), (30, 30, 40, 255)]):
    d.rectangle((20, y0 + j * 80, 20 + len(ks) * 80 + 20, y0 + j * 80 + 70), fill=bgc)
    for i, k in enumerate(ks):
        W.alpha_composite(Image.open(f"{k}/icon_512.png").resize((48, 48), Image.LANCZOS), (40 + i * 80, y0 + j * 80 + 11))
for i, k in enumerate(ks):
    d.text((58 + i * 80, y0 + 160), k, fill="white")
W.save(out)
