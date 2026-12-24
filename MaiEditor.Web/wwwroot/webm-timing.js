// Web Audio 解码会丢掉首个音频块之前的空档。按 Matroska 时间规则读取首条声音轨。
// https://www.matroska.org/technical/notes.html#block-timestamps
export function webmAudioDelay(buffer) {
    const view = new DataView(buffer);
    let budget = 32768;

    // EBML 的 ID 保留长度标记，长度和轨号去掉标记。未知长度只允许用于段和簇。
    function vint(start, end, id = false) {
        if (start >= end) return;
        const first = view.getUint8(start), bytes = Math.clz32(first) - 23;
        if (bytes > (id ? 4 : 8) || start + bytes > end) return;
        const mask = 255 >> bytes;
        let value = id ? first : first & mask;
        let open = !id && value === mask;
        for (let i = 1; i < bytes; i++) {
            const byte = view.getUint8(start + i);
            value = value * 256 + byte;
            open &&= byte === 255;
        }
        return { value, bytes, open };
    }
    function* children({ start, end }) {
        while (start < end && --budget > 0) {
            const tag = vint(start, end, true);
            if (!tag) return;
            const size = vint(start + tag.bytes, end);
            if (!size || size.open && tag.value !== 0x18538067 && tag.value !== 0x1f43b675) return;
            start += tag.bytes + size.bytes;
            const count = size.open ? end - start : size.value;
            if (count > end - start) return;
            yield { id:tag.value, start, end:start + count };
            start += count;
        }
    }
    function child(box, id) {
        for (const item of children(box)) if (item.id === id) return item;
    }
    function number(item) {
        if (!item || item.end - item.start > 8) return 0;
        let value = 0;
        for (let i = item.start; i < item.end; i++) value = value * 256 + view.getUint8(i);
        return value;
    }
    const segment = child({ start:0, end:buffer.byteLength }, 0x18538067);
    if (!segment) return 0;
    let scale = 1000000, factor = 1, numberId = 0, delay = 0;
    for (const box of children(segment)) {
        if (box.id === 0x1549a966) scale = number(child(box, 0x2ad7b1)) || scale;
        if (box.id === 0x1654ae6b) {
            for (const track of children(box)) {
                if (track.id !== 0xae || number(child(track, 0x83)) !== 2) continue;
                numberId = number(child(track, 0xd7));
                delay = number(child(track, 0x56aa));
                const value = child(track, 0x23314f);
                if (value && value.end - value.start === 4) factor = view.getFloat32(value.start);
                if (value && value.end - value.start === 8) factor = view.getFloat64(value.start);
                break;
            }
        }
        if (box.id !== 0x1f43b675 || !numberId) continue;
        let cluster;
        for (const item of children(box)) {
            if (item.id === 0xe7) cluster = number(item);
            if (cluster === undefined) continue;
            const block = item.id === 0xa3 ? item : item.id === 0xa0 ? child(item, 0xa1) : null;
            if (!block) continue;
            const track = vint(block.start, block.end);
            if (!track || track.value !== numberId || block.start + track.bytes + 3 > block.end) continue;
            const time = view.getInt16(block.start + track.bytes);
            const seconds = ((cluster + time * factor) * scale - delay) / 1e9;
            return Number.isFinite(seconds) && seconds > 0 ? seconds : 0;
        }
    }
    return 0;
}
