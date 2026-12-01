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

# Accent colours, one per player slot (host is slot 0).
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


def hair_head(c, cx, cy, rx, ry, fringe_y, back_x, color=HAIR):
    """Paints hair (or a hood) over the skull ellipse: everything above fringe_y and behind back_x."""
    for y in range(int(cy - ry), int(cy + ry) + 1):
        for x in range(int(cx - rx), int(cx + rx) + 1):
            dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
            if dx * dx + dy * dy > 1:
                continue
            if y <= fringe_y or x < back_x or (x < back_x + 2 and y < cy + 4):
                c.put(x, y, shade(color, 1.15) if dx < -0.35 and dy < 0.2 else shade(color, 0.8) if dy > 0.65 else color)


# ---------------------------------------------------------------- classes
#
# Each class has its own body, headgear and weapon. The player colour is an
# accent (tabard, scarf or robe trim) so friends of the same class still look
# different.

ARMOR = (155, 173, 183)
WOOD = (143, 86, 59)
DARK_WOOD = (102, 57, 49)
LEATHER = (118, 84, 58)
RANGER_GREEN = (55, 120, 72)
HOOD_GREEN = (75, 140, 80)
ROBE = (63, 63, 116)
HAT = (50, 50, 96)
GOLD = (251, 242, 54)
FLAME = (255, 155, 61)
FLAME_CORE = (255, 236, 150)
STRING = (230, 230, 210)


def shield(c, x0, y0, x1, y1, accent):
    """A kite shield: steel rim, painted face, small emblem."""
    c.rect(x0, y0, x1, y1, ARMOR)
    c.rect(x0 + 1, y0 + 1, x1 - 1, y1 - 2, accent)
    mx = (x0 + x1) // 2
    my = (y0 + y1) // 2
    for k in range(-2, 3):
        c.put(mx, my + k, GOLD)
        c.put(mx + k, my - 1, GOLD)
    # pointed bottom
    c.put(mx, y1 + 1, ARMOR)
    c.rect(mx - 1, y1, mx + 1, y1, ARMOR, lit=False)


def bow_vertical(c, x, y0, y1, facing_right=True, drawn=False):
    """A bow standing upright; the belly bulges to the front. Drawn: string pulled back with an arrow."""
    h = y1 - y0
    for i in range(h + 1):
        t = i / h
        bulge = int(round(4 * (1 - (2 * t - 1) ** 2)))
        bx = x + (bulge if facing_right else -bulge)
        c.put(bx, y0 + i, WOOD)
        c.put(bx + (1 if facing_right else -1), y0 + i, DARK_WOOD)
    mid = (y0 + y1) // 2
    pull = -6 if drawn else 0
    sx = x + (pull if facing_right else -pull)
    for i in range(h + 1):
        y = y0 + i
        t = abs(y - mid) / (h / 2)
        c.put(int(round(sx + (x - sx) * t)), y, STRING)
    if drawn:
        d = 1 if facing_right else -1
        for k in range(15):
            c.put(sx + d * k, mid, WOOD)
        c.put(sx + d * 15, mid, STEEL)
        c.put(sx + d * 16, mid, STEEL)
        c.put(sx + d * 15, mid - 1, STEEL)
        c.put(sx + d * 15, mid + 1, STEEL)
        c.put(sx, mid - 1, (217, 87, 99))
        c.put(sx, mid + 1, (217, 87, 99))


def bow_horizontal(c, y, x0, x1, facing_down=True, drawn=False):
    """A bow held flat in front (facing down or up)."""
    w = x1 - x0
    d = 1 if facing_down else -1
    for i in range(w + 1):
        t = i / w
        bulge = int(round(3 * (1 - (2 * t - 1) ** 2)))
        c.put(x0 + i, y + d * bulge, WOOD)
        c.put(x0 + i, y + d * bulge + d, DARK_WOOD)
    mid = (x0 + x1) // 2
    sy = y - d * (5 if drawn else 0)
    for i in range(w + 1):
        x = x0 + i
        t = abs(x - mid) / (w / 2)
        c.put(x, int(round(sy + (y - sy) * t)), STRING)
    if drawn:
        for k in range(14):
            c.put(mid, sy + d * k, WOOD)
        for k in (13, 14, 15):
            c.put(mid, sy + d * k, STEEL)
        c.put(mid - 1, sy + d * 13, STEEL)
        c.put(mid + 1, sy + d * 13, STEEL)


