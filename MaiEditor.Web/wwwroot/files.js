import { tr } from './locale.js';
import { choose, panel, button, node, field } from './dialogs.js';
import { unpack } from './archives.js';
import { createFromFile } from './project-source.js';
import { editor, studio } from './core.js';
import { alphaTypes, assetKey, collectAssets } from './alpha-files.js';
import { isToy } from './platform.js';

const audio = ['.mp3','.ogg','.wav','.flac'];
const video = ['.mp4','.m4v','.webm','.mkv','.mov','.avi'];
const image = ['.png','.jpg','.jpeg'];
const project = isToy ? ['.maiz'] : ['.txt','.maiz','.maireview'];
const extensions = { ...alphaTypes, osz:['.osz'], 'video-project':video, music: audio, background: image, video, compare: isToy ? project : ['.txt','.maiz'],
    project: isToy ? project : [...project,'.osz',...audio,...image,...video,...alphaTypes.font], review: ['.maireview'] };
const heads = () => ({ osz:tr('从 .osz 新建项目'), 'video-project':tr('从视频新建项目'), music: tr('载入音乐'), background: tr('选择背景图 BG'), video: tr('选择背景视频 PV'), compare: isToy ? tr('选择 .maiz 原稿') : tr('选择旧版 maidata.txt'),
    project: isToy ? tr('打开 .maiz 谱面包') : tr('打开谱面、音乐或谱面包'), review: tr('打开审阅包'), font: tr('选择字幕字体'),
    overlay: tr('选择叠加图片或视频'), audio: tr('选择附加音轨'), image: tr('选择单物件贴图') });
const ext = name => name.slice(name.lastIndexOf('.')).toLowerCase();
export const isUnsupported = e => ['SecurityError','NotSupportedError','TypeError'].includes(e.name);
const bytes = n => (n/1048576).toFixed(2) + ' MiB';

function readFiles(files) {
    return Array.from(files, file => ({ file, name: file.name, path: file.webkitRelativePath || file.name }));
}
async function handles(list) {
    const entries = [];
    for (const h of list) {
        if (h.kind === 'directory') {
            for await (const child of h.values()) {
                if (child.kind === 'file' && extensions.project.includes(ext(child.name)))
                    entries.push({ name: child.name, path: child.name, handle: child, directory: h });
            }
        } else entries.push({ name: h.name, path: h.name, handle: h });
    }
    return entries;
}
const packageHint = () => tr('Toy 仅支持打开单个 .maiz 谱面包，可在桌面版或网页版的文件菜单中导出。');
function requirePackage(items) {
    const item = items?.[0];
    if (items?.length !== 1 || item.directory || item.path !== item.name || ext(item.name) !== '.maiz')
        throw Error(packageHint());
}
export async function dropped(transfer) {
    const fallback = readFiles(transfer.files);
    const selections = [...transfer.items].filter(i => i.kind === 'file');
    if (isToy) {
        if (selections.some(s => s.webkitGetAsEntry?.()?.isDirectory)) throw Error(packageHint());
        requirePackage(fallback);
        return fallback;
    }
    if (selections.length && selections.every(i => i.getAsFileSystemHandle)) {
        try {
            const list = await Promise.all(selections.map(i => i.getAsFileSystemHandle()));
            if (list.every(Boolean)) return await handles(list);
        } catch { /* 拖入不提供持久权限时，仍可用 File 打开本机副本。 */ }
    }
    return fallback;
}

async function browse(kind, directory) {
    const accept = extensions[kind];
    try {
        if (directory && window.showDirectoryPicker)
            return await handles([await window.showDirectoryPicker({ mode: 'read' })]);
        if (!directory && window.showOpenFilePicker) {
            const list = await window.showOpenFilePicker({ multiple: !isToy && kind === 'project', excludeAcceptAllOption: isToy,
                types: [{ description: heads()[kind], accept: { 'application/octet-stream': accept } }] });
            return await handles(list);
        }
    } catch (e) { if (!isUnsupported(e)) throw e; }
    return new Promise(resolve => {
        const input = document.createElement('input');
        input.type = 'file';
        input.accept = accept.join(',');
        input.multiple = !isToy && kind === 'project';
        if (directory) input.webkitdirectory = true;
        input.oncancel = () => resolve(null);
        input.onchange = () => resolve(readFiles(input.files));
        input.click();
    });
}

