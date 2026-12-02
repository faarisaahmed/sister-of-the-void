#!/usr/bin/env python3
"""Read and write Hollow Knight: Silksong save files.

Team Cherry's format is a C# BinaryFormatter envelope wrapping a base64 string,
which is AES-ECB encrypted with a key shipped in the binary. Layout:

  22 bytes  BinaryFormatter header
  n bytes   7-bit encoded length prefix
  N bytes   base64 ASCII of the AES-ECB ciphertext
  1 byte    0x0B terminator
"""
import base64
import json
import sys

from Crypto.Cipher import AES
from Crypto.Util.Padding import pad, unpad

KEY = b"UKu52ePUBwetZ9wNX88o54dnfKRu0T1l"
HEADER = bytes([0, 1, 0, 0, 0, 255, 255, 255, 255, 1, 0, 0, 0, 0, 0, 0, 0,
                6, 1, 0, 0, 0])


def _read_varint(buf, pos):
    """C# BinaryWriter's 7-bit encoded int."""
    val, shift = 0, 0
    while True:
        b = buf[pos]
        pos += 1
        val |= (b & 0x7F) << shift
        if not (b & 0x80):
            return val, pos
        shift += 7


def _write_varint(n):
    out = bytearray()
    while n >= 0x80:
        out.append((n & 0x7F) | 0x80)
        n >>= 7
    out.append(n)
    return bytes(out)


def load(path):
    raw = open(path, "rb").read()
    length, pos = _read_varint(raw, len(HEADER))
    b64 = raw[pos:pos + length]
    ct = base64.b64decode(b64)
    pt = unpad(AES.new(KEY, AES.MODE_ECB).decrypt(ct), AES.block_size)
    return json.loads(pt.decode("utf-8"))


def save(path, data):
    pt = json.dumps(data, separators=(",", ":"), ensure_ascii=False).encode("utf-8")
    ct = AES.new(KEY, AES.MODE_ECB).encrypt(pad(pt, AES.block_size))
    b64 = base64.b64encode(ct)
    out = bytearray(HEADER)
    out += _write_varint(len(b64))
    out += b64
    out.append(11)
    open(path, "wb").write(bytes(out))


if __name__ == "__main__":
    d = load(sys.argv[1])
    json.dump(d, sys.stdout, indent=1)
