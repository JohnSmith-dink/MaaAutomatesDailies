"""Deterministically generate windows/mad.ico (16, 24, 32, 48, 64, 128, 256 PNG frames).

Pure Python standard library (struct + zlib + math) — zero external dependencies.
Design: Arknights PRTS Originium Rhombus Armor Plate (zero official art assets).
"""
import math
from pathlib import Path
import struct
import zlib

SIZES = (16, 24, 32, 48, 64, 128, 256)

# Palette (R, G, B, A)
CARBON = (0x14, 0x15, 0x18, 0xFF)
STEEL = (0x36, 0x39, 0x42, 0xFF)
CYAN = (0x00, 0xB2, 0xFF, 0xFF)
CYAN_FILL = (0x00, 0xB2, 0xFF, 0x1A)  # ~10% alpha
WHITE = (0xFF, 0xFF, 0xFF, 0xFF)
YELLOW = (0xFF, 0xD4, 0x00, 0xFF)


def blend(dst, src, coverage=1.0):
    sa = (src[3] / 255.0) * max(0.0, min(1.0, coverage))
    if sa <= 0.0:
        return dst
    da = dst[3] / 255.0
    out_a = sa + da * (1.0 - sa)
    if out_a <= 0.0:
        return (0, 0, 0, 0)
    r = (src[0] * sa + dst[0] * da * (1.0 - sa)) / out_a
    g = (src[1] * sa + dst[1] * da * (1.0 - sa)) / out_a
    b = (src[2] * sa + dst[2] * da * (1.0 - sa)) / out_a
    return (int(round(r)), int(round(g)), int(round(b)), int(round(out_a * 255.0)))


def dist_point_segment(px, py, ax, ay, bx, by):
    vx, vy = bx - ax, by - ay
    wx, wy = px - ax, py - ay
    c1 = vx * wx + vy * wy
    if c1 <= 0:
        return math.hypot(px - ax, py - ay)
    c2 = vx * vx + vy * vy
    if c2 <= c1:
        return math.hypot(px - bx, py - by)
    t = c1 / c2
    return math.hypot(px - (ax + t * vx), py - (ay + t * vy))


def sd_chamfer_oct(px, py, m, c):
    """Signed distance to unit square [m, 1-m]^2 with top-left & bottom-right 45-deg chamfers of size c."""
    d_box = max(m - px, px - (1.0 - m), m - py, py - (1.0 - m))
    # Top-left chamfer: (px - m) + (py - m) >= c  =>  m + m + c - px - py <= 0
    d_tl = (2.0 * m + c - px - py) / math.sqrt(2.0)
    # Bottom-right chamfer: ((1-m) - px) + ((1-m) - py) >= c
    d_br = (px + py - (2.0 * (1.0 - m) - c)) / math.sqrt(2.0)
    return max(d_box, d_tl, d_br)


def sd_rhombus(px, py, cx, cy, r):
    """Signed distance to a 45-degree rotated square (diamond) centered at (cx, cy) with half-diagonal r."""
    return (abs(px - cx) + abs(py - cy) - r) / math.sqrt(2.0)


