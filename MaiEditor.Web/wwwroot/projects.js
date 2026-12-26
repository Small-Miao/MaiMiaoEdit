import { tr, format } from './locale.js';
import { editor, studio } from './core.js';
import { pack } from './archives.js';
import { button, choose, confirmAction, node, panel } from './dialogs.js';
import { pick, dropped, readSelection, pickSave, writeOriginal, download, copy } from './files.js';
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
    return { title, artist, text, position, level, levels: s.levels, reviewing, chartDirty, reviewDirty, baseline: s.baseline,
        review: review && { ...review, After: text, Level: level, Position: position } };
}
function fileName(title, suffix) {
    return (title.replace(/[<>:"/\\|?*\u0000-\u001f]/g,'_').trim().slice(0,96) || 'MaiEditor') + suffix;
}
const sizeLabel = bytes => (bytes / 1048576).toFixed(2) + ' MiB';
function selectMedia(files, review, text) {
    const references = review ? [] : studio.AlphaAssetNames(text);
    return new Promise(resolve => {
        const { dialog, body, foot } = panel(review ? tr('保存审阅包') : tr('导出谱面包'), 'export');
        body.append(node('p', review ? tr('包含原稿、新版和批注。选择是否附带音乐。') : tr('保留全部难度与审阅记录。请选择要随包导出的素材。')));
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
        for (const [slot, label] of [['music',tr('音乐')], ['background','BG'], ['video','PV']]) {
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
                    missing.push(key ? path : tr('不支持的路径'));
            }
            if (included.length) {
                const total = included.reduce((sum, item) => sum + item.file.size, 0);
                option('alpha', included, tr('Alpha 素材　·　') + included.length + tr(' 个　·　') + sizeLabel(total));
            }
            if (included.length || missing.length) {
                const details = node('details');
                details.append(node('summary', tr('查看 Alpha 清单') + (missing.length ? tr('　·　缺少 ') + missing.length + tr(' 个素材') : '')));
                for (const { path, file } of included) details.append(node('p', path + '　·　' + sizeLabel(file.size)));
                for (const path of missing) details.append(node('p', tr('未附带　·　') + path));
                body.append(details);
            }
        }
        dialog.onclose = () => resolve(null);
        foot.append(button(tr('取消'), () => dialog.close()),button(tr('导出'), () => {
            resolve(Object.fromEntries(options.filter(([box]) => box.checked).map(([,slot,file]) => [slot,file])));
            dialog.close();
        },'primary'));
    });
}
function selectRecovery(rows) {
    return new Promise(resolve => {
        const { dialog, body, foot } = panel(tr('恢复编辑副本'), 'recovery');
        for (const item of rows.sort((a,b) => b.opened - a.opened)) {
            const b = button(item.title + '　·　' + new Date(item.opened).toLocaleString() +
                (item.raw != null ? tr('　·　Simai 输入') : ''), () => { resolve(item.id); dialog.close(); });
            body.append(b);
        }
        dialog.onclose = () => resolve(null);
        foot.append(button(tr('取消'), () => dialog.close()));
    });
}

export class Projects {
    item = null;
    media = {};
    raw = null;
    busy = false;
    #saving = false;
    #pending;
    #discarding;
    #returnAfterFile;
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
                if (this.dirty && !await confirmAction(tr('切换项目？'),tr('新文件打开后，当前修改会留在恢复副本中。'),tr('继续'))) return;
                await this.open(files);
            });
        });
        await this.recent();
    }
    async run(action) {
        if (this.busy) { this.notice(tr('正在处理文件，请稍候')); return; }
        this.busy = true;
        try {
            const result = await action();
            // 工作区先显示，最近项目的 IndexedDB 写入可能仍未完成。只处理本项目的一次返回请求。
            if (this.#returnAfterFile && this.#returnAfterFile === this.item)
                await this.returnHome(this.item.project);
            return result;
        } catch (e) {
            if (e.name !== 'AbortError') this.notice(storageMessage(e));
            if (this.item && this.dirty) this.recover(snapshot(),true);
        } finally {
            this.#returnAfterFile = undefined;
            this.busy = false;
        }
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
                    folder: folder || tr('本机副本'), levels: levels ?? (level ? 1 << level : 0), cover: covers[i] }))), drafts.length > 0);
        } catch (e) { this.problem(e); }
    }
    problem(e) {
        if (this.#reported) return;
        this.#reported = true;
        this.notice(tr('无法保留本机副本，') + storageMessage(e));
    }
    recover(s, immediate = false) {
        if (!this.item || s.project !== this.item.project || this.item === this.#discarding) return;
        clearTimeout(this.#timer);
        if (!s.dirty && this.raw == null) {
            if (this.#pending === this.id) {
                this.#pending = undefined;
                write([['drafts',this.id]]).catch(e => this.problem(e));
            }
            return;
        }
        const { handle, stamp, ...record } = this.item;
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
    async newProject() {
        const initial = snapshot();
        this.item = { project: initial.project, id: randomId(), folder: tr('本机副本') };
        this.#exampleId = this.#pending = undefined;
        this.raw = null;
        this.media = {};
        this.audio.install({},initial.position);
        const next = await this.audio.prepare(this.media);
        if (this.item?.project !== initial.project) { this.audio.dispose(next); return; }
        this.install(next, this.audio.time);
        this.recover(initial, true);
    }
    async returnHome(project) {
        if (project !== snapshot().project) return;
        if (!this.dirty) return studio.CompleteHome(project, false);
        const before = snapshot(), unchanged = this.guard(before), target = this.item;
        const choice = await choose(tr('返回起始页前保存吗？'),
            before.title + '　·　' + tr('选择「不保存」会放弃本次修改，保留上次保存的版本。'), [
                [tr('取消'),null], [tr('不保存'),'discard','danger'], [tr('保存'),'save','primary']
            ], 'return-home');
        if (!choice || !unchanged(snapshot())) return;
        if (choice === 'save') {
            if (this.raw != null) return this.notice(tr('请先在 Simai 文本中修复错误'));
            if (studio.HasReviewDraft()) return this.notice(tr('请先发送或清空审阅草稿'));
            if ((before.chartDirty || isToy) && !await this.save('current')) return;
            if (target !== this.item || snapshot().chartDirty) return;
            if (snapshot().reviewDirty && !await this.save('review')) return;
            if (target === this.item && !this.dirty) studio.CompleteHome(project, false);
            return;
        }
        // 仅撤掉这个编辑会话写入或恢复的草稿。等待存储时如果又有编辑，保留新内容。
        this.#discarding = target;
        clearTimeout(this.#timer);
        try {
            if (target && this.#pending === target.id) await write([['drafts',target.id]]);
            if (!unchanged(snapshot()) || !studio.CompleteHome(project, true)) return;
            this.item = this.raw = null;
            this.#pending = this.#exampleId = undefined;
            this.media = {};
            this.audio.install({},0);
        } finally {
            this.#discarding = undefined;
            if (this.item && target === this.item && this.dirty) this.recover(snapshot(), true);
        }
    }
    install(prepared, time, selected = '') {
        const files = this.media = prepared.files;
        this.audio.install(prepared, time);
        if (this.item) this.item.thumbnail = recentCover(prepared.background);
        studio.Media(files.music?.name || '', this.audio.duration, files.background?.name || '', files.video?.name || '', selected);
        this.audio.update(false,time);
    }
    // 选择难度和准备波形都可能跨越多次 UI 操作。除已解析的正文外也要保护还没应用的输入。
    guard(prior) {
        const { raw, item } = this;
        return now => item === this.item && raw === this.raw && prior.project === now.project &&
            prior.text === now.text && prior.reviewDirty === now.reviewDirty &&
            JSON.stringify(prior.review?.Marks) === JSON.stringify(now.review?.Marks);
    }
    async load(record, recovery = false) {
        const prior = snapshot(), unchanged = this.guard(prior);
        // 和 v0.17.0 共用浏览器存储。标准谱副本不能覆盖原工程、恢复槽或文件句柄。
        if (record.companion || record.companionFile) {
            if (!await confirmAction(tr('打开标准谱副本？'),
                tr('此记录含 v0.17.0 工程源。本版可以单独编辑已生成的标准谱，原工程和草稿会保留。'),
                tr('打开标准谱副本'))) return false;
            const { text, level, position, media, review, reviewing, reviewDirty } = record;
            record = { text, level, position, media, review, reviewing, reviewDirty, folder:tr('标准谱独立副本') };
            recovery = false;
        }
        const useExample = recovery && record.exampleMusic && !record.media?.music;
        if (useExample) record = { ...record, media: { ...record.media, music: exampleMusic() } };
        let prepared;
        try { prepared = await this.audio.prepare(record.media || {}, record.track); }
        catch (error) {
            if (record.fromSource) throw error;
            if (!await confirmAction(tr('素材无法读取'),error.message + tr('。要保留素材并仅打开谱面吗？'),tr('打开谱面'))) return false;
            prepared = await this.audio.prepare({});
            prepared.files = record.media;
        }
        if (!unchanged(snapshot())) {
            this.audio.dispose(prepared);
            throw Error(tr('等待期间当前谱面已变化，请重新选择文件'));
        }
        if (this.item && this.dirty) this.recover(prior, true);
        try {
            studio.OpenProject(record.text, record.level || 0, record.position || 0,
                record.review ? JSON.stringify(record.review) : '', record.chartDirty ? record.baseline ?? '' : null);
            if (record.review) studio.RestorePage(record.reviewing ?? true, !!record.reviewDirty);
        } catch (e) { this.audio.dispose(prepared); throw e; }
        const s = snapshot();
        this.item = { id: record.id || randomId(), project: s.project, handle: isToy ? null : record.handle,
            stamp: isToy ? null : record.stamp, folder: record.folder, reference: record.reference };
        this.#exampleId = useExample ? this.id : undefined;
        this.raw = recovery ? record.raw ?? null : null;
        this.#pending = recovery ? this.id : undefined;
        const selected = record.fromSource && (record.media.video ? 'video' : record.media.background ? 'background' : '');
        this.install(prepared, record.position || 0, selected || '');
        if (!recovery) {
            try {
                await remember({ ...this.item, ...normalise(s), opened: Date.now() }, this.media);
                if (record.notice) this.notice(record.notice);
            } catch (e) {
                if (record.fromSource) this.notice(tr('已新建，无法保留本机副本，') + storageMessage(e));
                else this.problem(e);
            }
        }
        if (this.raw != null) studio.PreferenceCommand('text');
        else if (record.reference && !record.reference.Included && !record.media?.music)
            this.notice(tr('审阅包未附带音乐，可在 Setup 中选择本机音轨'));
        else if (editor.Validate(record.text,s.level)) this.notice(tr('谱面包含语法错误，请打开 Simai 文本修正'));
        else if (record.skipped) this.notice(format('有 {0} 个 Alpha 素材缺失或超限，可在 Design 中另选文件', record.skipped));
        return true;
    }
    async open(files, kind = 'project') {
        const prior = snapshot(), unchanged = this.guard(prior);
        const record = await readSelection(files,kind);
        if (!record) return;
        const now = snapshot();
        if (now.project !== prior.project || record.fromSource && !unchanged(now))
            throw Error(tr('当前项目已经改变，请重新选择文件'));
        if (kind === 'compare') {
            if (prior.review?.Marks?.length && !await confirmAction(tr('更换原稿？'),tr('现有批注将保留原始时间和轨道，请核对对应位置。'),tr('更换'))) return;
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
                if (prepared.failed.has(assetKey(file.name))) throw Error(tr('无法解码所选素材或尺寸超限'));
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
        if (name === 'new') return this.newProject();
        if (name === 'return-home') {
            const id = Number(value);
            if (this.busy && this.item?.project === id && !this.#saving && !document.querySelector('dialog[open]')) {
                this.#returnAfterFile = this.item;
                return;
            }
            return this.run(() => this.returnHome(id));
        }
        if (name === 'remove-media') return this.run(() => this.changeBackdrop(value));
        if (name === 'save') return this.run(() => this.save(value));
        return this.run(async () => {
            if (name === 'forget') {
                const record = await read('projects', value);
                if (record) await write([['projects',value,{ ...record, hidden: true }]]);
                await this.recent();
            } else if (name === 'openRecent') {
                const archived = await read('drafts',value);
                if (archived && await confirmAction(tr('发现恢复副本'),tr('此项目还有未保存的修改。要打开恢复副本吗？'),tr('恢复')))
                    return this.load(await retrieve(value,true),true);
                return this.load(await retrieve(value));
            } else if (name === 'restore') {
                const drafts = await read('drafts');
                if (!drafts.length) return this.notice(tr('没有可恢复的本机草稿'));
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
            if (kind !== 'package' && kind !== 'current') throw Error(tr('Toy 仅支持导出 .maiz 谱面包'));
        }
        const target = this.item;
        const review = kind === 'review';
        if (!review && kind !== 'package' && !studio.CanSave()) return;
        const s = snapshot(!review && kind !== 'package');
        if (s.project !== target.project) throw Error(tr('正在准备项目，请稍后重试'));
        if (kind === 'copy') {
            if (await copy(s.text)) this.notice(tr('已复制谱面文本'));
            return;
        }
        if (kind === 'text') {
            download(new Blob([s.text], {type:'text/plain;charset=utf-8'}),'maidata.txt');
            this.notice(tr('已请求下载 maidata.txt，若容器不支持下载可复制谱面文本'));
            return;
        }
        if (kind === 'package' || review) {
            if (review && !s.review) throw Error(tr('请先进入 Review 建立审阅记录'));
            const media = await selectMedia(this.media,review,s.text);
            if (!media || target !== this.item) return;
            const name = fileName(s.title,review ? '.maireview' : '.maiz');
            const blob = await pack({ ...s, media, reference: target.reference },review);
            // 大包压缩可能消耗原来的点击授权，在 Toy 内由用户点击后立即保存。
            if (isToy && !await confirmAction(tr('谱面包已生成'), name + '　·　' + sizeLabel(blob.size), tr('保存 .maiz'))) return;
            const handle = await pickSave(name);
            if (handle) {
                if (extMismatch(handle.name, name)) throw Error(tr('请选择正确的文件扩展名'));
                await writeOriginal(handle,blob);
            } else download(blob,name);
            if (target !== this.item) return;
            if (review) {
                await remember({ ...target, ...normalise(s), reviewDirty:false, opened:Date.now() }, this.media);
                if (target !== this.item) return;
                studio.Saved(s.project,JSON.stringify(s.review),true);
                this.recover(snapshot(),true);
            }
            this.notice((handle ? tr('已写入 ') : tr('已请求下载 ')) + (review ? tr('审阅包，原谱面未改动') : tr('谱面包')));
            return true;
        }
        this.#saving = true;
        try {
            let as = kind === 'as';
            const blob = new Blob([s.text], { type: 'text/plain;charset=utf-8' });
            let handle = isToy ? null : as ? await pickSave('maidata.txt') : target.handle;
            let stamp = null;
            if (handle) {
                if (!/\.txt$/i.test(handle.name)) throw Error(tr('请选择 .txt 谱面文件'));
                const same = !as || target.handle && await handle.isSameEntry?.(target.handle);
                stamp = await writeOriginal(handle,blob,same ? target.stamp : null);
                if (!stamp) {
                    const choice = await choose(tr('原文件已被修改'),tr('外部修改已保留。可另存到新文件，或保留独立的本机工作副本。'),[
                        [tr('取消'),null],[tr('保存本机副本'),'local'],[tr('另存为'),'as','primary']]);
                    if (!choice) return;
                    if (choice === 'as') return await this.save('as');
                    handle = null;
                    as = false;
                }
            }
            if (as && !handle) download(blob,'maidata.txt');
            if (this.item !== target) return;
            const record = { ...target, ...normalise(s), opened: Date.now(), handle, stamp, chartDirty: false };
            if (isToy) record.reviewDirty = false;
            const now = snapshot(true);
            const unchanged = now.text === s.text && (!isToy || JSON.stringify(now.review?.Marks) === JSON.stringify(s.review?.Marks));
            let local = true;
            try { await remember(record, this.media, unchanged && !record.reviewDirty); }
            catch (e) {
                if (!handle) throw e;
                local = false;
                this.notice(tr('原文件已写入，但本机副本未保存。') + storageMessage(e));
            }
            if (target !== this.item) return;
            clearTimeout(this.#timer);
            target.handle = handle;
            target.stamp = stamp;
            studio.Saved(s.project,s.text,false);
            if (isToy && record.review) studio.Saved(s.project,JSON.stringify(record.review),true);
            const current = snapshot();
            if (current.dirty || this.raw != null) this.recover(current,true);
            else this.#pending = undefined;
            if (!local) return;
            const message = current.chartDirty || isToy && current.reviewDirty ? tr('已保存较早版本，后续修改仍需保存') :
                isToy ? tr('已保存本机副本，可导出 .maiz 谱面包交接') :
                handle ? tr('已写入 ') + handle.name : as ? tr('已保存本机副本并请求下载，原文件未改动') : tr('已保存本机副本，原文件未改动');
            this.notice(message);
            if (this.afterSave) await this.afterSave(target.id,record,message);
            return true;
        } finally { this.#saving = false; }
    }
}
function extMismatch(actual, expected) {
    return !actual.toLowerCase().endsWith(expected.slice(expected.lastIndexOf('.')));
}
