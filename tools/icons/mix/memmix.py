import os
import struct
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from ts_mix import blowfish_key, mixid
from Crypto.Cipher import Blowfish


class MixError(Exception):
    pass


def parse_mix(blob):
    """Parse MIX from a bytes-like object in memory."""
    if len(blob) < 16:
        raise MixError('small')
    flags = struct.unpack_from('<I', blob, 0)[0]
    encrypted = bool(flags & 0x00020000)
    if not encrypted:
        c_files = struct.unpack_from('<H', blob, 4)[0]
        idx = 10
        base = idx + c_files * 12
        if base > len(blob):
            raise MixError('index oob')
        entries = []
        for i in range(c_files):
            ident, off, sz = struct.unpack_from('<III', blob, idx + i * 12)
            if ident == 0xFFFFFFFF and off == 0xFFFFFFFF:
                continue
            if off < 0 or sz < 0 or base + off + sz > len(blob):
                continue
            entries.append((ident, base + off, sz))
        return {'encrypted': False, 'data': blob, 'entries': entries}

    key = blowfish_key(blob[4:84])
    bf = Blowfish.new(key, Blowfish.MODE_ECB)
    hdr = bf.decrypt(blob[84:92])
    c_files = struct.unpack_from('<H', hdr, 0)[0]
    if c_files == 0 or c_files > 60000:
        raise MixError('bad c_files')
    cb_f = (c_files * 12 + 5) & ~7
    if 92 + cb_f > len(blob):
        raise MixError('index oob')
    dec = bf.decrypt(blob[92:92 + cb_f])
    stream = hdr[6:8] + dec
    entries = []
    for i in range(c_files):
        ident, off, sz = struct.unpack_from('<III', stream, i * 12)
        if ident == 0xFFFFFFFF and off == 0xFFFFFFFF:
            continue
        abs_off = 92 + cb_f + off
        if sz < 0 or abs_off + sz > len(blob):
            continue
        entries.append((ident, abs_off, sz))
    return {'encrypted': True, 'data': blob, 'entries': entries}


def search(blob, targets, found, depth=0, trail='', maxdepth=3):
    try:
        m = parse_mix(blob)
    except Exception:
        return
    if not m['entries']:
        return
    data = m['data']
    for ident, off, sz in m['entries']:
        if ident in targets:
            if ident not in found:
                found[ident] = (trail + '/' + hex(ident), data[off:off + sz])
            continue
        if depth < maxdepth and sz > 64:
            search(data[off:off + sz], targets, found, depth + 1,
                   trail + '/' + hex(ident), maxdepth)
