"""Draws the built-in icons (128x128 PNG, transparent background) and the wood texture of the signs.

Usage: python3 make_icons.py <output folder>. Needs Pillow and the DejaVu Sans Bold font.
"""
import math, os, random, sys
from PIL import Image, ImageDraw, ImageFont

SS, N = 8, 128
BLACK, WHITE = (20, 20, 20, 255), (255, 255, 255, 255)

def canvas():
    im = Image.new("RGBA", (N * SS, N * SS), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)

def disc(d, r, c):
    m = N / 2
    d.ellipse([(m - r) * SS, (m - r) * SS, (m + r) * SS, (m + r) * SS], fill=c)

def box(d, x0, y0, x1, y1, r, c):
    d.rounded_rectangle([v * SS for v in (x0, y0, x1, y1)], r * SS, fill=c)

def save(im, name):
    im.resize((N, N), Image.LANCZOS).save(os.path.join(sys.argv[1], name))

im, d = canvas()
for r, c in ((60, BLACK), (38, WHITE)): disc(d, r, c)
save(im, "station_minor.png")

im, d = canvas()
for r, c in ((62, BLACK), (48, WHITE), (34, BLACK), (20, WHITE)): disc(d, r, c)
save(im, "station_major.png")

# Front view of a train
im, d = canvas()
box(d, 18, 4, 110, 108, 26, WHITE)
box(d, 24, 10, 104, 102, 21, BLACK)
box(d, 35, 26, 93, 60, 8, WHITE)
for x in (44, 84):
    d.ellipse([(x - 8) * SS, 74 * SS, (x + 8) * SS, 90 * SS], fill=(255, 199, 44, 255))
for a, b in ((38, 22), (90, 106)):
    d.line([(a * SS, 106 * SS), (b * SS, 124 * SS)], fill=WHITE, width=13 * SS)
    d.line([(a * SS, 106 * SS), (b * SS, 124 * SS)], fill=BLACK, width=7 * SS)
save(im, "train.png")

# "You are here" pin: a round head that runs to a point at the bottom middle.
im = Image.new("RGBA", (96 * SS, 128 * SS), (0, 0, 0, 0))
d = ImageDraw.Draw(im)
def pin(grow, c):
    cx, cy, r, tip = 48, 46, 38 + grow, 121 + grow * 1.6
    # Where the straight sides touch the circle.
    a = math.acos(r / (tip - cy))
    pts = [(cx, tip)]
    steps = 60
    for i in range(steps + 1):
        t = math.pi / 2 - a - (2 * math.pi - 2 * a) * i / steps
        pts.append((cx + r * math.cos(t), cy + r * math.sin(t)))
    d.polygon([(x * SS, y * SS) for x, y in pts], fill=c)
pin(4, BLACK)
pin(0, (226, 38, 45, 255))
d.ellipse([(48 - 16) * SS, (46 - 16) * SS, (48 + 16) * SS, (46 + 16) * SS], fill=WHITE)
im.resize((96, 128), Image.LANCZOS).save(os.path.join(sys.argv[1], "here.png"))

im, d = canvas()
disc(d, 63, WHITE)
save(im, "dot.png")

# Points right. Tinted and turned by the game.
im, d = canvas()
d.rectangle([14 * SS, 53 * SS, 80 * SS, 75 * SS], fill=WHITE)
d.polygon([(x * SS, y * SS) for x, y in ((66, 18), (116, 64), (66, 110))], fill=WHITE)
save(im, "arrow.png")

# Wood, 64 pixels per metre, grain upwards. Repeats in both directions.
random.seed(7)
size = 64
wood = Image.new("RGB", (size, size))
streaks = [random.uniform(-1, 1) for _ in range(size)]
streaks = [(streaks[i] + 0.6 * streaks[i - 1]) / 1.2 for i in range(size)]
for x in range(size):
    knots = sorted(random.sample(range(size), 6))
    shades = [random.uniform(-1, 1) for _ in range(7)]
    shades[6] = shades[0]
    for y in range(size):
        part = shades[sum(1 for k in knots if y >= k)]
        v = 1 + 0.11 * streaks[x] + 0.06 * part + 0.025 * random.uniform(-1, 1)
        if x % 16 == 0: v *= 0.72
        wood.putpixel((x, y), tuple(max(0, min(255, int(c * v))) for c in (139, 98, 60)))
wood.save(os.path.join(sys.argv[1], "wood.png"))

# Hammer icons
RED, GREEN, BLUE = (218, 41, 28, 255), (0, 132, 61, 255), (0, 87, 184, 255)
WOOD, DARK = (134, 94, 56, 255), (84, 56, 32, 255)

def font(size): return ImageFont.truetype("DejaVuSans-Bold.ttf", size * SS)
def circle(x, y, r, c): d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], fill=c)

im, d = canvas()
box(d, 58, 76, 70, 124, 2, DARK)
circle(64, 46, 42, DARK)
circle(64, 46, 39, WOOD)
circle(64, 38, 22, RED)
for w in (1, -1):
    d.polygon([(v[0] * SS, v[1] * SS) for v in ((64 + w * 26, 70), (64 + w * 14, 62), (64 + w * 14, 78))], fill=BLACK)
    d.rectangle(sorted([(64 + w * 4) * SS, (64 + w * 15) * SS])[:1] + [67 * SS] + sorted([(64 + w * 4) * SS, (64 + w * 15) * SS])[1:] + [73 * SS], fill=BLACK)
save(im, "piece_line.png")

im, d = canvas()
box(d, 58, 66, 70, 124, 2, DARK)
box(d, 4, 24, 124, 74, 3, DARK)
box(d, 7, 27, 121, 71, 2, WOOD)
box(d, 13, 33, 115, 65, 1, WHITE)
d.text((64 * SS, 49 * SS), "Station", font=font(22), fill=BLACK, anchor="mm")
save(im, "piece_station.png")