export async function pick(kind) {
    if (isToy && (kind === 'directory' || kind === 'review')) throw Error(packageHint());
    if (kind === 'directory') return browse('project',true);
    const list = extensions[kind];
    return new Promise(resolve => {
        const { body, foot, status, dialog } = panel(heads()[kind], 'browser');
        let selected = [], page = 0;
        const nav = node('nav'), results = node('article'), filter = field(tr('筛选已选择的文件'));
        const caption = node('p'), pager = node('div'), selectedName = node('span');
        const open = button(tr('打开'), () => {
            if (selected.length) { resolve(selected); dialog.close(); }
            else load(false);
        }, 'primary');
        function render() {
            const query = filter.value.trim().toLowerCase();
            const labels = selected.filter(v => v.name.toLowerCase().includes(query));
            results.replaceChildren();
            if (!selected.length) {
                const text = isToy && (kind === 'project' || kind === 'compare') ? packageHint() :
                    kind === 'project' ? tr('选择谱面包，或同时选择谱面、音乐和背景。含 Alpha 素材时可选择项目目录。') : tr('请从设备上选择文件。');
                results.append(node('p', text));
            } else for (const entry of labels.slice(page*10, page*10+10)) {
                const row = button(entry.name, () => {
                    if (kind === 'project' && project.includes(ext(entry.name))) {
                        selected = selected.filter(e => e === entry || !project.includes(ext(e.name)));
                        page = 0;
                        render();
                    }
                    selectedName.textContent = entry.name;
                });
                row.ondblclick = () => open.click();
                results.append(row);
            }
            caption.textContent = labels.length ? (page*10+1) + ' – ' + Math.min(page*10+10,labels.length) + '　 /　 ' + labels.length : '';
            selectedName.textContent = selected.find(e => project.includes(ext(e.name)))?.name || selected[0]?.name || tr('请选择文件');
        }
        async function load(directory) {
            try {
                const next = await browse(kind,directory);
                if (!next) return;
                if (isToy && (kind === 'project' || kind === 'compare')) requirePackage(next);
                selected = next;
                page = 0;
                filter.value = '';
                render();
            } catch (e) { if (e.name !== 'AbortError') status.textContent = e.message; }
        }
        filter.oninput = () => { page = 0; render(); };
        nav.append(button(tr('选择文件'), () => load(false)));
        if (!isToy && kind === 'project') nav.append(button(tr('项目目录'), () => load(true)));
        pager.append(caption, button(tr('上一页'), () => { page = Math.max(0,page-1); render(); }),
            button(tr('下一页'), () => { if ((page+1)*10 < selected.filter(e => e.name.toLowerCase().includes(filter.value.toLowerCase())).length) page++; render(); }));
        const name = node('div');
        name.append(node('strong',tr('文件名')), selectedName);
        body.append(filter, nav, results, pager, name, node('small', list.map(x => x.toUpperCase()).join('　')));
        if (alphaTypes[kind]) body.append(node('small', tr('谱面中写入文件名，导出 .maiz 时可附带正在引用的素材。')));
        foot.append(button(tr('取消'), () => dialog.close()),open);
        dialog.onclose = () => resolve(null);
        render();
    });
}
async function asFile(item) { return item?.file || item?.handle?.getFile(); }
async function readText(file) {
    if (file.size > 8*1024*1024) throw Error(tr('谱面文件超过 8 MiB'));
    const raw = await file.arrayBuffer();
    const text = new TextDecoder('utf-8', { fatal: true }).decode(raw);
    if (text.includes('\0') || !/^[ \t]*&inote_[1-7][ \t]*=/im.test(text)) throw Error(tr('未找到有效的 &inote_1 至 &inote_7 谱面字段'));
    return { text, stamp: { bytes: file.size, modified: file.lastModified, text } };
}
function findMedia(items, types, names, referenced) {
    const list = items.filter(x => types.includes(ext(x.name)));
    const remaining = referenced ? list.filter(x => !referenced.has(assetKey(x.name))) : list;
    return names.map(name => list.find(f => f.name.toLowerCase() === name)).find(Boolean) ??
        (remaining.length === 1 ? remaining[0] : undefined);
}
export async function readSelection(items, kind = 'project') {
    if (!items?.length) throw Error(tr('没有选择可用的文件'));
    const first = ext(items[0].name);
    if (kind === 'osz' || kind === 'video-project' ||
        (!isToy && kind === 'project' && items.length === 1 && (first === '.osz' || video.includes(first)))) {
        const osz = kind === 'osz' || kind === 'project' && first === '.osz';
        const file = items.length === 1 && await asFile(items[0]);
        if (!file || !(osz ? first === '.osz' : video.includes(first)) || ext(file.name) !== first)
            throw Error(osz ? tr('请选择一个 .osz 曲包') : tr('请选择一个带音轨的视频'));
        return createFromFile(file, osz);
    }
    if (kind === 'music' || kind === 'background' || kind === 'video') {
        if (items.length !== 1 || !extensions[kind].includes(ext(items[0].name))) throw Error(tr('请选择匹配的媒体文件'));
        const file = await asFile(items[0]);
        if (!file || !extensions[kind].includes(ext(file.name))) throw Error(tr('请选择匹配的媒体文件'));
        // Setup 保存的是当前项目的独立副本，保留字节、格式和时间，原文件名不变。
        if (kind === 'music') return { media: { music: file } };
        const name = (kind === 'video' ? 'pv' : 'bg') + ext(file.name);
        return { media: { [kind]: new File([file], name, { type:file.type, lastModified:file.lastModified }) } };
    }
    if (isToy) {
        if (kind !== 'project' && kind !== 'compare') throw Error(packageHint());
        requirePackage(items);
    }
    const charts = items.filter(item => project.includes(ext(item.name)));
    const chart = charts.find(x => /^maidata\.txt$/i.test(x.name)) || charts.find(x => /^majdata\.txt$/i.test(x.name))
        || (charts.length === 1 ? charts[0] : undefined);
    if (!chart && charts.length) throw Error(tr('请选择一个谱面文件或谱面包'));
    const file = await asFile(chart);
    if (isToy && chart && (!file || ext(file.name) !== '.maiz')) throw Error(packageHint());
    if (file && ext(file.name) !== '.txt') {
        const record = await unpack(file, kind === 'compare' ? () => false : preview =>
            choose(tr('导入谱面包'), preview.Title + tr('　·　难度 ') + preview.Level + '\n' +
                preview.Items.map(it => (it.RelativePath ? 'Alpha　' + it.RelativePath : it.Name) + '　' + bytes(it.Bytes)).join('\n'),
            [[tr('取消'),null],[tr('只导入谱面'),false],[tr('包含素材'),true,'primary']]));
        if (record) record.folder = file.name;
        return record;
    }
    const result = { media: {} };
    if (file) {
        Object.assign(result, await readText(file));
        result.handle = chart.handle;
        result.folder = chart.directory?.name || chart.path.split('/').at(-2) || file.name;
        if (kind === 'compare') return result;
    }
    const peers = !chart ? items : items.filter(i => i.directory === chart.directory &&
        i.path.slice(0,-i.name.length) === chart.path.slice(0,-chart.name.length));
    let referenced;
    if (file) {
        const assets = await collectAssets(studio.AlphaAssetNames(result.text), items, chart);
        referenced = assets.referenced;
        if (assets.entries.length) result.media.alpha = assets.entries;
        if (assets.skipped) result.skipped = assets.skipped;
    }
    for (const [key, types, names] of [
        ['music',audio,audio.map(e => 'track'+e)],
        ['background',image,['bg.jpg','bg.png','bg.jpeg','maidata.png','cover.jpg']],
        ['video',video,[...video.map(e => 'pv'+e),...video.flatMap(e => ['mv'+e,'bg'+e])]]
    ]) {
        const entry = findMedia(peers,types,names,referenced);
        if (entry) result.media[key] = await asFile(entry);
    }
    if (file) return result;
    if (!result.media.music && !result.media.background && !result.media.video) throw Error(tr('请选择谱面、音乐、图片或视频'));
    if (!result.media.music && kind === 'project') throw Error(tr('请选择 maidata.txt、majdata.txt 或谱面包'));
    if (kind === 'project') result.text = editor.NewSong(result.media.music.name.replace(/\.[^.]+$/,''));
    return result;
}

