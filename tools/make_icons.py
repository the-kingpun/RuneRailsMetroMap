"""Draws the built-in icons (128x128 PNG, transparent background)."""
import os, sys
from PIL import Image, ImageDraw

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

# Hammer icons
RED, GREEN, BLUE = (218, 41, 28, 255), (0, 132, 61, 255), (0, 87, 184, 255)
WOOD, DARK = (134, 94, 56, 255), (84, 56, 32, 255)

im, d = canvas()
box(d, 58, 50, 70, 122, 2, WOOD)
d.ellipse([26 * SS, 6 * SS, 102 * SS, 82 * SS], fill=DARK)
d.pieslice([34 * SS, 14 * SS, 94 * SS, 74 * SS], 150, 270, fill=RED)
d.pieslice([34 * SS, 14 * SS, 94 * SS, 74 * SS], 270, 390, fill=GREEN)
d.pieslice([34 * SS, 14 * SS, 94 * SS, 74 * SS], 30, 150, fill=BLUE)
save(im, "piece_line.png")

im, d = canvas()
box(d, 58, 60, 70, 122, 2, WOOD)
for r, c in ((40, BLACK), (31, WHITE), (22, BLACK), (13, WHITE)):
    d.ellipse([(64 - r) * SS, (44 - r) * SS, (64 + r) * SS, (44 + r) * SS], fill=c)
box(d, 24, 86, 104, 106, 3, WOOD)
box(d, 28, 90, 100, 102, 2, WHITE)
save(im, "piece_station.png")

im, d = canvas()
box(d, 8, 8, 120, 120, 4, DARK)
box(d, 16, 16, 112, 112, 2, WHITE)
def path(pts, c):
    pts = [(x * SS, y * SS) for x, y in pts]
    d.line(pts, fill=c, width=8 * SS, joint="curve")
path([(16, 40), (50, 40), (84, 74), (84, 112)], RED)
path([(28, 112), (28, 80), (66, 42), (112, 42)], BLUE)
for x, y in ((58, 49), (84, 88), (28, 92)):
    for r, c in ((9, BLACK), (5, WHITE)):
        d.ellipse([(x - r) * SS, (y - r) * SS, (x + r) * SS, (y + r) * SS], fill=c)
save(im, "piece_map.png")
