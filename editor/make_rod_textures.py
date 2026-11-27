# The two grey patterns the grip part wears when a grip is fitted (RodLook.cs; the seat editor shows the same files):
#  res/rod_worn.png    the long shaft: blotchy, scratched along its length, grimier toward the hand (v = 0)
#  res/rod_brushed.png the handle: brushed metal, streaks along its length, a few ring grooves
# u goes round the rod (seamless), v along it. The mod tints them with the fitted metal.
import math, random, struct, zlib, sys, os
here = os.path.dirname(os.path.abspath(__file__))
res = os.path.join(here, "..", "res")

def png(path, w, h, px):   # px: rows of grey 0..1, row 0 = top of the image (v = 1)
    raw = b"".join(b"\x00" + bytes(int(max(0, min(1, v)) * 255 + 0.5) for v in row for _ in range(3)) for row in px)
    chunk = lambda t, d: struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xffffffff)
    open(path, "wb").write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))

def lattice(seed, nx, ny):
    r = random.Random(seed)
    return [[r.random() for _ in range(nx)] for _ in range(ny)]

def noise(g, x, y):   # value noise on a lattice that wraps in x (and y), x and y in lattice units
    ny, nx = len(g), len(g[0])
    x0, y0 = int(math.floor(x)), int(math.floor(y))
    fx, fy = x - x0, y - y0
    sx, sy = fx * fx * (3 - 2 * fx), fy * fy * (3 - 2 * fy)
    a = g[y0 % ny][x0 % nx]; b = g[y0 % ny][(x0 + 1) % nx]
    c = g[(y0 + 1) % ny][x0 % nx]; d = g[(y0 + 1) % ny][(x0 + 1) % nx]
    return (a + (b - a) * sx) + ((c + (d - c) * sx) - (a + (b - a) * sx)) * sy

def fbm(gs, u, v, base_x, base_y):
    s, amp, tot = 0.0, 1.0, 0.0
    for i, g in enumerate(gs):
        f = 2 ** i
        s += amp * noise(g, u * base_x * f, v * base_y * f); tot += amp; amp *= 0.5
    return s / tot

def smooth(a, b, t): t = max(0.0, min(1.0, (t - a) / (b - a))); return t * t * (3 - 2 * t)

# ---- the shaft: 128 round, 1024 along
W, H = 128, 1024
gs = [lattice(10 + i, 8 * 2 ** i, 48 * 2 ** i) for i in range(4)]
blot = lattice(99, 6, 40)
img = [[0.0] * W for _ in range(H)]
for j in range(H):
    v = 1 - (j + 0.5) / H
    for i in range(W):
        u = (i + 0.5) / W
        n = fbm(gs, u, v, 8, 48)
        val = 0.74 + (n - 0.5) * 0.36
        b = noise(blot, u * 6, v * 40)
        if b > 0.62: val -= (b - 0.62) * 0.9               # dark blotches
        grime = 1 - smooth(0.0, 0.4, v)                     # toward the hand
        val *= 1 - 0.38 * grime * (0.6 + 0.8 * noise(blot, u * 6 + 3.1, v * 40 + 7.7))
        img[j][i] = val
r = random.Random(7)
for _ in range(90):                                         # scratches along the length
    x = r.randrange(W); y0 = r.randrange(H); ln = r.randint(20, 160); d = r.choice([0.14, 0.1, -0.1])
    for k in range(ln):
        y = y0 + k
        if y >= H: break
        xx = (x + (k * r.choice([0, 0, 0, 1]) // 40)) % W
        img[y][xx] += d * (1 - abs(k / ln - 0.5) * 1.4)
png(os.path.join(res, "rod_worn.png"), W, H, img)

# ---- the handle: 128 round, 256 along, brushed along its length, ring grooves
W2, H2 = 128, 256
st = lattice(21, 128, 4); grain = lattice(22, 64, 64)
img2 = [[0.0] * W2 for _ in range(H2)]
for j in range(H2):
    v = 1 - (j + 0.5) / H2
    for i in range(W2):
        u = (i + 0.5) / W2
        val = 0.8 + (noise(st, u * 128, v * 4) - 0.5) * 0.22 + (noise(grain, u * 64, v * 64) - 0.5) * 0.08
        ring = (v * 6) % 1.0
        if ring < 0.04: val -= 0.28 * (1 - abs(ring - 0.02) / 0.02)
        img2[j][i] = val
png(os.path.join(res, "rod_brushed.png"), W2, H2, img2)
print("ok")
