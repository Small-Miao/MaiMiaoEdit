import { choose, panel, button, node, field } from './dialogs.js';
import { unpack } from './archives.js';
import { editor, studio } from './core.js';
import { alphaTypes, assetKey, collectAssets } from './alpha-files.js';
import { isToy } from './platform.js';

const audio = ['.mp3','.ogg','.wav','.flac'];
const video = ['.mp4','.m4v','.webm','.mkv','.mov','.avi'];
const image = ['.png','.jpg','.jpeg'];
const project = isToy ? ['.maiz'] : ['.txt','.maiz','.maireview'];
const extensions = { ...alphaTypes, music: audio, background: image, video, compare: isToy ? project : ['.txt','.maiz'],
    project: isToy ? project : [...project,'.mme',...audio,...image,...video,...alphaTypes.font], review: ['.maireview'] };
const heads = { music: '载入音乐', background: '选择背景图 BG', video: '选择背景视频 PV', compare: isToy ? '选择 .maiz 原稿' : '选择旧版 maidata.txt',
    project: isToy ? '打开 .maiz 谱面包' : '打开谱面、音乐或谱面包', review: '打开审阅包', font: '选择字幕字体',
    overlay: '选择叠加图片或视频', audio: '选择附加音轨', image: '选择单物件贴图' };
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
const packageHint = 'Toy 仅支持打开单个 .maiz 谱面包，可在桌面版或网页版的文件菜单中导出。';
function requirePackage(items) {
    const item = items?.[0];
    if (items?.length !== 1 || item.directory || item.path !== item.name || ext(item.name) !== '.maiz')
        throw Error(packageHint);
}
export async function dropped(transfer) {
    const fallback = readFiles(transfer.files);
    const selections = [...transfer.items].filter(i => i.kind === 'file');
    if (isToy) {
        if (selections.some(s => s.webkitGetAsEntry?.()?.isDirectory)) throw Error(packageHint);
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
                types: [{ description: heads[kind], accept: { 'application/octet-stream': accept } }] });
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
    if (isToy && (kind === 'directory' || kind === 'review')) throw Error(packageHint);
    if (kind === 'directory') return browse('project',true);
    const list = extensions[kind];
    return new Promise(resolve => {
        const { body, foot, status, dialog } = panel(heads[kind], 'browser');
        let selected = [], page = 0;
        const nav = node('nav'), results = node('article'), filter = field('筛选已选择的文件');
        const caption = node('p'), pager = node('div'), selectedName = node('span');
        const open = button('打开', () => {
            if (selected.length) { resolve(selected); dialog.close(); }
            else load(false);
        }, 'primary');
        function render() {
            const query = filter.value.trim().toLowerCase();
            const labels = selected.filter(v => v.name.toLowerCase().includes(query));
            results.replaceChildren();
            if (!selected.length) {
                const text = isToy && (kind === 'project' || kind === 'compare') ? packageHint :
                    kind === 'project' ? '选择谱面包，或同时选择谱面、音乐和背景。含 Alpha 素材时可选择项目目录。' : '请从设备上选择文件。';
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
            selectedName.textContent = selected.find(e => project.includes(ext(e.name)))?.name || selected[0]?.name || '请选择文件';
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
        nav.append(button('选择文件', () => load(false)));
        if (!isToy && kind === 'project') nav.append(button('项目目录', () => load(true)));
        pager.append(caption, button('上一页', () => { page = Math.max(0,page-1); render(); }),
            button('下一页', () => { if ((page+1)*10 < selected.filter(e => e.name.toLowerCase().includes(filter.value.toLowerCase())).length) page++; render(); }));
        const name = node('div');
        name.append(node('strong','文件名'), selectedName);
        body.append(filter, nav, results, pager, name, node('small', list.map(x => x.toUpperCase()).join('　')));
        if (alphaTypes[kind]) body.append(node('small', '谱面中写入文件名，导出 .maiz 时可附带正在引用的素材。'));
        foot.append(button('取消', () => dialog.close()),open);
        dialog.onclose = () => resolve(null);
        render();
    });
}
async function asFile(item) { return item?.file || item?.handle?.getFile(); }
async function readText(file) {
    if (file.size > 8*1024*1024) throw Error('谱面文件超过 8 MiB');
    const raw = await file.arrayBuffer();
    const text = new TextDecoder('utf-8', { fatal: true }).decode(raw);
    if (text.includes('\0') || !/^[ \t]*&inote_[1-7][ \t]*=/im.test(text)) throw Error('未找到有效的 &inote_1 至 &inote_7 谱面字段');
    return { text, stamp: { bytes: file.size, modified: file.lastModified, text } };
}
function findMedia(items, types, names, referenced) {
    const list = items.filter(x => types.includes(ext(x.name)));
    const remaining = referenced ? list.filter(x => !referenced.has(assetKey(x.name))) : list;
    return names.map(name => list.find(f => f.name.toLowerCase() === name)).find(Boolean) ??
        (remaining.length === 1 ? remaining[0] : undefined);
}
export async function readSelection(items, kind = 'project') {
    if (!items?.length) throw Error('没有选择可用的文件');
    if (kind === 'music' || kind === 'background' || kind === 'video') {
        if (items.length !== 1 || !extensions[kind].includes(ext(items[0].name))) throw Error('请选择匹配的媒体文件');
        const file = await asFile(items[0]);
        if (!file || !extensions[kind].includes(ext(file.name))) throw Error('请选择匹配的媒体文件');
        return { media: { [kind]: file } };
    }
    if (isToy) {
        if (kind !== 'project' && kind !== 'compare') throw Error(packageHint);
        requirePackage(items);
    }
    const charts = items.filter(item => project.includes(ext(item.name)));
    const chart = charts.find(x => /^maidata\.txt$/i.test(x.name)) || charts.find(x => /^majdata\.txt$/i.test(x.name))
        || (charts.length === 1 ? charts[0] : undefined);
    if (!chart && charts.length) throw Error('请选择一个谱面文件或谱面包');
    const file = await asFile(chart);
    if (isToy && chart && (!file || ext(file.name) !== '.maiz')) throw Error(packageHint);
    if (file && ext(file.name) !== '.txt') {
        const record = await unpack(file, kind === 'compare' ? () => false : preview =>
            choose('导入谱面包', preview.Title + '　·　难度 ' + preview.Level + '\n' +
                preview.Items.map(it => (it.RelativePath ? 'Alpha　' + it.RelativePath : it.Name) + '　' + bytes(it.Bytes)).join('\n'),
            [['取消',null],['只导入谱面',false],['包含素材',true,'primary']]));
        if (record) record.folder = file.name;
        return record;
    }
    const result = { media: {} };
    if (file) {
        Object.assign(result, await readText(file));
        result.handle = chart.handle;
        result.directory = chart.directory;
        result.folder = chart.directory?.name || chart.path.split('/').at(-2) || file.name;
        if (kind === 'compare') return result;
    }
    const peers = !chart ? items : items.filter(i => i.directory === chart.directory &&
        i.path.slice(0,-i.name.length) === chart.path.slice(0,-chart.name.length));
    let referenced;
    if (file) {
        const sideName = file.name.replace(/\.txt$/i,'.mme').toLowerCase();
        const side = peers.find(item => item.name.toLowerCase() === sideName);
        if (side) {
            const f = await asFile(side);
            if (f.size > 64 * 1024 * 1024) throw Error('伴随工程超过 64 MiB');
            result.companion = new TextDecoder('utf-8',{fatal:true}).decode(await f.arrayBuffer());
            result.sideStamp = { bytes:f.size,modified:f.lastModified,text:result.companion };
        }
        const assets = await collectAssets(studio.AlphaAssetNames(result.text), items, chart);
        referenced = assets.referenced;
        if (assets.entries.length) result.media.alpha = assets.entries;
        if (assets.skipped) result.skipped = assets.skipped;
    }
    for (const [key, types, names] of [
        ['music',audio,audio.map(e => 'track'+e)],
        ['background',image,['bg.jpg','bg.png','bg.jpeg','maidata.png','cover.jpg']],
        ['video',video,video.flatMap(e => ['pv'+e,'mv'+e,'bg'+e])]
    ]) {
        const entry = findMedia(peers,types,names,referenced);
        if (entry) result.media[key] = await asFile(entry);
    }
    if (file) return result;
    if (!result.media.music && !result.media.background && !result.media.video) throw Error('请选择谱面、音乐、图片或视频');
    if (!result.media.music && kind === 'project') throw Error('请选择 maidata.txt、majdata.txt 或谱面包');
    if (kind === 'project') result.text = editor.NewSong(result.media.music.name.replace(/\.[^.]+$/,''));
    return result;
}

function requireExportName(name) {
    if (isToy && ext(name) !== '.maiz') throw Error('Toy 仅支持导出 .maiz 谱面包');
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
        throw Error('未获得写入授权，原文件没有改动');
    if (expected) {
        const before = await handle.getFile();
        if (before.size !== expected.bytes || before.lastModified !== expected.modified || await before.text() !== expected.text)
            return null;
    }
    const writer = await handle.createWritable();
    try { await writer.write(blob); await writer.close(); }
    catch (error) { await writer.abort?.().catch(() => {}); throw error; }
    const actual = await handle.getFile();
    if (actual.size !== blob.size) throw Error('写入后长度校验失败，请另存为');
    if (['.txt','.mme'].includes(ext(handle.name))) {
        const text = await actual.text();
        if (text !== await blob.text()) throw Error('写入后内容校验失败，请另存为');
        return { bytes: actual.size, modified: actual.lastModified, text };
    }
    return true;
}
// File System Access 没有跨文件提交。先核对两个版本，再备份原文；任一写入失败则还原本次已写入的文件。
export async function writeProjectPair(handle,directory,chart,companion,expected,expectedSide) {
    if (isToy || !directory) throw Error('请从项目文件夹打开或导出带工程源的 .maiz');
    const name = handle.name.replace(/\.txt$/i,'.mme');
    const read = async h => {
        const file = await h.getFile();
        return { bytes:file.size, modified:file.lastModified, text:await file.text() };
    };
    const same = (a,b) => a?.bytes === b?.bytes && a?.modified === b?.modified && a?.text === b?.text;
    const before = await read(handle);
    if (expected && !same(before,expected)) return null;
    let side = null, old = null;
    try { side = await directory.getFileHandle(name); old = await read(side); }
    catch (e) { if (e.name !== 'NotFoundError') throw e; }
    if (!same(old,expectedSide)) return null;
    if (directory.requestPermission && await directory.requestPermission({mode:'readwrite'}) !== 'granted')
        throw Error('需要文件夹写入权限才能同时保存标准谱和工程源');
    const suffix = '.' + Date.now() + '-' + crypto.randomUUID().slice(0,8) + '.bak';
    const saveBackup = async (name,file) => {
        const backup = await directory.getFileHandle(name+suffix,{create:true});
        await writeOriginal(backup,file);
        return backup.getFile();
    };
    const backupChart = await saveBackup(handle.name,await handle.getFile());
    const backupSide = old ? await saveBackup(name,await side.getFile()) : null;
    let attempt = false, attemptSide = false, created = false, sideBefore = old;
    try {
        if (!side) {
            side = await directory.getFileHandle(name,{create:true});
            sideBefore = await read(side);
            if (sideBefore.bytes !== 0) return null;
            created = true;
        }
        attempt = true;
        const stamp = await writeOriginal(handle,chart,before);
        if (!stamp) {
            if (created && !(await side.getFile()).size) await directory.removeEntry(name);
            return null;
        }
        attemptSide = true;
        const sideStamp = await writeOriginal(side,new Blob([companion],{type:'application/json'}),sideBefore);
        if (!sideStamp) throw Error('工程文件已在外部改变');
        return { stamp,sideStamp };
    } catch (e) {
        const undo = async (file, expectedText, previous) => {
            const current = await read(file);
            if (current.text !== expectedText) return;
            if (!await writeOriginal(file,previous,current)) throw Error('恢复前文件再次发生变化');
        };
        const restores = [];
        if (attempt) restores.push(undo(handle,await chart.text(),backupChart));
        if (old && attemptSide) restores.push(undo(side,companion,backupSide));
        if (created) restores.push((async () => {
            const pending = await read(side);
            if (!pending.bytes || pending.text === companion) await directory.removeEntry(name);
        })());
        const result = await Promise.allSettled(restores);
        if (result.some(r => r.status === 'rejected')) throw Error('恢复失败，请使用同目录备份 ' + suffix);
        throw e;
    }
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
    if (isToy) throw Error('Toy 仅支持导出 .maiz 谱面包');
    try { await navigator.clipboard.writeText(text); return true; }
    catch {
        const { body, foot, dialog } = panel('复制谱面文本');
        const area = node('textarea');
        area.readOnly = true;
        area.value = text;
        area.style.cssText = 'width:100%;height:430px;background:var(--input)';
        body.append(area);
        foot.append(button('全选', () => area.select()),button('完成', () => dialog.close(), 'primary'));
        area.select();
        return false;
    }
}
