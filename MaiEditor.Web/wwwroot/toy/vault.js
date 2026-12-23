import { randomId } from '../local.js';

// Toy 按「当前账号 + 当前 Toy」隔离。随机标记只用于识别存档空间变化，不读取用户资料。
const ownerKey = 'me1_owner', drafts = 'me1_d_', settings = 'me1_preferences';
const slots = 128, limit = 1024, maxText = 8 * 1024 * 1024;
const encoder = new TextEncoder();
const validId = x => typeof x === 'string' && /^[a-f0-9]{32}$/.test(x);
const valueBytes = value => encoder.encode(value).length;
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

export class CloudError extends Error {
    constructor(kind, message) { super(message); this.kind = kind; }
}
const broken = () => new CloudError('corrupt','云存档缺失或校验失败，已保留本机版本');
const full = () => new CloudError('capacity','云端空间不足以保留新旧两版，请导出曲包或清理云端草稿');
const conflict = () => new CloudError('conflict','云端版本已变化。可单独打开云端副本，或将本机修改另存为新云草稿');
const changed = () => new CloudError('account','登录账号或云存档已变化，已暂停同步。请保存本机副本后重新打开 Toy');
const part = (rev, i) => 'me1_p_' + rev + '_' + i;
const keysOf = m => Array.from({length:m.parts}, (_,i) => part(m.rev,i));
const isDraft = key => key.startsWith(drafts) && validId(key.slice(drafts.length));
const integer = (n,min,max) => Number.isInteger(n) && n >= min && n <= max;

function checkWrite(items) {
    for (const [key,value] of Object.entries(items)) {
        if (!/^(?!__)[\w-]{1,128}$/.test(key) || typeof value !== 'string' || valueBytes(value) > limit) throw full();
    }
}
function manifest(store, key) {
    if (!Object.hasOwn(store,key)) return null;
    let m;
    try { m = JSON.parse(store[key]); } catch { throw broken(); }
    if (m?.v !== 1 || !validId(m.rev) || !integer(m.parts,1,slots) || !integer(m.bytes,1,maxText) ||
        !['gzip','utf8'].includes(m.format) || !/^[0-9a-f]{64}$/.test(m.hash) ||
        !integer(m.created,0,8640000000000000)) throw broken();
    if (key !== settings && (!isDraft(key) || !integer(m.level,1,7) || typeof m.title !== 'string' ||
        !Number.isFinite(m.position) || m.position < 0)) throw broken();
    return m;
}
async function digest(data) {
    const hash = new Uint8Array(await crypto.subtle.digest('SHA-256',data));
    return Array.from(hash,b => b.toString(16).padStart(2,'0')).join('');
}
async function encode(text, details) {
    const raw = encoder.encode(text);
    if (!raw.length || raw.length > maxText) throw full();
    let data = raw, format = 'utf8';
    if (typeof CompressionStream !== 'undefined') {
        const pipe = new Blob([raw]).stream().pipeThrough(new CompressionStream('gzip'));
        const compressed = new Uint8Array(await new Response(pipe).arrayBuffer());
        if (compressed.length < raw.length) { data = compressed; format = 'gzip'; }
    }
    if (data.length > slots * limit * .75) throw full();
    const rev = randomId(), chunks = {};
    let parts = 0;
    // 每 768 个二进制字节恰好编码成 1024 个 ASCII 字节，仅末段允许填充。
    for (let i=0; i<data.length; i+=768) chunks[part(rev,parts++)] = btoa(String.fromCharCode(...data.subarray(i,i+768)));
    const m = { v:1, rev, parts, format, bytes:raw.length, hash:await digest(raw), created:Date.now(), ...details };
    return { m, chunks };
}
async function decode(store, m) {
    try {
        const pieces = keysOf(m).map(key => store[key]);
        if (pieces.some(s => !s || typeof s !== 'string' || s.length > limit)) throw broken();
        const packed = Uint8Array.from(atob(pieces.join('')), c => c.charCodeAt(0));
        let raw = packed;
        if (m.format === 'gzip') {
            if (typeof DecompressionStream === 'undefined')
                throw new CloudError('unsupported','此浏览器不支持解压云存档，请更新浏览器后重试');
            const reader = new Blob([packed]).stream().pipeThrough(new DecompressionStream('gzip')).getReader();
            raw = new Uint8Array(m.bytes);
            let offset = 0;
            try {
                while (true) {
                    const {done, value} = await reader.read();
                    if (done) break;
                    if (offset + value.length > raw.length) throw broken();
                    raw.set(value,offset);
                    offset += value.length;
                }
            } finally { await reader.cancel(); }
            if (offset !== raw.length) throw broken();
        }
        if (raw.length !== m.bytes || await digest(raw) !== m.hash) throw broken();
        return new TextDecoder('utf-8', { fatal:true, ignoreBOM:true }).decode(raw);
    } catch (error) { throw error instanceof CloudError ? error : broken(); }
}

