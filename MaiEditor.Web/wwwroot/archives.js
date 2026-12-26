import { tr, format } from './locale.js';
import { editor, studio } from './core.js';
import { appendAsset, assetKey } from './alpha-files.js';
import { isToy } from './platform.js';

const mime = {
    mp4:'video/mp4', webm:'video/webm', mp3:'audio/mpeg', wav:'audio/wav', ogg:'audio/ogg', flac:'audio/flac',
    png:'image/png', jpg:'image/jpeg', jpeg:'image/jpeg', otf:'font/otf', ttf:'font/ttf', ttc:'font/collection'
};

const block = 1024 * 1024;
async function put(id, slot, file, signal) {
    const extension = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
    if (!file.size) throw Error(tr('文件为空'));
    for (let pos = 0; pos < file.size; pos += block) {
        signal?.throwIfAborted();
        const chunk = await file.slice(pos, pos + block).arrayBuffer();
        editor.Append(id, slot, extension, new Uint8Array(chunk));
    }
}

function read(id, slot, size, name) {
    const chunks = [];
    for (let offset = 0; offset < size; offset += block) {
        const bytes = editor.Chunk(id, slot, offset);
        if (bytes.length !== Math.min(size - offset, block)) throw Error(tr('素材长度与清单不符'));
        chunks.push(new Blob([bytes]));
    }
    const type = mime[name.split('.').pop().toLowerCase()] || 'application/octet-stream';
    return new File(chunks, name, { type });
}

// 与 .maiz 的读写入口分开，.osz 只提供新谱面的素材和节拍。
export async function fromOsz(file, select, signal) {
    if (file.size > 512 * block) throw Error(tr('.osz 超过 512 MiB'));
    const id = editor.BeginTransfer();
    try {
        await put(id, 'osz', file, signal);
        signal.throwIfAborted();
        const options = JSON.parse(editor.OszChoices(id));
        const index = options.length === 1 ? 0 : await select(options);
        signal.throwIfAborted();
        const project = JSON.parse(editor.CreateFromOsz(id, index));
        for (const [slot, info] of Object.entries(project.media))
            project.media[slot] = read(id, slot, info.size, info.name);
        project.notice = options[index].MissingBackground ? tr('已读入音频和节拍，未找到可用的 BG') :
            format('已从 .osz 新建　·　{0} 个 BPM 点　·　首拍 {1} ms', options[index].Points, options[index].Offset);
        return project;
    } finally { editor.EndTransfer(id); }
}

// 打开和导出都在独立的临时目录里完成。只有成功导入才能替换工作区。
export async function unpack(file, chooseMedia) {
    if (isToy && !/\.maiz$/i.test(file.name)) throw Error(tr('Toy 仅支持打开 .maiz 谱面包'));
    const id = editor.BeginTransfer();
    try {
        await put(id, 'archive', file);
        const packageFile = /\.maiz$/i.test(file.name);
        const manifest = packageFile ? JSON.parse(editor.Inspect(id)) : null;
        const include = manifest?.HasMedia && chooseMedia ? await chooseMedia(manifest) : true;
        if (include === null) return null;
        const project = JSON.parse(editor.Unpack(id, manifest?.Digest ?? '', include));
        let alpha = [];
        for (const [slot, info] of Object.entries(project.media)) {
            const file = read(id, slot, info.size, info.name);
            if (slot.startsWith('alpha/')) {
                alpha = appendAsset(alpha, slot.slice(6), file);
                delete project.media[slot];
            } else project.media[slot] = file;
        }
        // 引用 track、bg 或 pv 本身时，归档只存一份。旧版谱面包也可以复用这些文件。
        if (include && packageFile && Object.keys(project.media).length) {
            const referenced = new Set((project.references ?? studio.AlphaAssetNames(project.text)).map(assetKey).filter(Boolean));
            for (const file of Object.values(project.media)) {
                if (!referenced.has(assetKey(file.name))) continue;
                try { alpha = appendAsset(alpha, file.name, file); }
                catch { project.skipped = (project.skipped || 0) + 1; }
            }
        }
        if (alpha.length) project.media.alpha = alpha;
        delete project.references;
        return project;
    } finally {
        editor.EndTransfer(id);
    }
}

export async function pack({ text, level, position, review, reference, media, project }, reviewOnly = false) {
    if (reviewOnly && isToy) throw Error(tr('Toy 仅支持导出 .maiz 谱面包'));
    const id = editor.BeginTransfer();
    try {
        for (const slot of ['music', 'background', 'video']) {
            const file = media?.[slot];
            if (file && (!reviewOnly || slot === 'music')) await put(id, slot, file);
        }
        if (!reviewOnly) for (const { path, file } of media?.alpha || [])
            await put(id, editor.RegisterAlpha(id, path), file);
        const record = review && { ...review, After: text, Level: level, Position: position };
        const size = editor.Pack(id, text, level, position, record ? JSON.stringify(record) : '',
            reference ? JSON.stringify(reference) : '', reviewOnly);
        return read(id, 'archive', size, reviewOnly ? 'project.maireview' : 'project.maiz');
    } catch (error) {
        if (!reviewOnly && Number.isInteger(project) && editor.OfferPackRepair(id, project, text))
            throw new DOMException(tr('请检查谱面语法'), 'AbortError');
        throw error;
    } finally {
        editor.EndTransfer(id);
    }
}