def quiver(c, x0, y0, x1, y1):
    c.rect(x0, y0, x1, y1, LEATHER)
    for i, col in enumerate(((217, 87, 99), (238, 238, 238), (217, 87, 99))):
        c.put(x0 + i, y0 - 1, col)
        c.put(x0 + i, y0 - 2, col)


def staff(c, x, y_top, y_bottom, glow=False):
    """A wooden staff with a burning orb on top."""
    c.rect(x, y_top + 3, x + 1, y_bottom, WOOD)
    r = 4 if glow else 3
    c.ellipse(x + 1, y_top, r, r, FLAME)
    c.ellipse(x + 1, y_top, r - 2, r - 2, FLAME_CORE, lit=False)


def staff_horizontal(c, y, x_back, x_tip, glow=False):
    lo, hi = sorted((x_back, x_tip))
    c.rect(lo, y, hi, y + 1, WOOD)
    r = 4 if glow else 3
    c.ellipse(x_tip, y, r, r, FLAME)
    c.ellipse(x_tip, y, r - 2, r - 2, FLAME_CORE, lit=False)


def legs(c, facing, leg_l, leg_r, color=BOOT):
    if facing == "side":
        c.rect(28 + leg_l, 46, 31 + leg_l, 57, color)
        c.rect(33 + leg_r, 46, 36 + leg_r, 57, shade(color, 0.85))
    else:
        c.rect(26, 46, 30, 57 + min(0, leg_l), color)
        c.rect(34, 46, 38, 57 + min(0, leg_r), color)


def face(c, facing, hy):
    """Eyes on a skin ellipse that is already drawn."""
    if facing == "down":
        for ex in (27, 36):
            c.rect(ex, hy + 1, ex + 1, hy + 3, OUTLINE, lit=False)
            c.put(ex, hy + 1, (255, 255, 255, 255))
    elif facing == "side":
        c.rect(38, hy + 1, 39, hy + 3, OUTLINE, lit=False)
        c.put(38, hy + 1, (255, 255, 255, 255))


