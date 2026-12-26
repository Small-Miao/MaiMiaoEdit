import { tr } from './locale.js';
// 路径只用于从用户本次选择的文件中查表，不传给 fetch、图片或字体 URL。
export const alphaTypes = {
    image: ['.png', '.jpg', '.jpeg'],
    overlay: ['.png', '.jpg', '.jpeg', '.mp4'],
    audio: ['.mp3', '.wav', '.ogg'],
    font: ['.ttf', '.otf', '.ttc']
};
const extensions = new Set(Object.values(alphaTypes).flat());
const suffix = name => name.slice(name.lastIndexOf('.')).toLowerCase();
const MiB = 1024 * 1024;

function relative(path) {
    if (!path || path.length > 1024 || /[:?*"<>|\x00-\x1f\x7f-\x9f]/.test(path)) return '';
    const parts = path.replaceAll('\\','/').split('/').filter(part => part !== '.');
    if (!parts.length || parts.length > 32 || parts.some(part => !part || /[. ]$/.test(part))) return '';
    const name = parts.join('/');
    return extensions.has(suffix(name)) ? name : '';
}
export const assetKey = path => relative(path).toLowerCase();

export function appendAsset(entries, path, file) {
    const key = assetKey(path);
    if (!key || !(file instanceof File) || suffix(file.name) !== suffix(key))
        throw Error(tr('请选择曲包内支持的素材文件'));
    const type = suffix(key);
    const mb = type === '.mp4' ? 512 : alphaTypes.audio.includes(type) ? 128 : alphaTypes.font.includes(type) ? 64 : 32;
    if (!file.size || file.size > mb * MiB) throw Error(tr('素材为空或超过 ') + mb + ' MiB');
    const next = entries.filter(entry => assetKey(entry.path) !== key);
    if (next.length >= 256 || next.reduce((n, item) => n + item.file.size, file.size) > 768 * MiB)
        throw Error(tr('Alpha 素材合计不能超过 256 个或 768 MiB'));
    next.push({ path, file });
    return next;
}

export async function selectedAsset(kind, item) {
    const file = item.file || await item.handle.getFile();
    if (!alphaTypes[kind]?.includes(suffix(file.name)) || !assetKey(file.name) || /[,()[\]\\/]/.test(file.name))
        throw Error(tr('请选择格式匹配且文件名不含路径分隔符、括号或逗号的素材'));
    return file;
}

// 仅沿谱面中已经通过解析的相对路径访问目录句柄。既不递归枚举，也不保留目录权限。
async function nestedFile(directory, name) {
    const parts = name.split('/');
    const leaf = parts.pop();
    for (const part of parts) directory = await directory.getDirectoryHandle(part);
    return (await directory.getFileHandle(leaf)).getFile();
}

export async function collectAssets(names, items, chart) {
    const root = chart.path.slice(0, -chart.name.length);
    const byName = new Map();
    for (const item of items) {
        if (item.directory !== chart.directory || !item.path.startsWith(root)) continue;
        const key = assetKey(item.path.slice(root.length));
        if (key) byName.set(key, byName.has(key) ? null : item);
    }
    const referenced = new Set();
    let entries = [], skipped = 0;
    for (const raw of names) {
        const name = relative(raw), key = name.toLowerCase();
        if (!key || referenced.size >= 256) { skipped++; continue; }
        if (referenced.has(key)) continue;
        referenced.add(key);
        try {
            const item = byName.get(key);
            const file = item ? item.file || await item.handle.getFile() :
                item === undefined && chart.directory ? await nestedFile(chart.directory, name) : null;
            entries = appendAsset(entries, name, file);
        } catch { skipped++; }
    }
    return { entries, referenced, skipped };
}
