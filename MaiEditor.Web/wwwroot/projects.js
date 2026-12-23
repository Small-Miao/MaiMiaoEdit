import { editor, studio } from './core.js';
import { pack } from './archives.js';
import { button, choose, confirmAction, node, panel } from './dialogs.js';
import { pick, dropped, readSelection, pickSave, writeOriginal, writeProjectPair, download, copy } from './files.js';
import { records, retrieve, remember, read, write, saveBackdrops, randomId, storageMessage } from './local.js';
import { appendAsset, assetKey, selectedAsset } from './alpha-files.js';
import { checkClip, prepareAlpha } from './alpha-media.js';
import { isToy } from './platform.js';
import { recentCover, setRecentCovers } from './canvas.js';

export const snapshot = (exported = false) => JSON.parse(studio.Snapshot(exported));
function exampleMusic() {
    return new File([editor.ExampleAudio()], 'Starlight.wav', { type: 'audio/wav' });
}
function normalise(s) {
    const { title, artist, text, position, level, review, reviewing, chartDirty, reviewDirty } = s;
    return { title, artist, text, position, level, levels: s.levels, reviewing, chartDirty, reviewDirty, baseline: s.baseline, companion:s.companion, workingCopy:s.workingCopy,
        review: review && { ...review, After: text, Level: level, Position: position } };
}
function fileName(title, suffix) {
    return (title.replace(/[<>:"/\\|?*\u0000-\u001f]/g,'_').trim().slice(0,96) || 'MaiEditor') + suffix;
}
const sizeLabel = bytes => (bytes / 1048576).toFixed(2) + ' MiB';
function selectMedia(files, review, text, hasProject) {
    const references = review ? [] : studio.AlphaAssetNames(text);
    return new Promise(resolve => {
        const { dialog, body, foot } = panel(review ? '保存审阅包' : '导出谱面包', 'export');
        body.append(node('p', review ? '包含原稿、新版和批注。选择是否附带音乐。' : '保留全部难度与审阅记录。请选择要随包导出的素材。'));
        const options = [];
        function option(slot, file, title) {
            const label = node('label');
            const input = node('input');
            input.type = 'checkbox';
            input.checked = true;
            label.append(input, node('span', title));
            body.append(label);
            options.push([input,slot,file]);
        }
        if (hasProject && !review) {
            option('includeProject',true,'附带工程源 .mme　·　图层、宏和自动化曲线');
            options.at(-1)[0].checked = false;
        }
        for (const [slot, label] of [['music','音乐'], ['background','BG'], ['video','PV']]) {
            const file = files[slot];
            if (file && (!review || slot === 'music')) option(slot, file, label + '　' + file.name + '　·　' + sizeLabel(file.size));
        }
        if (references.length) {
            const available = new Map((files.alpha || []).map(entry => [assetKey(entry.path),entry]));
            const included = [], missing = [], seen = new Set();
            for (const path of references) {
                const key = assetKey(path);
                if (key && seen.has(key)) continue;
                seen.add(key);
                const entry = key && available.get(key);
                if (entry) included.push(entry);
                else if (!['Allerta-Regular.ttf','NotoSansSC-VF.ttf'].includes(path))
                    missing.push(key ? path : '不支持的路径');
            }
            if (included.length) {
                const total = included.reduce((sum, item) => sum + item.file.size, 0);
                option('alpha', included, 'Alpha 素材　·　' + included.length + ' 个　·　' + sizeLabel(total));
            }
            if (included.length || missing.length) {
                const details = node('details');
                details.append(node('summary', '查看 Alpha 清单' + (missing.length ? '　·　缺少 ' + missing.length + ' 个素材' : '')));
                for (const { path, file } of included) details.append(node('p', path + '　·　' + sizeLabel(file.size)));
                for (const path of missing) details.append(node('p', '未附带　·　' + path));
                body.append(details);
            }
        }
        dialog.onclose = () => resolve(null);
        foot.append(button('取消', () => dialog.close()),button('导出', () => {
            resolve(Object.fromEntries(options.filter(([box]) => box.checked).map(([,slot,file]) => [slot,file])));
            dialog.close();
        },'primary'));
    });
}
function selectRecovery(rows) {
    return new Promise(resolve => {
        const { dialog, body, foot } = panel('恢复编辑副本', 'recovery');
        for (const item of rows.sort((a,b) => b.opened - a.opened)) {
            const b = button(item.title + '　·　' + new Date(item.opened).toLocaleString() +
                (item.raw != null ? '　·　Simai 输入' : ''), () => { resolve(item.id); dialog.close(); });
            body.append(b);
        }
        dialog.onclose = () => resolve(null);
        foot.append(button('取消', () => dialog.close()));
    });
}

export class Projects {
    item = null;
    media = {};
    raw = null;
    busy = false;
    #saving = false;
    #pending;
    #exampleId;
    #timer;
    #reported = false;
    constructor(audio, notice) {
        this.audio = audio;
        this.notice = notice;
    }
    get id() { return this.item?.id; }
    get dirty() { return this.raw != null || studio.HasChanges(); }
    async start() {
        const flush = () => {
            if (this.item && this.dirty) this.recover(snapshot(), true);
        };
        document.addEventListener('visibilitychange', () => { if (document.hidden) flush(); });
        window.addEventListener('pagehide', flush);
        window.addEventListener('beforeunload', e => {
            if (!this.dirty && !this.#saving) return;
            flush();
            e.preventDefault();
            e.returnValue = true;
        });
        window.addEventListener('dragover', e => { if (e.dataTransfer.types.includes('Files')) e.preventDefault(); });
        window.addEventListener('drop', e => {
            if (!e.dataTransfer.types.includes('Files')) return;
            e.preventDefault();
            if (document.querySelector('dialog[open], #inputs input')) return;
            this.run(async () => {
                const files = await dropped(e.dataTransfer);
                if (this.dirty && !await confirmAction('切换项目？','新文件打开后，当前修改会留在恢复副本中。','继续')) return;
                await this.open(files);
            });
        });
        await this.recent();
    }
    async run(action) {
        if (this.busy) { this.notice('正在处理文件，请稍候'); return; }
        this.busy = true;
        try { return await action(); }
        catch (e) {
            if (e.name !== 'AbortError') this.notice(storageMessage(e));
            if (this.item && this.dirty) this.recover(snapshot(),true);
        } finally { this.busy = false; }
    }
    async recent() {
        try {
            const [list,drafts] = await Promise.all([records(),read('drafts')]);
            // 早期版本会自动记下示例。仅隐藏仍与内置正文完全相同且没有保存记录的条目。
            const visible = list.filter(r => !r.hidden && !(r.folder === '内置示例' && r.stamp === undefined &&
                !r.handle && !r.review && !r.chartDirty && typeof r.text === 'string' && editor.IsBuiltinExample(r.text)));
            const covers = setRecentCovers(visible);
            studio.SetRecent(JSON.stringify(visible.map(({id,title,artist,opened,folder,levels,level}, i) =>
                ({ id, title, artist, opened: new Date(opened).toLocaleString([], { month:'2-digit', day:'2-digit', hour:'2-digit', minute:'2-digit', hour12:false }),
                    folder: folder || '本机副本', levels: levels ?? (level ? 1 << level : 0), cover: covers[i] }))), drafts.length > 0);
        } catch (e) { this.problem(e); }
    }
    problem(e) {
        if (this.#reported) return;
        this.#reported = true;
        this.notice('无法保留本机副本，' + storageMessage(e));
    }
    recover(s, immediate = false) {
        if (!this.item || s.project !== this.item.project) return;
        clearTimeout(this.#timer);
        if (!s.dirty && this.raw == null) {
            if (this.#pending === this.id) {
                this.#pending = undefined;
                write([['drafts',this.id]]).catch(e => this.problem(e));
            }
            return;
        }
        const { handle, stamp, directory, sideStamp, ...record } = this.item;
        const draft = { ...record, ...normalise(s), opened: Date.now(), raw: this.raw };
        // 只记下内置音轨来源，撤销到初始状态时不会留下无主的 WAV。
        if (this.id === this.#exampleId) draft.exampleMusic = true;
        const persist = () => {
            this.#pending = draft.id;
            write([['drafts',draft.id,draft]]).catch(e => this.problem(e));
        };
        if (immediate) persist();
        else this.#timer = setTimeout(persist, 140);
    }
    rawChanged(value) {
        this.raw = value;
        this.recover(snapshot());
    }
    async example(enabled) {
        const initial = snapshot();
        this.item = { project: initial.project, id: randomId(), folder: '本机副本' };
        this.#exampleId = enabled ? this.id : undefined;
        this.raw = null;
        this.media = enabled ? { music: exampleMusic() } : {};
        const files = this.media;
        this.audio.install({},initial.position);
        const next = await this.audio.prepare(files);
        if (this.item.project !== initial.project) { this.audio.dispose(next); return; }
        this.install(next, this.audio.time);
        // 与桌面一致，打开内置示例不写入最近项目。用户编辑后仍可恢复、保存为本机副本。
        if (!enabled) this.recover(initial, true);
    }
    install(prepared, time) {
        const files = this.media = prepared.files;
        this.audio.install(prepared, time);
        if (this.item) this.item.thumbnail = recentCover(prepared.background);
        studio.Media(files.music?.name || '', this.audio.duration, files.background?.name || '', files.video?.name || '', '');
        this.audio.update(false,time);
    }
    async load(record, recovery = false) {
        const prior = snapshot();
        const useExample = recovery && record.exampleMusic && !record.media?.music;
        if (useExample) record = { ...record, media: { ...record.media, music: exampleMusic() } };
        let prepared;
        try { prepared = await this.audio.prepare(record.media || {}); }
        catch (error) {
            if (!await confirmAction('素材无法读取',error.message + '。要保留素材并仅打开谱面吗？','打开谱面')) return false;
            prepared = await this.audio.prepare({});
            prepared.files = record.media;
        }
        const now = snapshot();
        if (prior.project !== now.project || prior.text !== now.text || prior.companion !== now.companion || prior.reviewDirty !== now.reviewDirty ||
            JSON.stringify(prior.review?.Marks) !== JSON.stringify(now.review?.Marks)) {
            this.audio.dispose(prepared);
            throw Error('等待期间当前谱面已变化，请重新选择文件');
        }
        if (this.item && this.dirty) this.recover(prior, true);
        try {
            const open = () => studio.OpenWithProject(record.text, record.level || 0, record.position || 0,
                record.review ? JSON.stringify(record.review) : '', record.chartDirty ? record.baseline ?? '' : null,
                record.companion ?? null,!!record.workingCopy);
            try { open(); }
            catch (error) {
                if (record.companion == null || snapshot().project !== prior.project) throw error;
                if (!await confirmAction('无法读取伴随工程','原文件将保留。可以只用标准谱打开独立副本，另行保存。\n' +
                    (error.message || '').split('\n')[0].slice(0,220),'打开独立副本')) {
                    this.audio.dispose(prepared);
                    return false;
                }
                const current = snapshot();
                if (current.project !== prior.project || current.text !== prior.text || current.companion !== prior.companion)
                    throw Error('当前谱面已变化，请重新打开');
                // 不保留原来的写入句柄、云端标识或恢复槽。
                record = { text:record.text,level:record.level,position:record.position,chartDirty:true,media:record.media,
                    folder:'标准谱独立副本' };
                recovery = false;
                open();
            }
            if (record.review) studio.RestorePage(record.reviewing ?? true, !!record.reviewDirty);
        } catch (e) { this.audio.dispose(prepared); throw e; }
        const s = snapshot();
        this.item = { id: record.id || randomId(), project: s.project, handle: isToy ? null : record.handle,
            stamp: isToy ? null : record.stamp, directory:isToy ? null : record.directory, sideStamp:record.sideStamp, folder: record.folder, reference: record.reference };
        this.#exampleId = useExample ? this.id : undefined;
        this.raw = recovery ? record.raw ?? null : null;
        this.#pending = recovery ? this.id : undefined;
        this.install(prepared, record.position || 0);
        if (!recovery) {
            try { await remember({ ...this.item, ...normalise(s), opened: Date.now() }, this.media); }
            catch (e) { this.problem(e); }
        }
        if (this.raw != null) studio.PreferenceCommand('text');
        else if (record.reference && !record.reference.Included && !record.media?.music)
            this.notice('审阅包未附带音乐，可在 Setup 中选择本机音轨');
        else if (editor.Validate(s.text,s.level)) this.notice('谱面包含语法错误，请打开 Simai 文本修正');
        else if (record.skipped) this.notice('有 ' + record.skipped + ' 个 Alpha 素材缺失或超限，可在 Design 中另选文件');
        return true;
    }
    async open(files, kind = 'project') {
        const prior = snapshot();
        const record = await readSelection(files,kind);
        if (!record) return;
        if (snapshot().project !== prior.project) throw Error('当前项目已经改变，请重新选择文件');
        if (kind === 'compare') {
            if (prior.review?.Marks?.length && !await confirmAction('更换原稿？','现有批注将保留原始时间和轨道，请核对对应位置。','更换')) return;
            studio.Compare(record.text);
            this.recover(snapshot(),true);
        } else if (kind === 'background' || kind === 'video') {
            await this.changeBackdrop(kind, record.media[kind]);
        } else if (kind === 'music') {
            const files = { ...this.media, ...record.media };
            const prepared = await this.audio.prepare(files);
            if (snapshot().project !== prior.project) { this.audio.dispose(prepared); return; }
            this.install(prepared, prior.position);
            if (record.media.music) {
                this.item.reference = undefined;
                this.#exampleId = undefined;
            }
            try { await write([['media',this.id,files]]); } catch (e) { this.problem(e); }
        } else await this.load(record);
    }
    async changeBackdrop(kind, file) {
        const target = this.item;
        if (!target || (kind !== 'background' && kind !== 'video')) return;
        const media = file ? await this.audio.prepareBackdrop(kind, file) : null;
        if (target !== this.item) { this.audio.dispose({ [kind]: media }); return; }
        const files = { ...this.media };
        if (file) files[kind] = file;
        else delete files[kind];
        this.media = files;
        this.audio.replaceBackdrop(kind, media, files);
        if (kind === 'background') target.thumbnail = recentCover(media);
        studio.Backdrops(files.background?.name || '', files.video?.name || '', file ? kind : '');
        try { await saveBackdrops(target.id, files, target.thumbnail); }
        catch (e) { this.problem(e); }
    }
    async attach(kind, request) {
        const target = this.item;
        try {
            await this.run(async () => {
                const choice = await pick(kind);
                if (!choice || !target || target !== this.item) return;
                const file = await selectedAsset(kind, choice[0]);
                const entries = appendAsset(this.media.alpha || [], file.name, file);
                await checkClip(kind, file);
                const prepared = await prepareAlpha(entries, this.audio.alpha.assets);
                if (prepared.failed.has(assetKey(file.name))) throw Error('无法解码所选素材或尺寸超限');
                if (target !== this.item || !studio.Reply(request.id, file.name)) return;
                this.media.alpha = entries;
                this.audio.assets.alpha = prepared;
                this.audio.alpha.install(prepared);
                try { await write([['media',this.id,this.media]]); } catch (e) { this.problem(e); }
            });
        } finally { studio.Reply(request.id, null); }
    }
    async handle(name, value) {
        if (name.startsWith('asset-')) return this.attach(name.slice(6), JSON.parse(value));
        if (name === 'recent') return this.recent();
        if (name === 'recover' || name === 'switch') return this.recover(JSON.parse(value), name === 'switch');
        if (name === 'example' || name === 'new') return this.example(name === 'example');
        if (name === 'save') return this.run(() => this.save(value));
        if (name === 'remove-media') return this.run(() => this.changeBackdrop(value));
        return this.run(async () => {
            if (name === 'forget') {
                const record = await read('projects', value);
                if (record) await write([['projects',value,{ ...record, hidden: true }]]);
                await this.recent();
            } else if (name === 'openRecent') {
                const archived = await read('drafts',value);
                if (archived && await confirmAction('发现恢复副本','此项目还有未保存的修改。要打开恢复副本吗？','恢复'))
                    return this.load(await retrieve(value,true),true);
                return this.load(await retrieve(value));
            } else if (name === 'restore') {
                const drafts = await read('drafts');
                if (!drafts.length) return this.notice('没有可恢复的本机草稿');
                const id = await selectRecovery(drafts);
                if (id) await this.load(await retrieve(id,true),true);
            } else if (name === 'open' || name === 'compare') {
                const kind = name === 'open' ? value : 'compare';
                const files = await pick(kind);
                if (files) await this.open(files,kind === 'directory' ? 'project' : kind);
            }
        });
    }
    async save(kind) {
        if (!this.item) return;
        if (isToy) {
            if (kind === 'as') kind = 'package';
            if (kind === 'review') kind = 'current';
            if (kind !== 'package' && kind !== 'current') throw Error('Toy 仅支持导出 .maiz 谱面包');
        }
        const target = this.item;
        const review = kind === 'review';
        if (!studio.CanSave()) return;
        let s = snapshot(!review && kind !== 'package');
        if ((kind === 'package' || review) && s.companion) s = snapshot(true);
        if (s.companion && kind === 'as') kind = 'package';
        if (s.project !== target.project) throw Error('正在准备项目，请稍后重试');
        if (kind === 'copy') {
            if (await copy(s.text)) this.notice('已复制谱面文本');
            return;
        }
        if (kind === 'text') {
            download(new Blob([s.text], {type:'text/plain;charset=utf-8'}),'maidata.txt');
            this.notice('已请求下载 maidata.txt，若容器不支持下载可复制谱面文本');
            return;
        }
        if (kind === 'package' || review) {
            if (review && !s.review) throw Error('请先进入 Review 建立审阅记录');
            const media = await selectMedia(this.media,review,s.text,!!s.companion);
            if (!media || target !== this.item) return;
            const name = fileName(s.title,review ? '.maireview' : '.maiz');
            const blob = await pack({ ...s, media, reference: target.reference },review);
            // 大包压缩可能消耗原来的点击授权，在 Toy 内由用户点击后立即保存。
            if (isToy && !await confirmAction('谱面包已生成', name + '　·　' + sizeLabel(blob.size), '保存 .maiz')) return;
            const handle = await pickSave(name);
            if (handle) {
                if (extMismatch(handle.name, name)) throw Error('请选择正确的文件扩展名');
                await writeOriginal(handle,blob);
            } else download(blob,name);
            if (target !== this.item) return;
            if (review) {
                await remember({ ...target, ...normalise(s), reviewDirty:false, opened:Date.now() }, this.media);
                if (target !== this.item) return;
                studio.Saved(s.project,JSON.stringify(s.review),true);
                this.recover(snapshot(),true);
            }
            this.notice((handle ? '已写入 ' : '已请求下载 ') + (review ? '审阅包，原谱面未改动' : '谱面包'));
            return;
        }
        this.#saving = true;
        try {
            let as = kind === 'as';
            const blob = new Blob([s.text], { type: 'text/plain;charset=utf-8' });
            let handle = isToy ? null : as ? await pickSave('maidata.txt') : target.handle;
            let stamp = null, sideStamp = null;
            if (s.companion && handle && !target.directory) handle = null;
            if (handle) {
                if (!/\.txt$/i.test(handle.name)) throw Error('请选择 .txt 谱面文件');
                const same = !as || target.handle && await handle.isSameEntry?.(target.handle);
                if (s.companion) {
                    const pair = await writeProjectPair(handle,target.directory,blob,s.companion,target.stamp,target.sideStamp);
                    stamp = pair?.stamp;
                    sideStamp = pair?.sideStamp;
                } else {
                    if (target.sideStamp) throw Error('此目录有伴随工程，请另存标准谱或还原工程');
                    stamp = await writeOriginal(handle,blob,same ? target.stamp : null);
                }
                if (!stamp) {
                    const choice = await choose('原文件已被修改','外部修改已保留。可另存到新文件，或保留独立的本机工作副本。',[
                        ['取消',null],['保存本机副本','local'],['另存为','as','primary']]);
                    if (!choice) return;
                    if (choice === 'as') return await this.save('as');
                    handle = null;
                    as = false;
                }
            }
            if (as && !handle) download(blob,'maidata.txt');
            if (this.item !== target) return;
            const record = { ...target, ...normalise(s), opened: Date.now(), handle, stamp, sideStamp, chartDirty: false };
            if (isToy) record.reviewDirty = false;
            const now = snapshot(true);
            const unchanged = now.text === s.text && now.companion === s.companion && (!isToy || JSON.stringify(now.review?.Marks) === JSON.stringify(s.review?.Marks));
            let local = true;
            try { await remember(record, this.media, unchanged && !record.reviewDirty); }
            catch (e) {
                if (!handle) throw e;
                local = false;
                this.notice('原文件已写入，但本机副本未保存。' + storageMessage(e));
            }
            if (target !== this.item) return;
            clearTimeout(this.#timer);
            target.handle = handle;
            target.stamp = stamp;
            target.sideStamp = sideStamp;
            // 存储写入期间还可能有不改变标准谱的图层重命名。确认工程内容也未变化。
            if (unchanged && (!s.companion || snapshot(true).companion === s.companion))
                studio.Saved(s.project,s.text,false);
            if (isToy && record.review) studio.Saved(s.project,JSON.stringify(record.review),true);
            const current = snapshot();
            if (current.dirty || this.raw != null) this.recover(current,true);
            else this.#pending = undefined;
            if (!local) return;
            const message = current.chartDirty || isToy && current.reviewDirty ? '已保存较早版本，后续修改仍需保存' :
                isToy ? '已保存本机副本，可导出 .maiz 谱面包交接' :
                handle ? '已写入 ' + handle.name + (s.companion ? ' 和工程源 .mme' : '') : as ? '已保存本机副本并请求下载，原文件未改动' : '已保存本机副本，原文件未改动';
            this.notice(message);
            if (this.afterSave) await this.afterSave(target.id,record,message);
        } finally { this.#saving = false; }
    }
}
function extMismatch(actual, expected) {
    return !actual.toLowerCase().endsWith(expected.slice(expected.lastIndexOf('.')));
}