def draw_guardian(accent, facing, pose, leg_l, leg_r, bob):
    c = Canvas(F, F)
    attack = pose == "attack"
    hy = 21 + bob

    if facing == "up":  # shield on the back
        legs(c, facing, leg_l, leg_r, shade(ARMOR, 0.7))
        c.rect(21, 30 + bob, 43, 48 + bob, ARMOR)
        shield(c, 25, 31 + bob, 39, 45 + bob, accent)
    else:
        legs(c, facing, leg_l, leg_r, shade(ARMOR, 0.7))
        c.rect(21, 30 + bob, 43, 48 + bob, ARMOR)
        c.rect(29, 31 + bob, 35, 48 + bob, accent)  # tabard
        c.rect(21, 44 + bob, 43, 45 + bob, BELT, lit=False)

    if facing == "side":
        if attack:
            c.rect(36, 33 + bob, 48, 37 + bob, ARMOR)
            sword(c, 50, 35 + bob, 1, 0, 12)
            shield(c, 24, 32 + bob, 30, 46 + bob, accent)
        else:
            sword(c, 30, 46 + bob, 1, 1, 9)
            shield(c, 40, 31 + bob, 47, 47 + bob, accent)
    elif facing == "down":
        shield(c, 11, 31 + bob, 22, 46 + bob, accent)
        if attack:
            c.rect(43, 32 + bob, 47, 42 + bob, ARMOR)
            sword(c, 45, 44 + bob, 0, 1, 15)
        else:
            c.rect(43, 32 + bob, 47, 43 + bob, ARMOR)
            sword(c, 45, 46 + bob, 0, 1, 9)
    else:  # up
        c.rect(17, 32 + bob, 21, 43 + bob, ARMOR)
        if attack:
            c.rect(43, 26 + bob, 47, 34 + bob, ARMOR)
            sword(c, 45, 22 + bob, 0, -1, 15)
        else:
            c.rect(43, 32 + bob, 47, 43 + bob, ARMOR)
            sword(c, 45, 46 + bob, 0, 1, 9)

    # Helmet with a crest in the player colour.
    if facing == "down":
        c.ellipse(32, hy, 12, 11, SKIN)
        c.ellipse(32, hy - 1, 13, 11, ARMOR, top_only=hy - 2)
        c.rect(19, hy - 2, 22, hy + 6, ARMOR)
        c.rect(42, hy - 2, 45, hy + 6, ARMOR)
        c.rect(31, hy - 13, 33, hy - 9, accent)
        face(c, facing, hy)
    elif facing == "up":
        c.ellipse(32, hy, 13, 11, ARMOR)
        c.rect(31, hy - 13, 33, hy - 9, accent)
    else:
        c.ellipse(33, hy, 12, 11, SKIN)
        hair_head(c, 33, hy, 12, 11, fringe_y=hy - 2, back_x=30, color=ARMOR)
        c.rect(30, hy - 13, 33, hy - 10, accent)
        face(c, facing, hy)

    c.outline()
    c.shadow(32, 59, 13, 3)
    return c.img


def draw_ranger(accent, facing, pose, leg_l, leg_r, bob):
    c = Canvas(F, F)
    attack = pose == "attack"
    hy = 21 + bob

    if facing == "down":
        quiver(c, 40, 26 + bob, 43, 38 + bob)  # peeks over the shoulder
    legs(c, facing, leg_l, leg_r, LEATHER)
    c.rect(22, 31 + bob, 42, 48 + bob, RANGER_GREEN)
    c.rect(22, 44 + bob, 42, 45 + bob, BELT, lit=False)
    c.rect(24, 30 + bob, 40, 32 + bob, accent)  # scarf

    if facing == "side":
        quiver(c, 20, 30 + bob, 24, 42 + bob)
        if attack:
            c.rect(36, 33 + bob, 46, 37 + bob, RANGER_GREEN)
            bow_vertical(c, 48, 24 + bob, 48 + bob, facing_right=True, drawn=True)
        else:
            c.rect(30, 33 + bob, 35, 44 + bob, shade(RANGER_GREEN, 0.9))
            c.rect(30, 45 + bob, 35, 47 + bob, SKIN)
            bow_vertical(c, 37, 28 + bob, 52 + bob, facing_right=True)
    elif facing == "down":
        c.rect(17, 32 + bob, 21, 43 + bob, RANGER_GREEN)
        c.rect(17, 44 + bob, 21, 46 + bob, SKIN)
        if attack:
            c.rect(43, 32 + bob, 47, 40 + bob, RANGER_GREEN)
            bow_horizontal(c, 46 + bob, 20, 44, facing_down=True, drawn=True)
        else:
            c.rect(43, 32 + bob, 47, 43 + bob, RANGER_GREEN)
            c.rect(43, 44 + bob, 47, 46 + bob, SKIN)
            bow_vertical(c, 48, 28 + bob, 52 + bob, facing_right=True)
    else:  # up
        c.rect(17, 32 + bob, 21, 43 + bob, RANGER_GREEN)
        c.rect(43, 32 + bob, 47, 43 + bob, RANGER_GREEN)
        quiver(c, 33, 27 + bob, 37, 42 + bob)
        if not attack:
            bow_vertical(c, 16, 28 + bob, 52 + bob, facing_right=False)

    # Hood.
    if facing == "down":
        c.ellipse(32, hy, 12, 11, SKIN)
        c.ellipse(32, hy - 1, 14, 12, HOOD_GREEN, top_only=hy - 3)
        c.rect(18, hy - 3, 22, hy + 8, HOOD_GREEN)
        c.rect(42, hy - 3, 46, hy + 8, HOOD_GREEN)
        face(c, facing, hy)
    elif facing == "up":
        c.ellipse(32, hy, 14, 12, HOOD_GREEN)
        c.rect(30, hy + 9, 34, hy + 12, HOOD_GREEN)
        if attack:  # bow raised above the head, in front of the hood
            bow_horizontal(c, 12 + bob, 20, 44, facing_down=False, drawn=True)
    else:
        c.ellipse(33, hy, 12, 11, SKIN)
        hair_head(c, 33, hy, 13, 12, fringe_y=hy - 3, back_x=32, color=HOOD_GREEN)
        c.rect(19, hy + 2, 23, hy + 9, HOOD_GREEN)
        face(c, facing, hy)

    c.outline()
    c.shadow(32, 59, 13, 3)
    return c.img


