#!/usr/bin/env python3
"""Generates the prototype's placeholder pixel art.

Everything here is drawn procedurally by this script, so the output is
original and released under CC0 (see game/assets/sprites/LICENSE.md).

Style guide: 64 x 64 character frames, 32 x 32 tiles, light from the top
left, dark 1 px outline around every character.

Usage:  python3 tools/generate_placeholder_art.py
Needs:  Pillow  (pip install pillow)
"""
from pathlib import Path
import random

from PIL import Image

OUT = Path(__file__).resolve().parent.parent / "game" / "assets" / "sprites"
F = 64  # frame size

OUTLINE = (20, 12, 28, 255)
SKIN = (238, 195, 154)
HAIR = (102, 57, 49)
BOOT = (69, 40, 60)
BELT = (143, 86, 59)
STEEL = (203, 219, 252)
HILT = (223, 113, 38)

# Tunic colours, one per player slot (host is slot 0).
TUNICS = [
    (91, 110, 225),   # blue
    (172, 50, 50),    # red
    (106, 190, 48),   # green
    (215, 123, 186),  # pink
    (223, 113, 38),   # orange
    (118, 66, 138),   # purple
]


def shade(c, f):
    """Lighten (f > 1) or darken (f < 1) an RGB colour."""
    return tuple(max(0, min(255, int(v * f))) for v in c[:3]) + (255,)