function requireExportName(name) {
    if (isToy && ext(name) !== '.maiz') throw Error(tr('Toy 仅支持导出 .maiz 谱面包'));
}
export async function pickSave(name) {
    requireExportName(name);
    if (!window.showSaveFilePicker) return null;
    try {
        const suffix = ext(name);
        return await window.showSaveFilePicker({ suggestedName: name, types: [
            { description: 'MaiEditor　' + suffix, accept: { 'application/octet-stream': [suffix] } }
        ] });
    } catch (e) { if (!isUnsupported(e)) throw e; return null; }
}
export async function writeOriginal(handle, blob, expected) {
    requireExportName(handle.name);
    if (handle.requestPermission && await handle.requestPermission({ mode: 'readwrite' }) !== 'granted')
        throw Error(tr('未获得写入授权，原文件没有改动'));
    if (expected) {
        const before = await handle.getFile();
        if (before.size !== expected.bytes || before.lastModified !== expected.modified || await before.text() !== expected.text)
            return null;
    }
    const writer = await handle.createWritable();
    try { await writer.write(blob); await writer.close(); }
    catch (error) { await writer.abort?.().catch(() => {}); throw error; }
    const actual = await handle.getFile();
    if (actual.size !== blob.size) throw Error(tr('写入后长度校验失败，请另存为'));
    if (ext(handle.name) === '.txt') {
        const text = await actual.text();
        if (text !== await blob.text()) throw Error(tr('写入后内容校验失败，请另存为'));
        return { bytes: actual.size, modified: actual.lastModified, text };
    }
    return true;
}
export function download(blob, name) {
    requireExportName(name);
    const a = document.createElement('a');
    a.download = name;
    a.href = URL.createObjectURL(blob);
    a.hidden = true;
    document.body.append(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 60000);
}
export async function copy(text) {
    if (isToy) throw Error(tr('Toy 仅支持导出 .maiz 谱面包'));
    try { await navigator.clipboard.writeText(text); return true; }
    catch {
        const { body, foot, dialog } = panel(tr('复制谱面文本'));
        const area = node('textarea');
        area.readOnly = true;
        area.value = text;
        area.style.cssText = 'width:100%;height:430px;background:var(--input)';
        body.append(area);
        foot.append(button(tr('全选'), () => area.select()),button(tr('完成'), () => dialog.close(), 'primary'));
        area.select();
        return false;
    }
}