im, d = canvas()
box(d, 58, 80, 70, 124, 2, DARK)
circle(64, 46, 42, DARK)
circle(64, 46, 39, WOOD)
for a, b in (((44, 26), (84, 66)), ((84, 26), (44, 66))):
    d.line([a[0] * SS, a[1] * SS, b[0] * SS, b[1] * SS], fill=(190, 30, 24, 255), width=12 * SS)
save(im, "piece_ignore.png")

for token, label in (("05", "0.5x2"), ("1", "1x4"), ("2", "2x8"), ("4", "4x16")):
    im, d = canvas()
    box(d, 3, 24, 125, 64, 2, DARK)
    box(d, 5, 26, 123, 62, 1, WHITE)
    circle(23, 44, 13, BLACK)
    circle(23, 44, 10, BLUE)
    d.text((78 * SS, 44 * SS), "Station", font=font(20), fill=BLACK, anchor="mm")
    d.text((64 * SS, 100 * SS), label, font=font(28), fill=BLACK, anchor="mm", stroke_width=3 * SS, stroke_fill=WHITE)
    save(im, f"piece_plaque{token}.png")

for n in (1, 2, 3, 4):
    im, d = canvas()
    box(d, 3, 8, 125, 72, 2, DARK)
    box(d, 5, 10, 123, 70, 1, WHITE)
    d.text((10 * SS, 19 * SS), "Station", font=font(12), fill=BLACK, anchor="lm")
    d.text((118 * SS, 19 * SS), "9:41", font=font(10), fill=BLACK, anchor="rm")
    d.rectangle([10 * SS, 27 * SS, 118 * SS, 30 * SS], fill=RED)
    for left, way in ((10, -1), (67, 1)):
        circle(left + 7, 41, 7, RED)
        x = left + 7
        d.polygon([(v[0] * SS, v[1] * SS) for v in ((x + way * 5, 41), (x - way * 2, 36), (x - way * 2, 46))], fill=WHITE)
        for k in range(4):
            y = 38 + k * 8
            d.rectangle([(left + 18) * SS, (y - 1.5) * SS, (left + 33) * SS, (y + 1.5) * SS], fill=BLACK)
            d.rectangle([(left + 41) * SS, (y - 1.5) * SS, (left + 50) * SS, (y + 1.5) * SS], fill=BLACK)
            for dot in (35, 38): d.rectangle([(left + dot) * SS, y * SS, (left + dot + 1) * SS, (y + 1) * SS], fill=BLACK)
    d.text((64 * SS, 100 * SS), f"{n}x{2 * n}", font=font(28), fill=BLACK, anchor="mm", stroke_width=3 * SS, stroke_fill=WHITE)
    save(im, f"piece_eta{n}.png")

for n in (2, 4, 8):
    im, d = canvas()
    box(d, 6, 6, 122, 122, 2, DARK)
    box(d, 9, 9, 119, 119, 1, WHITE)
    def path(pts, c):
        d.line([(x * SS, y * SS) for x, y in pts], fill=c, width=8 * SS, joint="curve")
    path([(18, 30), (48, 30), (78, 60), (108, 60)], RED)
    path([(20, 72), (50, 72), (90, 30), (108, 30)], BLUE)
    for x, y in ((63, 45), (30, 72)):
        circle(x, y, 9, BLACK)
        circle(x, y, 5, WHITE)
    d.text((64 * SS, 100 * SS), f"{n}x{n}", font=font(28), fill=BLACK, anchor="mm")
    save(im, f"piece_map{n}.png")

im, d = canvas()
box(d, 47, 4, 81, 124, 1, DARK)
box(d, 49, 6, 79, 122, 0, BLACK)
box(d, 53, 10, 75, 32, 3, WHITE)
d.text((64 * SS, 21 * SS), "R", font=font(19), fill=BLACK, anchor="mm")
for y, c in ((37, RED), (43, (255, 199, 44, 255)), (49, GREEN)):
    d.rectangle([49 * SS, y * SS, 79 * SS - 1, (y + 6) * SS - 1], fill=c)
name = Image.new("RGBA", (62 * SS, 24 * SS), (0, 0, 0, 0))
ImageDraw.Draw(name).text((0, 12 * SS), "Station", font=font(14), fill=WHITE, anchor="lm")
name = name.rotate(-90, expand=True)
im.alpha_composite(name, (52 * SS, 59 * SS))
save(im, "piece_pillar.png")

# The Cart Remote, seen from above
im, d = canvas()
box(d, 41, 2, 87, 126, 9, DARK)
box(d, 43, 4, 85, 124, 8, (38, 38, 42, 255))
d.rounded_rectangle([56 * SS, 1 * SS, 72 * SS, 6 * SS], 2 * SS, fill=(110, 14, 20, 255))
circle(53, 15, 4.5, RED)
for row in range(4):
    for x in (53, 64, 75): box(d, x - 4, 25 + row * 10, x + 4, 31 + row * 10, 2, WHITE)
GREY = (150, 152, 156, 255)
circle(64, 78, 14, GREY)
circle(64, 78, 9, (38, 38, 42, 255))
circle(64, 78, 6, GREY)
for x in (53, 75): box(d, x - 4, 96, x + 4, 110, 3, GREY)
for i, c in enumerate((RED, GREEN, (255, 199, 44, 255), BLUE)): box(d, 48 + i * 8.5, 114, 54 + i * 8.5, 118, 1, c)
save(im.rotate(-35, resample=Image.BICUBIC), "item_remote.png")
