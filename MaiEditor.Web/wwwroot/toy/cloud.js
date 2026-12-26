import { format, tr } from '../locale.js';
import { editor, studio } from '../core.js';
import { snapshot } from '../projects.js';
import { node, button, panel, confirmAction } from '../dialogs.js';
import { randomId, read, write, storageMessage } from '../local.js';
import { Vault, CloudError } from './vault.js';
import { PreferenceSync } from './preferences.js';

const projectKey = id => 'project:' + id;
const errorText = e => e instanceof CloudError ? e.message : storageMessage(e);

export class Cloud {
    #queue = Promise.resolve();
    #loading;
    #status = new Map();
    constructor(sdk, abilities, projects, notice) {
        this.projects = projects;
        this.notice = notice;
        this.vault = new Vault(sdk,abilities,notice);
        this.prefs = new PreferenceSync(this.vault,studio.GetPreferences(), properties => {
            studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), ...properties }));
        },notice);
        projects.afterSave = (id,record,message) => {
            // 网络请求不阻塞下一次本机保存。串行读取关联，避免连续保存重复使用旧版本号。
            this.#queue = this.#queue.then(() => this.#upload(id,record,message)).catch(e => {
                if (id === projects.id) notice(format('{0}。云同步未确认，{1}',message,errorText(e)));
                this.#status.set(id,errorText(e));
            });
        };
    }
    async refresh() {
        if (this.#loading) return this.#loading;
        this.#loading = (async () => {
            await this.vault.refresh();
            try { await this.prefs.refresh(studio.DefaultPreferences()); }
            catch (e) { this.prefs.status = errorText(e); }
        })().finally(() => this.#loading = null);
        return this.#loading;
    }
    async #upload(id,record,message) {
        const key = projectKey(id);
        const link = await read('sync',key);
        if (!link?.enabled) return;
        if (this.#loading) await this.#loading;
        if (!this.vault.connected) await this.refresh();
        if (link.owner !== this.vault.owner) throw new CloudError('account',tr('该项目关联其他账号，请在云存档中核对'));
        const rev = await this.vault.save(link.id,link.rev,record);
        const current = await read('sync',key);
        if (!current?.enabled || current.owner !== link.owner || current.id !== link.id || current.rev !== link.rev) return;
        await write([['sync',key,{...link,rev}]]);
        this.#status.set(id,tr('云端已确认　') + new Date().toLocaleTimeString());
        if (this.projects.id === id) this.notice(format('{0}，已同步该版本到云端',message));
    }
    async #open(target, sync) {
        const {projects,vault} = this;
        const before = snapshot();
        if (projects.dirty && !await confirmAction(tr('切换到云草稿？'),tr('当前修改将保留为本机恢复副本。'),tr('继续'))) return false;
        const record = await vault.read(target.id,target.rev);
        if (!/^[ \t]*&inote_[1-7][ \t]*=/im.test(record.text) || record.text.includes('\0') ||
            editor.Validate(record.text,record.level)) throw Error(tr('云端谱面无法解析，当前工程未改变'));
        if (before.project !== snapshot().project) throw Error(tr('项目已经切换，请重新选择'));
        const id = randomId();
        const opened = await projects.run(() => projects.load({ ...record,id }));
        if (!opened) return false;
        if (sync) {
            try {
                if (!await read('projects',id)) throw Error();
                await write([['sync',projectKey(id),{owner:vault.owner,id:target.id,rev:target.rev,enabled:true}]]);
            } catch { this.notice(tr('已打开本机副本，但无法记录同步关联')); return true; }
        }
        this.notice((sync ? tr('已接续云端草稿') : tr('已打开独立本机副本')) + tr('，可在 Setup 重新选择音乐'));
        return true;
    }
    async show() {
        const {vault,projects,prefs} = this;
        const {dialog,body,foot,status,info} = panel(tr('云存档与项目同步'),'cloud');
        let working = false;
        const perform = async (action, message = '') => {
            if (working) return;
            working = true;
            status.textContent = tr('正在核对云存档…');
            status.classList.remove('error');
            dialog.setAttribute('aria-busy','true');
            try {
                await this.#queue;
                if (!dialog.open) return;
                await action();
                if (dialog.open) await draw();
                status.textContent = message || prefs.status;
            } catch (error) {
                status.classList.add('error');
                status.textContent = errorText(error);
                if (!vault.connected) offline();
            } finally {
                dialog.removeAttribute('aria-busy');
                working = false;
            }
        };
        function offline() {
            info.textContent = tr('仅本机');
            body.replaceChildren(node('p',tr('可继续编辑、保存本机副本或导出文件。登录 B 站后点击「刷新」。')));
        }
        const option = (title,action,style = '',message = '') => button(title,() => perform(action,message),style);
        const row = (title, detail, ...actions) => {
            const box = node('article'), text = node('div');
            text.append(node('strong',title),node('small',detail));
            box.append(text,...actions);
            body.append(box);
        };
        const draw = async () => {
            if (!vault.connected) return offline();
            const id = projects.id;
            const current = id ? await read('sync',projectKey(id)) : null;
            const bound = current?.owner === vault.owner;
            const rows = vault.list();
            info.textContent = tr('已使用 ') + vault.count + tr(' / 128 个存储项');
            body.replaceChildren();
            const prefOptions = [];
            if (prefs.conflict) {
                prefOptions.push(option(tr('使用云端'),() => prefs.useRemote()));
                prefOptions.push(option(tr('保留本机'),async () => {
                    if (await confirmAction(tr('同步本机设置？'),tr('云端设置将更新为本机设置。'),tr('确定'))) await prefs.upload(true);
                }));
            } else if (vault.writable) prefOptions.push(option(tr('同步设置'),() => prefs.upload()));
            row(tr('编辑器设置'),prefs.status + tr('　·　播放校准仅保存在当前设备'),...prefOptions);
            if (id) {
                const label = snapshot().title || 'Untitled';
                const key = projectKey(id);
                const link = async fresh => {
                    if (id !== projects.id) throw Error(tr('当前工程已变化'));
                    const data = fresh ? {id:randomId(),rev:null,owner:vault.owner} : current;
                    await write([['sync',key,{...data,enabled:true}]]);
                    this.#status.set(id,tr('下次保存谱面时同步'));
                };
                const actions = [];
                let detail = tr('只在本机保存');
                if (current?.enabled) {
                    detail = !bound ? tr('关联其他账号，已暂停上传') :
                        this.#status.get(id) || (current.rev ? tr('已开启，保存谱面时同步') : tr('下次保存谱面时同步'));
                    const remote = bound && rows.find(r => r.id === current.id);
                    if (bound && (remote?.rev ?? null) !== current.rev)
                        detail = tr('云端版本已变化，点击下方草稿可打开另一份');
                    actions.push(option(tr('关闭同步'),async () => {
                        await write([['sync',key,{...current,enabled:false}]]);
                        this.#status.delete(id);
                    },'',tr('已关闭此项目同步。云端已有版本仍保留')));
                    if (vault.writable && bound) {
                        if (current.rev || remote) actions.push(option(tr('另存新云稿'),() => link(true),'',tr('已关联新云稿，下次保存时上传')));
                        actions.push(option(tr('保存并同步'),async () => {
                            dialog.close();
                            await projects.handle('save','current');
                        },'primary'));
                    }
                } else if (vault.writable) {
                    actions.push(option(tr('开启项目同步'),() => link(!bound),'primary',tr('仅本项目开启同步。下次保存谱面时上传')));
                }
                row(tr('当前项目　') + label, detail, ...actions);
            }
            body.append(node('p',tr('新项目默认仅存本机。云草稿包含全部难度的谱面文本与当前播放位置。音乐、图片、视频、审阅及未完成的输入保留在本机。'),'explain'));
            body.append(node('h3',tr('我的云草稿　') + rows.length));
            if (!rows.length) body.append(node('p',tr('还没有云草稿。打开项目后，在此开启同步并保存谱面。'),'empty'));
            for (const r of rows) {
                if (r.corrupt) { row(r.title,tr('无法校验，请保留本机副本')); continue; }
                const open = async sync => { if (await this.#open(r,sync)) dialog.close(); };
                const actions = [option(tr('打开本机副本'),() => open(false))];
                if (vault.writable) {
                    actions.push(option(tr('接续编辑'),() => open(true),'primary'));
                    actions.push(option(tr('删除'),async () => {
                        if (!await confirmAction(tr('删除云端草稿？'),r.title + tr('\n只删除此云端版本，已有的本机副本会保留。'),tr('删除'))) return;
                        await vault.remove(r.id,r.rev);
                        if (bound && current.id === r.id) await write([['sync',projectKey(id)]]);
                    }));
                }
                row(r.title,tr('难度 ') + r.level + '　·　' + new Date(r.created).toLocaleString() + '　·　' + (r.parts + 1) + tr(' 项'),...actions);
            }
        };
        const refresh = () => this.refresh();
        foot.append(option(tr('刷新'),refresh),button(tr('返回'),() => dialog.close()));
        await perform(refresh);
    }
}
