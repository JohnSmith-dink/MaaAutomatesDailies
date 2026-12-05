"""Deterministically generate windows/mad.ico (Scheme 1: 16, 24, 32, 48, 64, 128, 256 PNG frames).

Pure Python standard library (struct + zlib + math) — zero external dependencies.
64x64 coordinate spec:
  - Rounded square base: radius 13/64, solid #1C2026, no border
  - Left Rhodes blue bar: x=0..4, y=14..50, solid #0098DC
  - Centered cold-white polyline M: #F0F2F4, stroke 4.5/64 (2.0/16 at 16px),
    path (17,45) -> (17,19) -> (33,35) -> (49,19) -> (49,45), square caps, miter joins.
"""
import math
from pathlib import Path
import struct
import zlib

SIZES = (16, 24, 32, 48, 64, 128, 256)

BASE_COLOR = (0x1C, 0x20, 0x26, 0xFF)
RHODES_BLUE = (0x00, 0x98, 0xDC, 0xFF)
STARK_WHITE = (0xF0, 0xF2, 0xF4, 0xFF)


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


def sd_rounded_box(px, py, cx, cy, bx, by, r):
    dx = abs(px - cx) - bx + r
    dy = abs(py - cy) - by + r
    return math.hypot(max(dx, 0.0), max(dy, 0.0)) + min(max(dx, dy), 0.0) - r


def sd_oriented_rect(px, py, ax, ay, bx, by, half_w, extend_a=0.0, extend_b=0.0):
    vx, vy = bx - ax, by - ay
    length = math.hypot(vx, vy)
    if length <= 1e-9:
        return math.hypot(px - ax, py - ay) - half_w
    ux, uy = vx / length, vy / length
    # Local coordinates: t along segment, s perpendicular
    rx, ry = px - ax, py - ay
    t = rx * ux + ry * uy
    s = abs(-rx * uy + ry * ux)
    dt = max(-extend_a - t, t - (length + extend_b))
    ds = s - half_w
    return math.hypot(max(dt, 0.0), max(ds, 0.0)) + min(max(dt, ds), 0.0)


def sd_m_letter(px, py, size):
    # Coordinates in 0..64 space
    half_w = (4.0 if size <= 16 else 2.25)  # 8/64 = 2/16 at 16px; 4.5/64 -> half 2.25
    # Four segments with square end-caps (extend_a/b = half_w) and sharp miter overlaps
    d1 = sd_oriented_rect(px, py, 17.0, 45.0, 17.0, 19.0, half_w, extend_a=half_w, extend_b=half_w)
    d2 = sd_oriented_rect(px, py, 17.0, 19.0, 33.0, 35.0, half_w, extend_a=half_w * 0.4, extend_b=half_w * 0.7)
    d3 = sd_oriented_rect(px, py, 33.0, 35.0, 49.0, 19.0, half_w, extend_a=half_w * 0.7, extend_b=half_w * 0.4)
    d4 = sd_oriented_rect(px, py, 49.0, 19.0, 49.0, 45.0, half_w, extend_a=half_w, extend_b=half_w)
    # Clip the top peaks cleanly at y = 19 - half_w so miter doesn't protrude awkwardly
    d_raw = min(d1, d2, d3, d4)
    return max(d_raw, (19.0 - half_w) - py, py - (45.0 + half_w), (17.0 - half_w) - px, px - (49.0 + half_w))


def sample_pixel(px64, py64, size):
    aa = 64.0 * 0.85 / size
    col = (0, 0, 0, 0)

    # 1. Rounded square base (0..64, radius 13)
    d_base = sd_rounded_box(px64, py64, 32.0, 32.0, 32.0, 32.0, 13.0)
    if d_base >= aa:
        return col
    base_cov = min(1.0, max(0.0, (aa - d_base) / (2.0 * aa)))
    col = blend(col, BASE_COLOR, base_cov)

    # 2. Left Rhodes Island blue bar: x=0..4, y=14..50 (clipped to base)
    bar_w = 5.0 if size <= 16 else 4.0
    d_bar = max(-px64, px64 - bar_w, 14.0 - py64, py64 - 50.0, d_base)
    if d_bar < aa:
        cov = min(1.0, max(0.0, (aa - d_bar) / (2.0 * aa)))
        col = blend(col, RHODES_BLUE, cov)

    # 3. Centered cold-white polyline M
    d_m = sd_m_letter(px64, py64, size)
    if d_m < aa:
        cov = min(1.0, max(0.0, (aa - d_m) / (2.0 * aa)))
        col = blend(col, STARK_WHITE, cov)

    return col


def encode_png(width, height, rgba_bytes):
    def chunk(tag, data):
        crc = zlib.crc32(tag + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", crc)

    raw = bytearray()
    stride = width * 4
    for y in range(height):
        raw.append(0)
        raw.extend(rgba_bytes[y * stride:(y + 1) * stride])

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    idat = zlib.compress(bytes(raw), level=9)
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", idat) + chunk(b"IEND", b"")


def render_frame(size):
    buf = bytearray(size * size * 4)
    offsets = (0.25, 0.75)
    for y in range(size):
        for x in range(size):
            r = g = b = a = 0
            for oy in offsets:
                for ox in offsets:
                    cr, cg, cb, ca = sample_pixel((x + ox) * 64.0 / size, (y + oy) * 64.0 / size, size)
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
