// Restore the UnityFS blocks in place. Unity's player sees the original bytes.
function restoreViewerData(bytes) {
    const marker = [76, 99, 76, 70, 83, 49, 26, 10];
    if (bytes.length < 12 || !marker.every((v, i) => bytes[bytes.length - 8 + i] === v))
        return bytes;

    const view = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    const count = view.getUint32(bytes.length - 12, true);
    const table = bytes.length - 12 - count * 48;
    function invalid() { throw new Error("Invalid viewer data layout"); }
    if (table < 20 || !count) invalid();
    const word = (row, column) => view.getUint32(table + row * 48 + column * 4, true);
    const groupLimit = 1024 * 1024, blockLimit = 256 * 1024;
    const packed = new Uint8Array(groupLimit), raw = new Uint8Array(blockLimit);
    const sums = new Uint32Array(9), cursor = new Uint32Array(9), ends = new Uint32Array(9);

    let first = 0, previousEnd = 0;
    while (first < count) {
        const start = word(first, 0);
        if (start < previousEnd) invalid();
        let last = first, groupEnd = start;
        sums.fill(0);
        while (last < count) {
            const at = word(last, 0), length = word(last, 1);
            if (last > first && (at !== groupEnd || at + length - start > groupLimit)) break;
            if (!length || at + length > table || length > groupLimit) invalid();
            let sum = 0;
            for (let j = 0; j < 9; j++) {
                const n = word(last, j + 3);
                sums[j] += n;
                sum += n;
            }
            if (sum !== length) invalid();
            groupEnd = at + length;
            last++;
        }
        packed.set(bytes.subarray(start, groupEnd));
        let offset = 0;
        for (let j = 0; j < 9; j++) {
            cursor[j] = offset;
            offset += sums[j];
        }
        for (let row = first; row < last; row++) {
            let out = word(row, 0), pos = 0;
            const rawSize = word(row, 2), end = out + word(row, 1);
            if (!rawSize || rawSize > blockLimit) invalid();
            for (let j = 0; j < 9; j++) ends[j] = cursor[j] + word(row, j + 3);
            while (cursor[0] < ends[0]) {
                if (out >= end) invalid();
                const token = bytes[out++] = packed[cursor[0]++];
                let n = token >>> 4;
                if (n === 15) {
                    let extra;
                    do {
                        if (cursor[1] >= ends[1] || out >= end) invalid();
                        extra = bytes[out++] = packed[cursor[1]++];
                        n += extra;
                    } while (extra === 255);
                }
                if (pos + n > rawSize || out + n > end) invalid();
                for (let limit = pos + n; pos < limit; pos++) {
                    const lane = 5 + (pos & 3);
                    if (cursor[lane] >= ends[lane]) invalid();
                    const previous = pos >= 4 ? raw[pos - 4] : 0;
                    raw[pos] = bytes[out++] = packed[cursor[lane]++] + previous;
                }
                if (cursor[0] === ends[0]) break;
                if (cursor[2] >= ends[2] || cursor[3] >= ends[3] || out + 2 > end) invalid();
                const lo = bytes[out++] = packed[cursor[2]++];
                const hi = bytes[out++] = packed[cursor[3]++];
                const distance = lo | (hi << 8);
                n = 4 + (token & 15);
                if (n === 19) {
                    let extra;
                    do {
                        if (cursor[4] >= ends[4] || out >= end) invalid();
                        extra = bytes[out++] = packed[cursor[4]++];
                        n += extra;
                    } while (extra === 255);
                }
                if (!distance || distance > pos || pos + n > rawSize) invalid();
                for (let limit = pos + n; pos < limit; pos++) raw[pos] = raw[pos - distance];
            }
            if (out !== end || pos !== rawSize || !cursor.every((v, j) => v === ends[j])) invalid();
        }
        first = last;
        previousEnd = groupEnd;
    }
    return bytes.subarray(0, table);
}