class Canvas:
    def __init__(self, w, h):
        self.img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        self.px = self.img.load()
        self.w, self.h = w, h

    def put(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[x, y] = c if len(c) == 4 else c + (255,)

    def rect(self, x0, y0, x1, y1, base, lit=True):
        """Filled rect, inclusive, shaded with light from the top left."""
        for y in range(y0, y1 + 1):
            for x in range(x0, x1 + 1):
                c = base
                if lit:
                    rx = (x - x0) / max(1, x1 - x0)
                    ry = (y - y0) / max(1, y1 - y0)
                    if rx < 0.25 and ry < 0.6:
                        c = shade(base, 1.18)
                    elif rx > 0.72 or ry > 0.85:
                        c = shade(base, 0.78)
                self.put(x, y, c)

    def ellipse(self, cx, cy, rx, ry, base, lit=True, top_only=None):
        for y in range(int(cy - ry), int(cy + ry) + 1):
            for x in range(int(cx - rx), int(cx + rx) + 1):
                dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
                if dx * dx + dy * dy > 1:
                    continue
                if top_only is not None and y > top_only:
                    continue
                c = base
                if lit:
                    if dx < -0.35 and dy < 0.2:
                        c = shade(base, 1.15)
                    elif dx > 0.45 or dy > 0.65:
                        c = shade(base, 0.8)
                self.put(x, y, c)

    def outline(self):
        """Adds a 1 px dark outline around every opaque shape."""
        src = self.img.copy().load()
        for y in range(self.h):
            for x in range(self.w):
                if src[x, y][3] != 0:
                    continue
                for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                    nx, ny = x + dx, y + dy
                    if 0 <= nx < self.w and 0 <= ny < self.h and src[nx, ny][3] == 255:
                        self.px[x, y] = OUTLINE
                        break

    def shadow(self, cx, cy, rx, ry):
        """Soft ground shadow, drawn under existing pixels only."""
        for y in range(cy - ry, cy + ry + 1):
            for x in range(cx - rx, cx + rx + 1):
                dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
                if dx * dx + dy * dy <= 1 and self.px[x, y][3] == 0:
                    self.px[x, y] = (20, 12, 28, 90)


def sword(c, x, y, dx, dy, length):
    """A short sword from (x, y) pointing along (dx, dy)."""
    for i in range(length):
        c.put(x + dx * i, y + dy * i, STEEL)
        c.put(x + dx * i + (1 if dy else 0), y + dy * i + (1 if dx else 0), shade(STEEL, 0.75))
    # cross guard
    if dx:
        for k in (-2, -1, 0, 1, 2):
            c.put(x, y + k, HILT)
    else:
        for k in (-2, -1, 0, 1, 2):
            c.put(x + k, y, HILT)


def hair_head(c, cx, cy, rx, ry, fringe_y, back_x):
    """Paints hair over the skull ellipse: everything above fringe_y and behind back_x."""
    for y in range(int(cy - ry), int(cy + ry) + 1):
        for x in range(int(cx - rx), int(cx + rx) + 1):
            dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            if dx * dx + dy * dy > 1:
                continue
            if y <= fringe_y or x < back_x or (x < back_x + 2 and y < cy + 4):
                c.put(x, y, shade(HAIR, 1.15) if dx < -0.35 and dy < 0.2 else shade(HAIR, 0.8) if dy > 0.65 else HAIR)


def draw_hero(tunic, facing, pose):
    """facing: 'down' | 'up' | 'side' (faces right). pose: idle | walkA | walkB | attack."""
    c = Canvas(F, F)
    leg_l = leg_r = 0
    if pose == "walkA":
        leg_l, leg_r = -2, 1
    elif pose == "walkB":
        leg_l, leg_r = 1, -2
    bob = -1 if pose in ("walkA", "walkB") else 0

    # legs + boots
    if facing == "side":
        c.rect(28 + leg_l, 46, 31 + leg_l, 57, BOOT)
        c.rect(33 + leg_r, 46, 36 + leg_r, 57, shade(BOOT, 0.85))
    else:
        c.rect(26, 46, 30, 57 + min(0, leg_l), BOOT)
        c.rect(34, 46, 38, 57 + min(0, leg_r), BOOT)

    # body
    c.rect(22, 31 + bob, 42, 48 + bob, tunic)
    c.rect(22, 44 + bob, 42, 45 + bob, BELT, lit=False)
    c.put(32, 44 + bob, (251, 242, 54))
    c.put(32, 45 + bob, (251, 242, 54))

    # arms
    attack = pose == "attack"
    if facing == "side":
        if attack:
            c.rect(36, 33 + bob, 48, 37 + bob, tunic)
            c.rect(49, 33 + bob, 51, 37 + bob, SKIN)
            sword(c, 52, 35 + bob, 1, 0, 11)
        else:
            c.rect(30, 33 + bob, 35, 44 + bob, shade(tunic, 0.9))
            c.rect(30, 45 + bob, 35, 47 + bob, SKIN)
            sword(c, 35, 46 + bob, 1, 1, 9)
    else:
        c.rect(17, 32 + bob, 21, 43 + bob, tunic)
        c.rect(17, 44 + bob, 21, 46 + bob, SKIN)
        if attack and facing == "down":
            c.rect(43, 32 + bob, 47, 40 + bob, tunic)
            c.rect(43, 41 + bob, 47, 43 + bob, SKIN)
            sword(c, 45, 44 + bob, 0, 1, 14)
        elif attack and facing == "up":
            c.rect(43, 26 + bob, 47, 34 + bob, tunic)
            c.rect(43, 23 + bob, 47, 25 + bob, SKIN)
            sword(c, 45, 22 + bob, 0, -1, 14)
        else:
            c.rect(43, 32 + bob, 47, 43 + bob, tunic)
            c.rect(43, 44 + bob, 47, 46 + bob, SKIN)
            sword(c, 45, 46 + bob, 0, 1, 9)

    # head
    hy = 21 + bob
    if facing == "down":
        c.ellipse(32, hy, 12, 11, SKIN)
        c.ellipse(32, hy - 2, 13, 10, HAIR, top_only=hy - 4)
        c.rect(20, hy - 4, 22, hy + 4, HAIR)
        c.rect(42, hy - 4, 44, hy + 4, HAIR)
        for ex in (27, 36):
            c.rect(ex, hy + 1, ex + 1, hy + 3, OUTLINE, lit=False)
            c.put(ex, hy + 1, (255, 255, 255, 255))
        c.put(25, hy + 5, shade(SKIN, 0.88))
        c.put(39, hy + 5, shade(SKIN, 0.88))
    elif facing == "up":
        c.ellipse(32, hy, 12, 11, SKIN)
        c.ellipse(32, hy, 13, 11, HAIR, top_only=hy + 7)
    else:
        # Same skull for skin and hair so the hair sits exactly on the head:
        # hair covers the top and the back half, the face shows at the front.
        c.ellipse(33, hy, 12, 11, SKIN)
        hair_head(c, 33, hy, 12, 11, fringe_y=hy - 3, back_x=31)
        c.rect(38, hy + 1, 39, hy + 3, OUTLINE, lit=False)
        c.put(38, hy + 1, (255, 255, 255, 255))
        c.put(45, hy + 2, shade(SKIN, 0.85))

    c.outline()
    c.shadow(32, 59, 13, 3)
    return c.img


def build_hero_sheet(tunic):
    sheet = Image.new("RGBA", (F * 4, F * 3), (0, 0, 0, 0))
    for row, facing in enumerate(("down", "up", "side")):
        for col, pose in enumerate(("idle", "walkA", "walkB", "attack")):
            sheet.paste(draw_hero(tunic, facing, pose), (col * F, row * F))
    return sheet


def draw_dummy(state):
    """state: idle | hit | broken."""
    c = Canvas(F, F)
    wood = (143, 86, 59)
    straw = (217, 160, 102)
    rope = (102, 57, 49)
    if state == "broken":
        c.rect(30, 48, 34, 57, wood)
        rnd = random.Random(3)
        for _ in range(140):
            x = 32 + int(rnd.gauss(0, 8))
            y = 56 + int(rnd.gauss(0, 2))
            c.put(x, y, shade(straw, rnd.uniform(0.75, 1.15)))
        c.outline()
        c.shadow(32, 59, 14, 3)
        return c.img

    lean = 2 if state == "hit" else 0
    c.rect(30, 40, 34, 57, wood)               # post
    c.rect(14 + lean, 30, 50 + lean, 34, wood)  # arms bar
    c.ellipse(32 + lean, 36, 11, 12, straw)     # straw body
    c.ellipse(32 + lean, 16, 8, 8, straw)       # head sack
    c.rect(31 + lean, 24, 33 + lean, 26, rope, lit=False)  # neck tie
    # rope cross on the body
    for i in range(-8, 9):
        c.put(32 + lean + i, 36 + i, rope)
        c.put(32 + lean + i, 36 - i, rope)
    # target on the head
    c.ellipse(32 + lean, 16, 4, 4, (172, 50, 50), lit=False)
    c.ellipse(32 + lean, 16, 2, 2, (238, 238, 238), lit=False)
    if state == "hit":
        # little straw bits flying off
        for x, y in ((48, 20), (51, 26), (46, 14), (53, 18)):
            c.put(x, y, straw)
    c.outline()
    c.shadow(32, 59, 12, 3)
    return c.img


def build_dummy_sheet():
    sheet = Image.new("RGBA", (F * 3, F), (0, 0, 0, 0))
    for i, s in enumerate(("idle", "hit", "broken")):
        sheet.paste(draw_dummy(s), (i * F, 0))
    return sheet


def build_floor_tile():
    """32 x 32 seamless grass tile."""
    rnd = random.Random(42)
    base = (75, 105, 47)
    img = Image.new("RGBA", (32, 32))
    px = img.load()
    for y in range(32):
        for x in range(32):
            r = rnd.random()
            c = base
            if r < 0.18:
                c = shade(base, 0.85)
            elif r < 0.30:
                c = shade(base, 1.12)
            px[x, y] = c[:3] + (255,)
    # a few grass tufts and flowers
    for _ in range(5):
        x, y = rnd.randrange(32), rnd.randrange(32)
        for dx, dy in ((0, 0), (-1, 1), (1, 1)):
            px[(x + dx) % 32, (y + dy) % 32] = shade(base, 1.35)
    for _ in range(2):
        x, y = rnd.randrange(32), rnd.randrange(32)
        px[x, y] = (251, 242, 54, 255)
    return img


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    for i, tunic in enumerate(TUNICS):
        build_hero_sheet(tunic).save(OUT / f"hero_{i}.png")
    build_dummy_sheet().save(OUT / "training_dummy.png")
    build_floor_tile().save(OUT / "floor_grass.png")
    # Big preview for humans (not used by the game).
    preview = Image.new("RGBA", (F * 4, F * 4), (40, 52, 70, 255))
    preview.alpha_composite(build_hero_sheet(TUNICS[0]), (0, 0))
    preview.alpha_composite(build_dummy_sheet(), (0, F * 3))
    preview.resize((F * 4 * 3, F * 4 * 3), Image.NEAREST).save(OUT.parent / "preview.png")
    print(f"Wrote sprites to {OUT}")


if __name__ == "__main__":
    main()
