"""PCX (8bpp RLE) -> PNG (RGBA), pure stdlib."""
import struct
import zlib


def pcx_to_png(data):
    if data[0] != 0x0A:
        raise ValueError('not PCX')
    enc = data[1]
    bpp = data[3]
    xmin, ymin, xmax, ymax = struct.unpack_from('<HHHH', data, 4)
    nplanes = data[65]
    bpl = struct.unpack_from('<H', data, 66)[0]
    w = xmax - xmin + 1
    h = ymax - ymin + 1
    if bpp != 8 or nplanes != 1:
        raise ValueError('only 8bpp 1-plane supported (bpp=%d planes=%d)' % (bpp, nplanes))

    # palette: last 769 bytes = 0x0C + 256*3
    if data[-769] != 0x0C:
        raise ValueError('no palette tail')
    pal = data[-768:]

    pos = 128
    plane = bytearray(bpl * h)
    out = 0
    total = bpl * h
    while out < total:
        if pos >= len(data):
            break
        b = data[pos]; pos += 1
        if b >= 0xC0:
            run = b & 0x3F
            if pos >= len(data):
                break
            v = data[pos]; pos += 1
            for _ in range(run):
                if out < total:
                    plane[out] = v
                    out += 1
        else:
            plane[out] = b
            out += 1

    # build RGBA rows
    raw = bytearray()
    for y in range(h):
        raw.append(0)  # filter none
        row = plane[y * bpl:y * bpl + bpl]
        for x in range(w):
            idx = row[x]
            raw += pal[idx * 3:idx * 3 + 3]
            raw.append(255)

    def chunk(tag, payload):
        c = struct.pack('>I', len(payload)) + tag + payload
        crc = zlib.crc32(tag + payload) & 0xFFFFFFFF
        return c + struct.pack('>I', crc)

    png = b'\x89PNG\r\n\x1a\n'
    png += chunk(b'IHDR', struct.pack('>IIBBBBB', w, h, 8, 6, 0, 0, 0))
    png += chunk(b'IDAT', zlib.compress(bytes(raw), 9))
    png += chunk(b'IEND', b'')
    return png
