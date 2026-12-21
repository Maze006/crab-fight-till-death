# Looks at raw screenshots from `adb exec-out screencap`, for check.sh.
#   look.py colors SHOT        how many pixels are crab orange, crab blue and STOP red, and where the red is
#   look.py top SHOT           the commonest colors, to see what went wrong
#   look.py differ SHOT OTHER  how many pixels differ clearly between two shots
import struct, sys

def read(path):
    data = open(path, "rb").read()
    w, h = struct.unpack("<II", data[:8])
    head = len(data) - w * h * 4
    return w, h, memoryview(data)[head:]

def near(r, g, b, want, slack):
    return abs(r - want[0]) <= slack and abs(g - want[1]) <= slack and abs(b - want[2]) <= slack

if sys.argv[1] == "thumb":
    # A quarter-size PNG, printed as base64 so that the picture can be read back from the log.
    import base64, zlib
    w, h, px = read(sys.argv[2])
    tw, th = w // 4, h // 4
    rows = b"".join(b"\x00" + bytes(px[((y * 4) * w + x * 4) * 4 + c] for x in range(tw) for c in range(3)) for y in range(th))
    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xffffffff)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", tw, th, 8, 2, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b"")
    print("THUMB " + sys.argv[2] + " " + base64.b64encode(png).decode())
elif sys.argv[1] == "top":
    from collections import Counter
    w, h, px = read(sys.argv[2])
    c = Counter((px[i], px[i + 1], px[i + 2]) for i in range(0, w * h * 4, 12))
    print("%dx%d" % (w, h), " ".join("#%02x%02x%02x:%d" % (k + (n,)) for k, n in c.most_common(12)))
elif sys.argv[1] == "colors":
    w, h, px = read(sys.argv[2])
    orange = blue = red = 0
    rx = ry = 0
    for i in range(0, w * h * 4, 8):  # every other pixel is plenty
        r, g, b = px[i], px[i + 1], px[i + 2]
        if near(r, g, b, (0xd9, 0x77, 0x57), 14): orange += 1
        elif near(r, g, b, (0x5b, 0x9b, 0xd5), 14): blue += 1
        elif (near(r, g, b, (209, 33, 33), 12) or near(r, g, b, (240, 61, 51), 12)) and (i // 4) % w > w // 2 and (i // 4) // w < h // 4:
            # only in the top right corner, where the STOP button is: app icons can be red too
            red += 1
            rx += (i // 4) % w
            ry += (i // 4) // w
    where = "%d %d" % (rx // red, ry // red) if red else "0 0"
    print(orange, blue, red, where)
else:
    w, h, a = read(sys.argv[2])
    _, _, b = read(sys.argv[3])
    count = 0
    for i in range(0, w * h * 4, 8):
        if abs(a[i] - b[i]) + abs(a[i + 1] - b[i + 1]) + abs(a[i + 2] - b[i + 2]) > 60: count += 1
    print(count)