export function toyError(e) {
    if (e instanceof CloudError) return e;
    if (e?.type === 'http_error' && Number(e.code) === 307044) return new CloudError('rate','请求较多，请稍后重试');
    const labels = {
        not_logged_in:'请先登录 B 站，再刷新云存档',
        user_denied:'已取消授权，可继续手动填写',
        unsupported:'当前 B 站环境不支持此功能',
        invalid_param:'Toy 拒绝了请求参数，请检查存储空间和文件大小'
    };
    return new CloudError(e?.type || 'network', Object.hasOwn(labels,e?.type) ? labels[e.type] : '未能连接 Toy，请检查网络后重试');
}

// 同一页面串行提交。SDK 没有条件写，写入前、更新索引前后都检查账号与版本。
export class Vault {
    #queue = Promise.resolve();
    #values = null;
    #owner;
    constructor(sdk, abilities, report, sleep = wait) {
        this.sdk = sdk;
        this.abilities = abilities;
        this.report = report;
        this.sleep = sleep;
    }
    get owner() { return this.#owner; }
    get count() { return this.#values ? Object.keys(this.#values).length : 0; }
    get connected() { return !!this.#values && !!this.#owner; }
    get writable() { return this.abilities.has('setCloudStorage') && this.abilities.has('removeCloudStorage'); }
    #run(fn) {
        const action = this.#queue.then(async () => {
            for (let n=0;; n++) {
                try { return await fn(); }
                catch (e) {
                    const error = toyError(e);
                    if (['not_logged_in','account'].includes(error.kind)) this.#values = null;
                    if (error.kind !== 'rate' || n >= 2) throw error;
                    const seconds = 2 ** n;
                    this.report?.('云存档限频，' + seconds + ' 秒后重试');
                    await this.sleep(seconds*1000);
                }
            }
        });
        this.#queue = action.catch(() => {});
        return action;
    }
    async #request(name, arg) {
        if (!this.abilities.has(name)) throw new CloudError('unsupported','此环境不支持所需的云存档操作');
        let timer;
        try {
            const timeout = new Promise((_,reject) => {
                timer = setTimeout(() => reject(new CloudError('timeout','云存档暂未响应，请稍后刷新核对')),15000);
            });
            return await Promise.race([arg === undefined ? this.sdk[name]() : this.sdk[name](arg),timeout]);
        } finally { clearTimeout(timer); }
    }
    async #load(initial = false) {
        let next = await this.#request('getCloudStorage');
        if (!next || typeof next !== 'object' || Array.isArray(next)) throw broken();
        if (initial && !this.#owner && !Object.hasOwn(next,ownerKey)) {
            if (Object.keys(next).some(k => isDraft(k) || k === settings)) throw changed();
            if (!this.writable) throw new CloudError('unsupported','当前环境无法建立新的云存档');
            if (Object.keys(next).length >= slots) throw full();
            const token = randomId();
            await this.#request('setCloudStorage',{[ownerKey]:token});
            next = await this.#request('getCloudStorage');
            if (next?.[ownerKey] !== token) throw changed();
        }
        if (!validId(next[ownerKey]) || this.#owner && this.#owner !== next[ownerKey]) throw changed();
        this.#owner = next[ownerKey];
        this.#values = next;
        return next;
    }
    refresh() { return this.#run(() => this.#load(true).then(() => this.list())); }
    list() {
        const rows = [];
        for (const key of Object.keys(this.#values || {})) {
            if (!isDraft(key)) continue;
            const id = key.slice(drafts.length);
            try {
                const {rev,title,level,created,parts} = manifest(this.#values,key);
                rows.push({id,rev,title,level,created,parts});
            } catch { rows.push({id,corrupt:true,title:'无法读取的草稿索引',created:0}); }
        }
        return rows.sort((a,b) => b.created - a.created);
    }
    async preferences() {
        if (!this.connected) throw changed();
        const m = manifest(this.#values,settings);
        if (!m) return null;
        return { rev:m.rev, text:await decode(this.#values,m) };
    }
    read(id, expected) {
        return this.#run(async () => {
            const values = await this.#load();
            const m = manifest(values,drafts+id);
            if (!m || m.rev !== expected) throw conflict();
            const payload = await decode(values,m);
            let project = { text:payload };
            if (payload.startsWith('MaiEditor.mme/1\n')) {
                let pair;
                try { pair = JSON.parse(payload.slice(payload.indexOf('\n')+1)); } catch { throw broken(); }
                if (typeof pair?.text !== 'string' || typeof pair.companion !== 'string') throw broken();
                project = { text:pair.text, companion:pair.companion };
            }
            return { ...project, level:m.level, position:m.position };
        });
    }
    savePreferences(previous, text) { return this.#save(settings,previous,text,{}); }
    save(id, previous, record) {
        if (!validId(id)) throw broken();
        const {title,level,position,text} = record;
        const payload = record.companion ? 'MaiEditor.mme/1\n' + JSON.stringify({ text,companion:record.companion }) : text;
        return this.#save(drafts+id,previous,payload,{ title:Array.from(title || 'Untitled').slice(0,64).join(''),level,position });
    }
    async #removeParts(store, m) {
        if (!m || !this.writable) return;
        for (const k of Object.keys(store)) {
            if (!isDraft(k) && k !== settings) continue;
            try { if (manifest(store,k).rev === m.rev) return; } catch { return; }
        }
        const parts = keysOf(m).filter(k => Object.hasOwn(store,k));
        if (!parts.length) return;
        await this.#request('removeCloudStorage',parts);
        for (const k of parts) delete store[k];
    }
    #save(key, previous, text, details) {
        let staged;
        return this.#run(async () => {
            if (!this.#owner) throw changed();
            if (!this.writable) throw new CloudError('unsupported','当前环境只支持读取云存档');
            staged ??= await encode(text,details);
            const {m,chunks} = staged;
            const index = { [key]:JSON.stringify(m) };
            checkWrite(index);
            checkWrite(chunks);
            manifest(index,key);
            const values = await this.#load();
            const old = manifest(values,key);
            if (old && old.hash === m.hash && old.level === m.level && old.position === m.position &&
                await decode(values,old) === text) return old.rev;
            if ((old?.rev ?? null) !== previous) throw conflict();
            if (Object.keys({...values,...chunks,...index}).length > slots) throw full();
            let switching = false;
            try {
                await this.#request('setCloudStorage',chunks);
                const check = store => Object.entries(chunks).every(([k,v]) => store[k] === v);
                const loaded = await this.#load();
                if (values[key] !== loaded[key]) throw conflict();
                if (!check(loaded)) throw broken();
                switching = true;
                await this.#request('setCloudStorage',index);
                const verified = await this.#load();
                if (verified[key] !== index[key]) throw conflict();
                if (!check(verified) || await decode(verified,m) !== text) throw broken();
                try { await this.#removeParts(verified,old); }
                catch { this.report?.('云端已确认新版，旧分段清理失败'); }
                return m.rev;
            } catch (e) {
                // 未切换索引时，仅回收本次写入、确认无人引用的分段。回执丢失时不冒险删除任何一版。
                if (!switching && !['rate','timeout','account','not_logged_in'].includes(toyError(e).kind)) {
                    try { await this.#removeParts(await this.#load(),m); } catch { /* 继续保留上次可用版本 */ }
                }
                throw e;
            }
        });
    }
    remove(id, expected) {
        return this.#run(async () => {
            const key = drafts+id;
            const values = await this.#load();
            const old = manifest(values,key);
            if (!old || old.rev !== expected) throw conflict();
            await this.#request('removeCloudStorage',[key]);
            const verified = await this.#load();
            if (Object.hasOwn(verified,key)) throw conflict();
            await this.#removeParts(verified,old);
        });
    }
}