def sample_pixel(px, py, size):
    """Return RGBA color at normalized coordinate (px, py) in [0, 1]^2."""
    aa = 1.15 / size
    col = (0, 0, 0, 0)

    if size <= 16:
        # 16px simplified: carbon square plate + cyan border + bold white checkmark + yellow bottom-right dot
        m = 0.0625
        d_box = max(m - px, px - (1.0 - m), m - py, py - (1.0 - m))
        if d_box < aa:
            col = blend(col, CARBON, (aa - d_box) / (2.0 * aa))
        border_w = 1.0 / size
        d_edge = abs(d_box + border_w * 0.5) - border_w * 0.5
        if d_edge < aa:
            col = blend(col, CYAN, (aa - d_edge) / (2.0 * aa))
        # Crisp bold checkmark
        d_ck = min(
            dist_point_segment(px, py, 0.25, 0.52, 0.44, 0.72),
            dist_point_segment(px, py, 0.44, 0.72, 0.78, 0.30),
        ) - 0.075
        if d_ck < aa:
            col = blend(col, WHITE, (aa - d_ck) / (2.0 * aa))
        # Bottom-right yellow anchor dot
        d_ydot = max(0.72 - px, px - 0.88, 0.72 - py, py - 0.88)
        if d_ydot < aa:
            col = blend(col, YELLOW, (aa - d_ydot) / (2.0 * aa))
        return col

    # 24px - 256px: octagonal chamfered armor plate
    m = 0.045
    chamfer = 0.20
    d_plate = sd_chamfer_oct(px, py, m, chamfer)
    if d_plate < aa:
        col = blend(col, CARBON, (aa - d_plate) / (2.0 * aa))

    # Steel gray border (48px+ or thin on 24-32px)
    if size >= 48:
        bw = max(0.018, 1.4 / size)
        d_border = abs(d_plate + bw * 0.5) - bw * 0.5
        if d_border < aa:
            col = blend(col, STEEL, (aa - d_border) / (2.0 * aa))

    # Top-left #00B2FF thickened corner guard along the chamfer and adjacent edges
    guard_w = 0.036 if size >= 48 else 0.048
    p0 = (m, m + chamfer + 0.14)
    p1 = (m, m + chamfer)
    p2 = (m + chamfer, m)
    p3 = (m + chamfer + 0.14, m)
    d_guard = min(
        dist_point_segment(px, py, p0[0], p0[1], p1[0], p1[1]),
        dist_point_segment(px, py, p1[0], p1[1], p2[0], p2[1]),
        dist_point_segment(px, py, p2[0], p2[1], p3[0], p3[1]),
    ) - guard_w * 0.5
    if d_guard < aa and d_plate <= aa:
        col = blend(col, CYAN, (aa - d_guard) / (2.0 * aa))

    # Centered 45-degree Originium rhombus wireframe + 10% cyan fill
    rh_r = 0.34
    d_rh = sd_rhombus(px, py, 0.5, 0.5, rh_r)
    if d_rh < aa:
        col = blend(col, CYAN_FILL, (aa - d_rh) / (2.0 * aa))
    rh_stroke = 0.030 if size >= 48 else 0.040
    d_rh_ring = abs(d_rh) - rh_stroke * 0.5
    if d_rh_ring < aa:
        col = blend(col, CYAN, (aa - d_rh_ring) / (2.0 * aa))

    # Sharp pure-white checkmark cutting across the rhombus
    ck_w = 0.056 if size >= 48 else 0.068
    d_ck = min(
        dist_point_segment(px, py, 0.28, 0.52, 0.45, 0.69),
        dist_point_segment(px, py, 0.45, 0.69, 0.76, 0.32),
    ) - ck_w * 0.5
    if d_ck < aa:
        col = blend(col, WHITE, (aa - d_ck) / (2.0 * aa))

    # Bottom-right #FFD400 Originium yellow square anchor
    ay0, ay1 = 0.72, 0.84
    if size < 48:
        ay0, ay1 = 0.70, 0.84
    d_anchor = max(ay0 - px, px - ay1, ay0 - py, py - ay1)
    if d_anchor < aa:
        col = blend(col, YELLOW, (aa - d_anchor) / (2.0 * aa))

    return col


def encode_png(width, height, rgba_bytes):
    def chunk(tag, data):
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)  # Filter type 0 (None)
        raw.extend(rgba_bytes[y * stride:(y + 1) * stride])

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)  # 8-bit RGBA
    idat = zlib.compress(bytes(raw), level=9)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")


def render_frame(size):
    buf = bytearray(size * size * 4)
    # 2x2 supersampling for crisp diagonal edges
    offsets = (0.25, 0.75)
    for y in range(size):
        for x in range(size):
            r = g = b = a = 0
            for oy in offsets:
                for ox in offsets:
                    cr, cg, cb, ca = sample_pixel((x + ox) / size, (y + oy) / size, size)
                    r += cr * ca
                    g += cg * ca
                    b += cb * ca
                    a += ca
            idx = (y * size + x) * 4
            if a > 0:
                buf[idx] = min(255, int(round(r / a)))
                buf[idx + 1] = min(255, int(round(g / a)))
                buf[idx + 2] = min(255, int(round(b / a)))
                buf[idx + 3] = min(255, int(round(a / 4.0)))
    return encode_png(size, size, buf)


def build_ico(output_path):
    frames = [(size, render_frame(size)) for size in SIZES]
    header = struct.pack("<HHH", 0, 1, len(frames))
    offset = 6 + 16 * len(frames)
    entries = bytearray()
    payload = bytearray()
    for size, png_data in frames:
        dim = 0 if size >= 256 else size
        entries.extend(struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(png_data), offset))
        payload.extend(png_data)
        offset += len(png_data)
    output_path = Path(output_path)
    output_path.write_bytes(header + bytes(entries) + bytes(payload))
    return output_path


if __name__ == "__main__":
    dest = Path(__file__).resolve().with_name("mad.ico")
    build_ico(dest)
    print(f"Generated {dest} ({dest.stat().st_size} bytes)")
