import { editor } from './core.js';

const block = 1024 * 1024;
async function put(id, slot, file) {
    const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
    if (!file.size) throw Error('文件为空');
    for (let pos = 0; pos < file.size; pos += block) {
        const chunk = await file.slice(pos, pos + block).arrayBuffer();
        editor.Append(id, slot, extension, new Uint8Array(chunk));
    }
}

function read(id, slot, size, name) {
    const chunks = [];
    for (let offset = 0; offset < size; offset += block) {
        const bytes = editor.Chunk(id, slot, offset);
        if (bytes.length !== Math.min(size - offset, block)) throw Error('素材长度与清单不符');
        chunks.push(new Blob([bytes]));
    }
    return new File(chunks, name);
}

// 打开和导出都在独立的临时目录里完成。只有成功导入才能替换工作区。
export async function unpack(file, chooseMedia) {
    const id = editor.BeginTransfer();
    try {
        await put(id, 'archive', file);
        const packageFile = /\.maiz$/i.test(file.name);
        const manifest = packageFile ? JSON.parse(editor.Inspect(id)) : null;
        const include = manifest?.HasMedia && chooseMedia ? await chooseMedia(manifest) : true;
        if (include === null) return null;
        const project = JSON.parse(editor.Unpack(id, manifest?.Digest ?? '', include));
        for (const [slot, info] of Object.entries(project.media))
            project.media[slot] = read(id, slot, info.size, info.name);
        return project;
    } finally {
        editor.EndTransfer(id);
    }
}

export async function pack({ text, level, position, review, reference, media }, reviewOnly = false) {
    const id = editor.BeginTransfer();
    try {
        // 本机 Alpha 附件不属于谱面包格式，只有标准槽位允许进入归档。
        for (const slot of ['music', 'background', 'video']) {
            const file = media?.[slot];
            if (file && (!reviewOnly || slot === 'music')) await put(id, slot, file);
        }
        const record = review && { ...review, After: text, Level: level, Position: position };
        const size = editor.Pack(id, text, level, position, record ? JSON.stringify(record) : '',
            reference ? JSON.stringify(reference) : '', reviewOnly);
        return read(id, 'archive', size, reviewOnly ? 'project.maireview' : 'project.maiz');
    } finally {
        editor.EndTransfer(id);
    }
}
