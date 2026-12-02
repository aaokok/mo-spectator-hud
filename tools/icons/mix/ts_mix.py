import struct
import sys
import zlib

from Crypto.Cipher import Blowfish

BS = chr(92)

PUBKEY_STR = "AihRvNoIbTn85FZRYNZRcT+i6KpU+maCsEqr3Q5q+LDB5tH7Tz2qQ38V"
B64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/"


def mixid(name):
    n = name.upper().replace('/', BS)
    l = len(n)
    a = l & ~3
    if l & 3:
        n = n + chr(l - a) + n[a] * (3 - (l & 3))
    return zlib.crc32(n.encode('latin1')) & 0xFFFFFFFF


def cmixid(name):
    """Westwood non-CRC id (non-TS games)."""
    n = name.upper().replace('/', BS)
    i = 0
    ident = 0
    l = len(n)
    while i < l:
        a = 0
        for _ in range(4):
            a >>= 8
            if i < l:
                a |= ord(n[i]) << 24
                i += 1
        ident = ((ident << 1) | (ident >> 31)) + a
        ident &= 0xFFFFFFFF
    return ident


def _pubkey():
    raw = bytearray()
    for i in range(0, len(PUBKEY_STR), 4):
        tmp = 0
        for c in PUBKEY_STR[i:i + 4]:
            tmp = (tmp << 6) | B64.index(c)
        raw += bytes([(tmp >> 16) & 0xFF, (tmp >> 8) & 0xFF, tmp & 0xFF])
    if raw[0] != 2:
        raise ValueError('bad pubkey prefix')
    p = 1
    if raw[p] & 0x80:
        klen = 0
        n = raw[p] & 0x7F
        for j in range(n):
            klen = (klen << 8) | raw[p + 1 + j]
        p += 1 + n
    else:
        klen = raw[p]
        p += 1
    v = int.from_bytes(raw[p:p + klen], 'big')
    bitlen = v.bit_length() - 1
    return v, bitlen


def blowfish_key(key_source):
    n, bitlen = _pubkey()
    a = (bitlen - 1) // 8
    out = bytearray()
    pre = key_source
    while a + 1 <= len(pre):
        chunk = int.from_bytes(pre[:a + 1], 'little')
        r = pow(chunk, 0x10001, n)
        block = r.to_bytes((r.bit_length() + 7) // 8, 'little')[:a]
        out += block.ljust(a, b'\0')
        pre = pre[a + 1:]
    return bytes(out[:56])


class MixError(Exception):
    pass


def open_mix(path):
    data = open(path, 'rb').read()
    if len(data) < 16:
        raise MixError('too small')
    flags = struct.unpack_from('<I', data, 0)[0]
    encrypted = bool(flags & 0x00020000)
    checksum = bool(flags & 0x00010000)
    if not encrypted:
        # layout: u32 flags | u16 c_files | 4 unknown | index (c_files * 12) | data
        c_files = struct.unpack_from('<H', data, 4)[0]
        idx = 10
        base = idx + c_files * 12
        entries = []
        for i in range(c_files):
            ident, off, sz = struct.unpack_from('<III', data, idx + i * 12)
            if ident == 0xFFFFFFFF and off == 0xFFFFFFFF:
                continue
            entries.append((ident, off + base, sz))
        return {'encrypted': False, 'data': data, 'entries': entries}

    key = blowfish_key(data[4:84])
    bf = Blowfish.new(key, Blowfish.MODE_ECB)
    hdr = bf.decrypt(data[84:92])
    c_files = struct.unpack_from('<H', hdr, 0)[0]
    size = struct.unpack_from('<I', hdr, 2)[0]
    cb_index = c_files * 12
    cb_f = (cb_index + 5) & ~7
    if len(data) != (92 + cb_f + size) and len(data) != (92 + cb_f + size + 20):
        raise MixError('encrypted size mismatch: got %d expected %d (c_files=%d)' %
                       (len(data), 92 + cb_f + size, c_files))
    dec = bf.decrypt(data[92:92 + cb_f])
    stream = hdr[6:8] + dec
    entries = []
    for i in range(c_files):
        ident, off, sz = struct.unpack_from('<III', stream, i * 12)
        entries.append((ident, off + 92 + cb_f, sz))
    return {'encrypted': True, 'data': data, 'entries': entries}


def find(mix, ident):
    for e in mix['entries']:
        if e[0] == ident:
            return e
    return None


def extract(mix, ident):
    e = find(mix, ident)
    if not e:
        return None
    return mix['data'][e[1]:e[1] + e[2]]


if __name__ == '__main__':
    m = open_mix(sys.argv[1])
    print('encrypted', m['encrypted'], 'entries', len(m['entries']))
    for e in m['entries'][:5]:
        print(hex(e[0]), e[1], e[2])