def draw_mystic(accent, facing, pose, leg_l, leg_r, bob):
    c = Canvas(F, F)
    attack = pose == "attack"
    hy = 23 + bob

    # Long robe hides the legs; only the shoe tips move.
    if facing == "side":
        c.rect(28 + leg_l, 55, 32 + leg_l, 57, BOOT)
        c.rect(33 + leg_r, 55, 37 + leg_r, 57, shade(BOOT, 0.85))
    else:
        c.rect(25, 55, 30, 57 + min(0, leg_l), BOOT)
        c.rect(34, 55, 39, 57 + min(0, leg_r), BOOT)
    c.rect(22, 32 + bob, 42, 55, ROBE)
    c.rect(22, 53, 42, 55, accent, lit=False)  # hem
    c.rect(30, 32 + bob, 34, 53, shade(accent, 0.9))  # front trim
    c.rect(22, 44 + bob, 42, 45 + bob, GOLD, lit=False)  # sash

    if facing == "side":
        if attack:
            c.rect(36, 34 + bob, 45, 38 + bob, ROBE)
            staff_horizontal(c, 36 + bob, 30, 55, glow=True)
        else:
            c.rect(31, 34 + bob, 36, 45 + bob, shade(ROBE, 0.9))
            c.rect(37, 41 + bob, 39, 43 + bob, SKIN)
            staff(c, 40, 16 + bob, 57)
    elif facing == "down":
        c.rect(17, 33 + bob, 21, 44 + bob, ROBE)
        c.rect(17, 45 + bob, 21, 47 + bob, SKIN)
        c.rect(43, 33 + bob, 47, 42 + bob, ROBE)
        c.rect(43, 43 + bob, 47, 45 + bob, SKIN)
        staff(c, 47, (12 if attack else 18) + bob, 57, glow=attack)
    else:  # up
        c.rect(17, 33 + bob, 21, 44 + bob, ROBE)
        c.rect(43, 33 + bob, 47, 44 + bob, ROBE)
        staff(c, 15, (12 if attack else 18) + bob, 57, glow=attack)

    # Pointed hat with a band in the player colour.
    def hat(cx, tilt):
        for i in range(13):
            y = hy - 7 - i
            half = max(0, 7 - i // 2)
            x0 = cx - half + (tilt * i) // 12
            c.rect(x0, y, x0 + 2 * half, y, HAT, lit=False)
            c.put(x0, y, shade(HAT, 1.2))
        c.ellipse(cx, hy - 6, 15, 3, shade(HAT, 0.9), lit=False)
        c.rect(cx - 7, hy - 9, cx + 7, hy - 8, accent, lit=False)

    if facing == "down":
        c.ellipse(32, hy, 11, 10, SKIN)
        c.rect(22, hy - 4, 24, hy + 6, (230, 230, 230))  # white hair
        c.rect(40, hy - 4, 42, hy + 6, (230, 230, 230))
        face(c, facing, hy)
        hat(32, 3)
    elif facing == "up":
        c.ellipse(32, hy, 12, 10, (230, 230, 230))
        hat(32, -3)
    else:
        c.ellipse(33, hy, 11, 10, SKIN)
        hair_head(c, 33, hy, 11, 10, fringe_y=hy - 4, back_x=30, color=(230, 230, 230))
        face(c, facing, hy)
        hat(32, -4)

    c.outline()
    c.shadow(32, 59, 13, 3)
    return c.img


CLASSES = {"guardian": draw_guardian, "ranger": draw_ranger, "mystic": draw_mystic}


def draw_class(name, accent, facing, pose):
    leg_l = leg_r = 0
    if pose == "walkA":
        leg_l, leg_r = -2, 1
    elif pose == "walkB":
        leg_l, leg_r = 1, -2
    bob = -1 if pose in ("walkA", "walkB") else 0
    return CLASSES[name](accent, facing, pose, leg_l, leg_r, bob)


def build_class_sheet(name, accent):
    sheet = Image.new("RGBA", (F * 4, F * 3), (0, 0, 0, 0))
    for row, facing in enumerate(("down", "up", "side")):
        for col, pose in enumerate(("idle", "walkA", "walkB", "attack")):
            sheet.paste(draw_class(name, accent, facing, pose), (col * F, row * F))
    return sheet


def build_arrow():
    """16 x 16, pointing right. The game rotates it."""
    c = Canvas(16, 16)
    for x in range(2, 12):
        c.put(x, 8, WOOD)
    for x, y in ((12, 8), (13, 8), (12, 7), (12, 9), (11, 7), (11, 9)):
        c.put(x, y, STEEL)
    for x, y in ((1, 7), (2, 7), (1, 9), (2, 9), (3, 7), (3, 9)):
        c.put(x, y, (217, 87, 99))
    c.outline()
    return c.img


def build_fireball():
    """16 x 16 fireball with a short tail to the left (it flies right)."""
    c = Canvas(16, 16)
    c.ellipse(5, 8, 4, 3, (215, 50, 40), lit=False)
    c.ellipse(9, 8, 5, 5, FLAME, lit=False)
    c.ellipse(10, 7, 3, 3, FLAME_CORE, lit=False)
    c.put(10, 6, (255, 255, 255, 255))
    return c.img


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
    for old in OUT.glob("hero_*.png"):
        old.unlink()  # replaced by one sheet per class
    for name in CLASSES:
        for i, accent in enumerate(TUNICS):
            build_class_sheet(name, accent).save(OUT / f"{name}_{i}.png")
    build_arrow().save(OUT / "arrow.png")
    build_fireball().save(OUT / "fireball.png")
    build_dummy_sheet().save(OUT / "training_dummy.png")
    build_floor_tile().save(OUT / "floor_grass.png")
    # Big preview for humans (not used by the game): each class, then the dummy and projectiles.
    preview = Image.new("RGBA", (F * 4, F * 4), (40, 52, 70, 255))
    for i, name in enumerate(CLASSES):
        preview.alpha_composite(draw_class(name, TUNICS[i], "down", "idle"), (i * F, 0))
        preview.alpha_composite(draw_class(name, TUNICS[i], "side", "attack"), (i * F, F))
        preview.alpha_composite(draw_class(name, TUNICS[i], "up", "walkA"), (i * F, F * 2))
    preview.alpha_composite(build_dummy_sheet().crop((0, 0, F, F)), (0, F * 3))
    preview.alpha_composite(build_arrow(), (F + 24, F * 3 + 24))
    preview.alpha_composite(build_fireball(), (F * 2 + 24, F * 3 + 24))
    preview.resize((F * 4 * 3, F * 4 * 3), Image.NEAREST).save(OUT.parent / "preview.png")
    print(f"Wrote sprites to {OUT}")


if __name__ == "__main__":
    main()
