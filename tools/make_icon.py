"""Draws Batware's logo and builds every picture made from it.

    python3 tools/make_icon.py

The logo is a bat hanging upside down from a perch, wrapped in its own wings. It's drawn here from a few
curves, so there's no source picture to keep.

Writes:
  assets/batware.ico        Windows icon, 16-256 px. Small sizes leave out the finest lines.
  assets/brand/window.ico   16-48 px only, uncompressed frames. Loaded at runtime for the window and tray icon
                            (safe for every Icon reader, including Mono's).
  assets/brand/mark.png     192 px, white on see-through. The app colors it to match the theme.
"""
import io
import struct

from PIL import Image, ImageChops, ImageDraw

SS = 8  # drawn this much bigger, then scaled down for smooth edges


def curve(points, steps=40):
    """Points of a path: ("M", p), ("L", p), ("C", c1, c2, p). Coordinates are fractions of the picture."""
    out = []
    for cmd in points:
        if cmd[0] in "ML":
            out.append(cmd[1])
        else:
            (x0, y0), (x1, y1), (x2, y2), (x3, y3) = out[-1], *cmd[1:]
            for i in range(1, steps + 1):
                t = i / steps
                u = 1 - t
                out.append((u**3 * x0 + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t**3 * x3,
                            u**3 * y0 + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t**3 * y3))
    return out


def mirror(path):
    return [(1 - x, y) for x, y in path]


# right half: from the feet at the top, down the folded wing to its claw, round the shoulder to the ear and the crown
HALF = curve([
    ("M", (0.500, 0.205)),
    ("L", (0.524, 0.205)),
    ("C", (0.560, 0.300), (0.690, 0.390), (0.742, 0.520)),
    ("C", (0.760, 0.568), (0.768, 0.622), (0.790, 0.690)),
    ("C", (0.742, 0.668), (0.706, 0.672), (0.668, 0.700)),
    ("C", (0.640, 0.722), (0.610, 0.738), (0.590, 0.742)),
    ("C", (0.632, 0.776), (0.672, 0.842), (0.676, 0.925)),
    ("C", (0.622, 0.905), (0.572, 0.872), (0.548, 0.838)),
    ("C", (0.532, 0.848), (0.516, 0.852), (0.500, 0.852)),
])
FOOT = curve([("M", (0.522, 0.225)), ("C", (0.524, 0.195), (0.534, 0.172), (0.548, 0.150))])
# where one wing lies over the other, and the fingers of each wing
SEAM = curve([("M", (0.512, 0.215)), ("C", (0.560, 0.360), (0.560, 0.560), (0.448, 0.726))])
FOLD_R = curve([("M", (0.560, 0.325)), ("C", (0.640, 0.440), (0.668, 0.550), (0.664, 0.690))])
FOLD_L = curve([("M", (0.446, 0.318)), ("C", (0.372, 0.420), (0.340, 0.540), (0.338, 0.690))])


def mask(size, fine=True):
    """The logo's shape: white where it's solid."""
    n = size * SS
    img = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(img)

    def px(path):
        return [(x * n, y * n) for x, y in path]

    def line(target, path, width, fill):
        r = max(0.5, width * n / 2)  # a round brush pulled along the path
        for (x0, y0), (x1, y1) in zip(path, path[1:]):
            k = max(1, int(max(abs(x1 - x0), abs(y1 - y0)) * n / max(1, r / 4)))
            for q in range(k + 1):
                x, y = (x0 + (x1 - x0) * q / k) * n, (y0 + (y1 - y0) * q / k) * n
                target.ellipse([x - r, y - r, x + r, y + r], fill=fill)

    line(d, [(0.335, 0.132), (0.665, 0.132)], 0.034 if fine else 0.065, 255)
    d.polygon(px(HALF) + px(mirror(HALF))[::-1], fill=255)
    for f in (FOOT, mirror(FOOT)):
        line(d, f, 0.022 if fine else 0.045, 255)
    line(d, SEAM, 0.024 if fine else 0.05, 0)
    if fine:
        line(d, FOLD_R, 0.014, 0)
        line(d, FOLD_L, 0.014, 0)
    return img.resize((size, size), Image.LANCZOS)


def zoomed(size, fine, k):
    """The shape made k times bigger around the middle, for icons."""
    big = mask(round(size * k), fine)
    o = (big.size[0] - size) // 2
    return big.crop((o, o, o + size, o + size))


def tile(size):
    fine = size >= 48
    n = size * 4
    box = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    shape = Image.new("L", (n, n), 0)
    ImageDraw.Draw(shape).rounded_rectangle([0, 0, n - 1, n - 1], radius=round(n * 0.22), fill=255)
    grad = Image.new("RGBA", (1, n))
    for y in range(n):
        v = round(30 - 24 * y / n)
        grad.putpixel((0, y), (v, v, v + 2, 255))
    box.paste(grad.resize((n, n)), (0, 0), shape)
    if size >= 32:
        w = max(1, round(n * 0.012))
        edge = Image.new("L", (n, n), 0)
        ImageDraw.Draw(edge).rounded_rectangle([w // 2, w // 2, n - 1 - w // 2, n - 1 - w // 2], radius=round(n * 0.21), outline=70, width=w)
        box.paste(Image.new("RGBA", (n, n), (255, 255, 255, 255)), (0, 0), ImageChops.multiply(edge, shape))
    out = box.resize((size, size), Image.LANCZOS)
    m = zoomed(size, fine, 1.0 if fine else 1.12)
    out.paste(Image.new("RGBA", (size, size), (255, 255, 255, 255)), (0, 0), m)
    return out


def write_ico(path, images, png_from=9999):
    """Classic ICO: 32-bit BGRA DIB frames plus the 1-bit AND mask every icon reader expects.
    Frames png_from px and larger are stored as PNG (the usual layout for 256 px art)."""
    blobs = []
    for im in images:
        w, h = im.size
        if w >= png_from:
            buf = io.BytesIO()
            im.save(buf, format="PNG", optimize=True)
            blobs.append((w, h, buf.getvalue()))
            continue
        px = im.convert("RGBA").load()
        xor = bytearray()
        for y in range(h - 1, -1, -1):  # bottom-up rows
            for x in range(w):
                r, g, b, a = px[x, y]
                xor += bytes((b, g, r, a))
        stride = ((w + 31) // 32) * 4
        bits = bytearray()
        for y in range(h - 1, -1, -1):
            row = bytearray(stride)
            for x in range(w):
                if px[x, y][3] == 0:
                    row[x // 8] |= 0x80 >> (x % 8)
            bits += row
        header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, len(xor) + len(bits), 0, 0, 0, 0)
        blobs.append((w, h, header + xor + bits))
    out = bytearray(struct.pack("<HHH", 0, 1, len(blobs)))
    offset = 6 + 16 * len(blobs)
    for w, h, data in blobs:
        out += struct.pack("<BBBBHHII", w % 256, h % 256, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, _, data in blobs:
        out += data
    with open(path, "wb") as f:
        f.write(out)


def main():
    frames = {s: tile(s) for s in (16, 20, 24, 32, 40, 48, 64, 128, 256)}
    write_ico("assets/batware.ico", list(frames.values()), png_from=64)
    write_ico("assets/brand/window.ico", [frames[s] for s in frames if s <= 48])
    mark = Image.new("RGBA", (192, 192), (255, 255, 255, 0))
    mark.putalpha(zoomed(192, True, 1.12))
    mark.save("assets/brand/mark.png", optimize=True)
    print("wrote assets/batware.ico, assets/brand/window.ico and assets/brand/mark.png")


if __name__ == "__main__":
    main()
