import { tr } from '../locale.js';
import { CloudError } from './vault.js';
import { read, write } from '../local.js';

// 全局音频校准和画面提前量属于当前设备。只同步明确列出的编辑、显示和声音选项。
const toggles = ('Muted AutoSeek FollowSimai Each Effects OsuCursor Spin Paths Sensors Numbers Adjust DragTimecode ' +
    'FollowNoteSpeed RhythmLines Ticks Markers NoteGuides ComposeEffects DesignStats ShowJudgeInfo ShowComboInfo ShowJudgeText ' +
    'DxSkin Timing Breaks FillVideo VideoBackground Background InvertWheel').split(' ');
const ranges = {
    Wave:[0,1], Dim:[0,1], Sfx:[0,1], Volume:[0,1], Master:[0,1], Speed:[1,20], TouchSpeed:[1,20],
    HoldSpeed:[0,20], StarTrail:[0,3000], StarLinger:[0,3000], StarScale:[.5,2], Scale:[.3,2],
    CursorSize:[.4,1.6], RingBrightness:[0,1], RingThickness:[.5,6], HoverDelay:[0,2000], Language:[0,2]
};
const invalid = () => new CloudError('corrupt',tr('无法读取云端设置，已保留本机设置'));
function dictionary(value, check) {
    if (!value || typeof value !== 'object' || Array.isArray(value) || Object.keys(value).length > 256) throw invalid();
    const out = {};
    for (const key of Object.keys(value).sort()) {
        if (!/^[a-zA-Z][a-zA-Z0-9_]{0,63}$/.test(key) || Object.hasOwn(Object.prototype,key) || !check(value[key])) throw invalid();
        out[key] = value[key];
    }
    return out;
}
export function preferences(json) {
    let p;
    try { p = JSON.parse(json); } catch { throw invalid(); }
    if (!p || typeof p !== 'object' || Array.isArray(p)) throw invalid();
    const allowed = {};
    for (const key of toggles) {
        if (!Object.hasOwn(p,key)) continue;
        if (typeof p[key] !== 'boolean') throw invalid();
        allowed[key] = p[key];
    }
    for (const [key,[min,max]] of Object.entries(ranges)) {
        if (!Object.hasOwn(p,key)) continue;
        if (!Number.isFinite(p[key]) || p[key] < min || p[key] > max ||
            ['HoverDelay','Language'].includes(key) && !Number.isInteger(p[key])) throw invalid();
        allowed[key] = p[key];
    }
    if (Object.hasOwn(p,'ComboDisplay')) {
        if (![0,1,2,3,4,11,12,13,101,102].includes(p.ComboDisplay)) throw invalid();
        allowed.ComboDisplay = p.ComboDisplay;
    }
    if (p.Volumes) allowed.Volumes = dictionary(p.Volumes, v => Number.isFinite(v) && v>=0 && v<=1);
    if (p.Shortcuts) allowed.Shortcuts = dictionary(p.Shortcuts, v => typeof v === 'string' && /^[A-Za-z0-9+]{0,64}$/.test(v));
    if (!Object.keys(allowed).length) throw invalid();
    return JSON.stringify(allowed);
}

// 把未同步的设置与对应的账号空间、已知版本一起留在本机。启动时先读云端，避免默认值覆盖另一设备。
export class PreferenceSync {
    #timer;
    #saving;
    #key;
    #rev;
    #base;
    #local;
    #remote;
    #attached = false;
    conflict = false;
    status = tr('本机设置');
    constructor(vault, initial, apply, notice) {
        this.vault = vault;
        this.#local = preferences(initial);
        this.apply = apply;
        this.notice = notice;
    }
    changed(value) {
        const text = preferences(value);
        if (text === this.#local) return;
        this.#local = text;
        this.changedLocally = true;
        if (this.#attached) this.#schedule();
    }
    async #persist() {
        const pending = this.#local !== this.#base ? this.#local : null;
        await write([['sync',this.#key,{rev:this.#rev,pending}],['sync','lastPreferences',this.vault.owner]]);
    }
    #schedule() {
        clearTimeout(this.#timer);
        this.#persist().catch(() => this.notice(tr('浏览器无法记录待同步的设置')));
        if (this.conflict || !this.vault.writable) return;
        if (this.#local === this.#base) { this.status = tr('设置已同步'); return; }
        this.status = tr('设置待同步');
        this.#timer = setTimeout(() => this.upload().catch(e => this.notice(e.message)),2000);
    }
    #use(value) {
        this.#local = value;
        this.apply(JSON.parse(value));
    }
    async refresh(defaults) {
        clearTimeout(this.#timer);
        if (this.#saving) await this.#saving.catch(() => {});
        const vault = this.vault;
        const key = 'settings:' + vault.owner;
        const remote = await vault.preferences();
        const text = remote && preferences(remote.text);
        const [cached,last] = await Promise.all([read('sync',key),read('sync','lastPreferences')]);
        const pending = this.changedLocally && !this.#attached ? this.#local :
            this.#attached && this.#local !== this.#base ? this.#local : cached?.pending;
        this.#remote = remote;
        this.#key = key;
        this.#base = text;
        this.#rev = remote?.rev ?? null;
        this.conflict = false;
        if (pending && pending !== text) {
            this.#use(preferences(pending));
            if ((cached?.rev ?? null) !== this.#rev) {
                this.conflict = true;
                this.#rev = cached?.rev ?? null;
                this.status = tr('两端设置有差异，请选择保留的版本');
            }
        } else if (text) this.#use(text);
        else if (last && last !== vault.owner) this.#use(preferences(defaults));
        this.#attached = true;
        if (this.conflict) this.notice(this.status);
        if (!vault.writable) this.status = tr('设置只读');
        this.#schedule();
    }
    async useRemote() {
        if (!this.#remote) throw invalid();
        this.#use(preferences(this.#remote.text));
        this.#rev = this.#remote.rev;
        this.#base = this.#local;
        this.conflict = false;
        this.status = tr('已应用云端设置');
        await this.#persist();
    }
    async upload(override = false) {
        clearTimeout(this.#timer);
        if (!this.#attached || !this.vault.connected) throw new CloudError('account',tr('请先刷新云存档'));
        if (this.#saving) return this.#saving;
        if (this.conflict && !override) throw new CloudError('conflict',this.status);
        const text = this.#local, expected = override ? this.#remote?.rev ?? null : this.#rev;
        this.status = tr('设置同步中…');
        this.#saving = this.vault.savePreferences(expected,text).then(async rev => {
            this.#rev = rev;
            this.#base = text;
            this.#remote = {rev,text};
            this.conflict = false;
            this.status = tr('设置已同步');
            await this.#persist();
        }).catch(async e => {
            if (e.kind === 'conflict') {
                this.conflict = true;
                this.#remote = await this.vault.preferences();
                this.status = tr('两端设置有差异，请选择保留的版本');
            } else this.status = tr('设置仅保存在本机，') + e.message;
            throw new CloudError(e.kind,this.status);
        }).finally(() => {
            this.#saving = null;
            if (this.#local !== text) this.#schedule();
        });
        return this.#saving;
    }
}
