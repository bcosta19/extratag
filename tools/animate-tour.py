"""Anima o ponteiro sobre as capturas reais e simula o seletor nativo de PDFs."""
import math
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

work, shots, samples = map(Path, sys.argv[1:4])
frames, durations = [], []
cursor = (600, 530)
font = ImageFont.truetype("LiberationSans-Regular.ttf", 21)
bold = ImageFont.truetype("LiberationSans-Bold.ttf", 25)


def render(scene, duration, radius=0):
    frame = scene.copy()
    draw = ImageDraw.Draw(frame)
    x, y = cursor
    if radius:
        draw.ellipse((x-radius, y-radius, x+radius, y+radius), outline="#2787ec", width=3)
    points = [(0, 0), (0, 28), (7, 21), (13, 33), (19, 30), (13, 18), (24, 18)]
    arrow = [(x+dx, y+dy) for dx, dy in points]
    draw.polygon(arrow, fill="#172537")
    draw.line(arrow + [arrow[0]], fill="white", width=2)
    frames.append(frame.quantize(palette=palette, dither=Image.Dither.NONE))
    durations.append(duration)


def move(scene, target, click=True):
    global cursor
    start = cursor
    count = max(5, min(19, round(math.dist(start, target) / 28)))
    for i in range(1, count + 1):
        t = i / count
        t = t*t*(3-2*t)
        cursor = tuple(round(a+(b-a)*t) for a, b in zip(start, target))
        render(scene, 50)
    if click:
        for radius in (7, 13, 20):
            render(scene, 70, radius)


def picker(scene):
    files = sorted(samples.glob("*.pdf"))
    assert len(files) == 6
    panel = scene.copy()
    draw = ImageDraw.Draw(panel)
    draw.rounded_rectangle((263, 243, 920, 688), 12, fill="white", outline="#728598", width=2)
    draw.text((292, 265), "Escolher PDFs", font=bold, fill="#172537")
    draw.text((292, 310), "Arquivos de exemplo", font=font, fill="#566575")
    for i, file in enumerate(files):
        y = 351 + i*43
        draw.text((319, y), file.name, font=font, fill="#172537")
    draw.rounded_rectangle((764, 619, 886, 667), 7, fill="#1269b6")
    draw.text((801, 631), "Abrir", font=font, fill="white")
    move(panel, (452, 365))
    for i, file in enumerate(files):
        y = 351 + i*43
        draw.rectangle((289, y-3, 889, y+34), fill="#deecff")
        draw.text((319, y), file.name, font=font, fill="#172537")
        move(panel, (452, y+13), click=False)
        render(panel, 100)
    render(panel, 650)
    move(panel, (821, 640))


for entry in sys.argv[4:]:
    name, delay = entry.split("=")
    scene = Image.open(work / (name+".png")).convert("RGB")
    # Uma paleta por tela mantém o texto estável enquanto apenas o ponteiro muda.
    palette = scene.quantize(colors=248)
    if name == "importar":
        render(scene, 850)
    targets = []
    for line in (shots / (name+".focus")).read_text().splitlines():
        left, top, right, bottom = map(int, line.split())
        targets.append(((left+right)//2, 112+(top+bottom)//2))
    for i, target in enumerate(targets):
        click = name != "revisado" and not (name == "sugestoes" and i == 1)
        before = scene
        if name in ("transporte", "mercado") and i < 5:
            before = scene.copy()
            with Image.open(shots / f"{name}-{i}.png") as state:
                before.paste(state.convert("RGB"), (0, 112))
        move(before, target, click)
    render(scene, max(950, int(delay)*5))
    if name == "importar":
        picker(scene)

frames[0].save(work / "extratag-tour.gif", save_all=True, append_images=frames[1:],
               duration=durations, loop=0, optimize=False, disposal=1)
