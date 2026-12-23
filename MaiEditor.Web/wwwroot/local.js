// 工作副本、恢复草稿与媒体分表。光标移动、逐字输入只会更新小记录。
const stores = ['projects','drafts','media','sync'];
let connection;
export function randomId() {
    return Array.from(crypto.getRandomValues(new Uint8Array(16)), b => b.toString(16).padStart(2,'0')).join('');
}
function open() {
    if (!connection) connection = new Promise((resolve, reject) => {
        const databaseName = 'maieditor:' + new URL('.', location.href).pathname;
        const request = indexedDB.open(databaseName, 1);
        request.onupgradeneeded = () => {
            for (const name of stores) request.result.createObjectStore(name);
        };
        request.onsuccess = () => {
            const db = request.result;
            db.onversionchange = () => { db.close(); connection = null; };
            resolve(db);
        };
        request.onerror = () => reject(request.error);
        request.onblocked = () => reject(Error('请关闭其他旧版编辑器窗口后重试'));
    }).catch(error => { connection = null; throw error; });
    return connection;
}
// 工程大文件先在 OPFS 写入不可变副本。索引、谱面、媒体在同一 IndexedDB 事务中一起切换。
const isProject = name => name === 'projects' || name === 'drafts';
let commits = Promise.resolve();
async function projectFolder() {
    const root = await navigator.storage.getDirectory();
    return root.getDirectoryHandle('maieditor-projects',{ create:true });
}
function fileName(name) {
    if (!/^[a-f0-9]{32}\.mme$/.test(name)) throw Error('本机工程索引无效');
    return name;
}
async function release(name) {
    try { await (await projectFolder()).removeEntry(fileName(name)); } catch { /* 下次存档不依赖旧文件 */ }
}
async function stage(record, added) {
    if (!record?.companion || !navigator.storage?.getDirectory) return record;
    const name = randomId() + '.mme';
    try {
        const dir = await projectFolder();
        const handle = await dir.getFileHandle(name,{create:true});
        const writer = await handle.createWritable();
        try { await writer.write(record.companion); await writer.close(); }
        catch (e) { await writer.abort?.().catch(() => {}); throw e; }
        const file = await handle.getFile();
        if (await file.text() !== record.companion) throw Error('工作副本回读不一致');
        added.push(name);
        const { companion, ...rest } = record;
        if (rest.sideStamp?.text === companion) rest.sideStamp = { ...rest.sideStamp,text:null };
        return { ...rest, companionFile:name, companionBytes:file.size };
    } catch {
        // 内嵌容器、无痕窗口和旧浏览器可能禁用 OPFS。仍保留完整的原始工作副本。
        await release(name);
        return record;
    }
}

async function hydrate(record) {
    if (!record?.companionFile) return record;
    const { companionFile,companionBytes,...rest } = record;
    const dir = await projectFolder();
    const file = await (await dir.getFileHandle(fileName(companionFile))).getFile();
    if (file.size !== companionBytes || file.size > 64*1024*1024) throw Error('本机工程文件不完整，已保留工作副本');
    const companion = await file.text();
    if (rest.sideStamp?.text === null) rest.sideStamp = { ...rest.sideStamp, text:companion };
    return { ...rest,companion };
}

export async function read(store,id) {
    if (isProject(store)) await commits;
    const record = await lookup(store,id);
    if (id === undefined || !isProject(store)) return record;
    try { return await hydrate(record); }
    catch (e) {
        // 另一页可能恰好在读取后完成保存并释放旧版。只重试已经更换过的索引。
        const current = await lookup(store,id);
        if (current?.companionFile === record?.companionFile) throw e;
        return hydrate(current);
    }
}
async function lookup(store, id) {
    const db = await open();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(store, 'readonly');
        const bucket = tx.objectStore(store);
        const request = id === undefined ? bucket.getAll() : bucket.get(id);
        tx.oncomplete = () => resolve(request.result);
        tx.onabort = () => reject(tx.error || Error('读取工作副本失败'));
    });
}
export function write(changes) {
    const next = commits.then(() => persist(changes));
    commits = next.catch(() => {});
    return next;
}
async function persist(changes) {
    const db = await open();
    const added = [], replaced = [];
    try {
        const staged = [];
        for (const [name,key,value] of changes)
            staged.push([name,key,isProject(name) ? await stage(value,added) : value]);
        await commit(db,staged,replaced);
    } catch (error) {
        await Promise.all(added.map(release));
        throw error;
    }
    await Promise.all(replaced.map(release));
}
function commit(db,changes,replaced) {
    return new Promise((resolve, reject) => {
        const tx = db.transaction([...new Set(changes.map(c => c[0]))], 'readwrite');
        tx.oncomplete = () => resolve();
        tx.onabort = () => reject(tx.error || Error('浏览器未能提交存档'));
        try {
            for (const [name,key,value] of changes) {
                const bucket = tx.objectStore(name);
                if (isProject(name)) {
                    const previous = bucket.get(key);
                    previous.onsuccess = () => {
                        const old = previous.result?.companionFile;
                        if (old && old !== value?.companionFile) replaced.push(old);
                    };
                }
                if (value === undefined) bucket.delete(key);
                else bucket.put(value, key);
            }
        } catch (e) { tx.abort(); reject(e); }
    });
}
// 单独更换背景时只更新媒体和封面，不读写可能很大的伴随工程，也不覆盖其他页面刚保存的谱面。
export function saveBackdrops(id, files, thumbnail) {
    const next = commits.then(async () => {
        const db = await open();
        return new Promise((resolve, reject) => {
            const tx = db.transaction(['media','projects'], 'readwrite');
            tx.oncomplete = () => resolve();
            tx.onabort = () => reject(tx.error || Error('无法保存背景素材'));
            tx.objectStore('media').put(files, id);
            const projects = tx.objectStore('projects');
            const request = projects.get(id);
            request.onsuccess = () => {
                if (request.result) projects.put({ ...request.result, thumbnail }, id);
            };
        });
    });
    commits = next.catch(() => {});
    return next;
}
export async function records() {
    const list = await read('projects');
    return list.sort((a,b) => b.opened-a.opened);
}
export async function remember(record, files, removeDraft = false) {
    const changes = [['projects',record.id,record]];
    if (files) changes.push(['media', record.id, files]);
    if (removeDraft) changes.push(['drafts',record.id]);
    try { await write(changes); }
    catch (e) {
        if (e.name !== 'DataCloneError' || !record.handle) throw e;
        // 某些容器允许本次写回，但不允许把文件句柄持久化。
        changes[0][2] = { ...record, handle: undefined, directory:undefined };
        await write(changes);
    }
}
export async function retrieve(id, recovery = false) {
    const [item,files] = await Promise.all([read(recovery ? 'drafts' : 'projects',id), read('media',id)]);
    if (!item) throw Error('未找到本机副本');
    return { ...item, media: files || {} };
}
export function storageMessage(e) {
    if (e.name === 'QuotaExceededError') return '本机存储空间不足，请导出曲包后再清理空间';
    if (e.name === 'SecurityError' || e.name === 'InvalidStateError') return '当前容器禁止本机存储，请导出文件';
    return e.message || '本机存储不可用';
}
