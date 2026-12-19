"""Portable RGB888 bitmap surfaces. No native decoder or desktop dependency."""
import struct
import zlib


def decode(data):
    if len(data) < 54 or data[:2] != b'BM':
        raise ValueError('Invalid BMP header')
    offset, header = struct.unpack_from('<II', data, 10)
    width, signed_height, planes, bits, compression = struct.unpack_from('<iiHHI', data, 18)
    if (header < 40 or 14 + header > len(data) or planes != 1 or compression != 0
            or bits not in (4, 8, 16, 24, 32) or not 0 < width <= 4096 or not 0 < abs(signed_height) <= 4096
            or width * abs(signed_height) > 4_194_304):
        raise ValueError('Unsupported BMP layout')
    height = abs(signed_height)
    stride = ((width * bits + 31) // 32) * 4
    if offset < 14 + header or offset + stride * height > len(data):
        raise ValueError('Truncated BMP pixels')
    palette = []
    if bits <= 8:
        count = struct.unpack_from('<I', data, 46)[0] or 1 << bits
        if not 0 < count <= 1 << bits or 14 + header + count * 4 > offset:
            raise ValueError('Invalid BMP palette')
        palette = [tuple(data[p:p+3][::-1]) for p in range(14 + header, 14 + header + count * 4, 4)]
    pixels = []
    for y in range(height):
        row = offset + (y if signed_height < 0 else height - 1 - y) * stride
        for x in range(width):
            if bits >= 24:
                # BI_RGB stores BGR with a reserved fourth byte in 32-bit files.
                pixel = row + x * (bits // 8)
                rgb = tuple(data[pixel:pixel+3][::-1])
            elif bits == 16:
                packed = struct.unpack_from('<H', data, row + x * 2)[0]
                channels = [(packed >> shift) & 31 for shift in (10, 5, 0)]
                rgb = tuple((channel << 3) | (channel >> 2) for channel in channels)
            else:
                index = data[row+x] if bits == 8 else (data[row+x//2] >> (4 if x % 2 == 0 else 0)) & 15
                if index >= len(palette):
                    raise ValueError('BMP palette index out of range')
                rgb = palette[index]
            pixels.append(rgb)
    return width, height, pixels


def decode_png(data):
    """Portable sprite PNGs: 8-bit RGB/RGBA, not interlaced.

    Returns RGB pixels like decode(); colour keying stays the top-left-pixel rule.
    """
    if data[:8] != b'\x89PNG\r\n\x1a\n':
        raise ValueError('Invalid PNG signature')
    pos, header, idat = 8, None, b''
    while pos + 8 <= len(data):
        length, kind = struct.unpack_from('>I4s', data, pos)
        body = data[pos+8:pos+8+length]
        if pos + 12 + length > len(data) or zlib.crc32(kind + body) != struct.unpack_from('>I', data, pos+8+length)[0]:
            raise ValueError('Corrupt PNG chunk')
        if kind == b'IHDR':
            header = struct.unpack('>IIBBBBB', body)
        elif kind == b'IDAT':
            idat += body
        elif kind == b'IEND':
            break
        pos += 12 + length
    if header is None:
        raise ValueError('Missing PNG header')
    width, height, depth, colour, compression, filtering, interlace = header
    if depth != 8 or colour not in (2, 6) or compression or filtering or interlace or not 0 < width <= 4096 \
            or not 0 < height <= 4096 or width * height > 4_194_304:
        raise ValueError('Unsupported PNG layout')
    channels = 3 if colour == 2 else 4
    stride = width * channels
    expected = height * (stride + 1)
    decoder = zlib.decompressobj()
    try:
        raw = decoder.decompress(idat, expected + 1)
    except zlib.error as error:
        raise ValueError('Invalid PNG pixels') from error
    if len(raw) != expected or not decoder.eof:
        raise ValueError('Invalid PNG pixel extent')
    previous, pixels = bytearray(stride), []
    for y in range(height):
        kind, line = raw[y*(stride+1)], bytearray(raw[y*(stride+1)+1:(y+1)*(stride+1)])
        for i in range(stride):
            left = line[i-channels] if i >= channels else 0
            up, corner = previous[i], previous[i-channels] if i >= channels else 0
            if kind == 1: line[i] = (line[i] + left) & 255
            elif kind == 2: line[i] = (line[i] + up) & 255
            elif kind == 3: line[i] = (line[i] + (left + up) // 2) & 255
            elif kind == 4:
                p = left + up - corner; pa, pb, pc = abs(p-left), abs(p-up), abs(p-corner)
                line[i] = (line[i] + (left if pa <= pb and pa <= pc else up if pb <= pc else corner)) & 255
            elif kind != 0: raise ValueError('Invalid PNG filter')
        pixels.extend(tuple(line[x*channels:x*channels+3]) for x in range(width))
        previous = line
    return width, height, pixels


def night_color(rgb):
    return {(8, 0, 0): (255, 8, 8), (0, 8, 0): (252, 243, 148),
            (0, 0, 8): (255, 227, 99)}.get(rgb, tuple(v // 4 for v in rgb))


def surface(pixels, night=False):
    # The source keys the resulting surface AFTER the night transform. Distinct
    # colors which quarter to the transformed key consequently become transparent.
    colors = [night_color(p) for p in pixels] if night else pixels
    key = colors[0]
    return [(*p, 0 if p == key else 255) for p in colors]


def png(width, height, pixels):
    if width <= 0 or height <= 0 or len(pixels) != width * height:
        raise ValueError('Invalid PNG extent')
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    raw = b''.join(b'\0' + bytes(v for p in pixels[y*width:(y+1)*width] for v in p) for y in range(height))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 6, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))


def png_master(width, height, pixels):
    """Lossless RGB sheet master; preserve the literal color key and night markers."""
    if width <= 0 or height <= 0 or len(pixels) != width * height or any(len(p) != 3 for p in pixels):
        raise ValueError('Invalid RGB PNG extent')
    def chunk(kind, data):
        return struct.pack('>I', len(data)) + kind + data + struct.pack('>I', zlib.crc32(kind + data))
    raw = b''.join(b'\0' + bytes(v for p in pixels[y*width:(y+1)*width] for v in p) for y in range(height))
    return (b'\x89PNG\r\n\x1a\n' + chunk(b'IHDR', struct.pack('>IIBBBBB', width, height, 8, 2, 0, 0, 0))
            + chunk(b'IDAT', zlib.compress(raw, 9)) + chunk(b'IEND', b''))
