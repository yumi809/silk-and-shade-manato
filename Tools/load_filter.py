"""Group LZ4 token fields for transport. Unity receives its original WebGL data."""
import struct

import lz4.block


# The JS inverse uses at most one group of packed bytes and one raw block.
GROUP_LIMIT = 1024 * 1024
BLOCK_LIMIT = 256 * 1024
MAGIC = b"SilkFS1\x1a\n"
ROW = struct.Struct("<12I")


def _blocks(data):
    """Accept both standalone character bundles and the scene's embedded UnityFS."""
    if data.startswith(b"UnityFS\0"):
        return _bundle_blocks(data, 0, len(data))
    if not data.startswith(b"UnityWebData1.0\0"):
        return
    end, = struct.unpack_from("<I", data, 16)
    pos = 20
    while pos < end <= len(data):
        start, size, nlen = struct.unpack_from("<3I", data, pos)
        name = data[pos + 12:pos + 12 + nlen]
        pos += 12 + nlen
        if name == b"data.unity3d":
            return _bundle_blocks(data, start, size)


def _bundle_blocks(data, start, size):
    if size < 64 or start + size > len(data) or data[start:start + 8] != b"UnityFS\0":
        return
    version, = struct.unpack_from(">I", data, start + 8)
    if version not in (6, 7, 8):
        return
    size_field = start + 12
    for _ in range(2):
        size_field = data.index(0, size_field, min(start + size, size_field + 256)) + 1
    declared, packed_size, raw_size, flags = struct.unpack_from(">QIII", data, size_field)
    if declared != size or raw_size > 8 * 1024 * 1024 or not 0 < packed_size <= size:
        return
    cursor = size_field + 20 - start
    if version >= 7:
        cursor = (cursor + 15) & ~15
    meta_offset = size - packed_size if flags & 128 else cursor
    meta = data[start + meta_offset:start + meta_offset + packed_size]
    algo = flags & 63
    if algo in (2, 3):
        meta = lz4.block.decompress(meta, uncompressed_size=raw_size)
    elif algo != 0:
        return
    if len(meta) != raw_size:
        return
    count, = struct.unpack_from(">I", meta, 16)
    if count > (len(meta) - 20) // 10:
        return
    if not flags & 128:
        cursor += packed_size
    if flags & 512:
        cursor = (cursor + 15) & ~15
    limit = size - (packed_size if flags & 128 else 0)
    blocks = []
    for j in range(count):
        raw, packed, kind = struct.unpack_from(">IIH", meta, 20 + 10 * j)
        if packed > limit - cursor:
            return
        if kind & 63 in (2, 3) and 0 < packed <= GROUP_LIMIT and 0 < raw <= BLOCK_LIMIT:
            blocks.append((start + cursor, packed, raw))
        cursor += packed
    return blocks if cursor == limit else None


def _split(packed, raw_size):
    # Decode only this block while packing. The previous RGBA pixel is a good
    # literal predictor; the same reversible byte subtraction works on any data.
    raw = lz4.block.decompress(packed, uncompressed_size=raw_size)
    fields = [bytearray() for _ in range(9)]
    tokens, literal_lengths, low, high, match_lengths = fields[:5]
    cur = pos = 0
    while cur < len(packed):
        token = packed[cur]
        cur += 1
        tokens.append(token)
        n = token >> 4
        if n == 15:
            while True:
                b = packed[cur]
                cur += 1
                literal_lengths.append(b)
                n += b
                if b != 255:
                    break
        for i in range(pos, pos + n):
            previous = raw[i - 4] if i >= 4 else 0
            fields[5 + (i & 3)].append((raw[i] - previous) & 255)
        pos += n
        cur += n
        if cur == len(packed):
            break
        low.append(packed[cur])
        high.append(packed[cur + 1])
        cur += 2
        n = (token & 15) + 4
        if n == 19:
            while True:
                b = packed[cur]
                cur += 1
                match_lengths.append(b)
                n += b
                if b != 255:
                    break
        pos += n
    if pos != len(raw) or len(raw) != raw_size or sum(map(len, fields)) != len(packed):
        raise ValueError("Unsupported Unity LZ4 block")
    return fields


def filter_web_chunks(data):
    """Split between LZ4 blocks so the browser can restore each part as it arrives."""
    try:
        blocks = _blocks(data)
    except (ValueError, IndexError, struct.error, lz4.block.LZ4BlockError):
        blocks = None
    if not blocks:
        yield 0, data
        return
    start = 0
    part = []
    for at, packed, raw in blocks:
        if part and at + packed - start > 2 * GROUP_LIMIT:
            yield start, filter_web_data(data[start:at], part)
            start = at
            part = []
        part.append((at - start, packed, raw))
    yield start, filter_web_data(data[start:], part)


def filter_web_data(data, blocks=None):
    # Unknown bundle formats still use the established gzip-only transport.
    try:
        if blocks is None:
            blocks = _blocks(data)
        if not blocks:
            return data
        output = bytearray(data)
        table = bytearray()
        group = []
        group_at = group_end = 0

        def flush():
            cursor = group_at
            for stream in zip(*group):
                for field in stream:
                    output[cursor:cursor + len(field)] = field
                    cursor += len(field)

        for at, packed, raw in blocks:
            if at != group_end or at + packed - group_at > GROUP_LIMIT:
                flush()
                group = []
            if not group:
                group_at = at
            fields = _split(data[at:at + packed], raw)
            group.append(fields)
            group_end = at + packed
            table.extend(ROW.pack(at, packed, raw, *map(len, fields)))
        flush()
        output.extend(table)
        output.extend(struct.pack("<I", len(blocks)) + MAGIC)
        return bytes(output)
    except (ValueError, IndexError, struct.error, lz4.block.LZ4BlockError):
        return data
