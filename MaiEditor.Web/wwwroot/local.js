import { tr } from './locale.js';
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
        request.onblocked = () => reject(Error(tr('请关闭其他旧版编辑器窗口后重试')));
    }).catch(error => { connection = null; throw error; });
    return connection;
}
export async function read(store, id) {
    const db = await open();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(store, 'readonly');
        const bucket = tx.objectStore(store);
        const request = id === undefined ? bucket.getAll() : bucket.get(id);
        tx.oncomplete = () => resolve(request.result);
        tx.onabort = () => reject(tx.error || Error(tr('读取工作副本失败')));
    });
}
export async function write(changes) {
    const db = await open();
    return new Promise((resolve, reject) => {
        const tx = db.transaction([...new Set(changes.map(c => c[0]))], 'readwrite');
        tx.oncomplete = () => resolve();
        tx.onabort = () => reject(tx.error || Error(tr('浏览器未能提交存档')));
        try {
            for (const [name,key,value] of changes) {
                const bucket = tx.objectStore(name);
                if (value === undefined) bucket.delete(key);
                else bucket.put(value, key);
            }
        } catch (e) { tx.abort(); reject(e); }
    });
}
// 只改媒体和封面。在同一个读写事务里取最新的项目记录，保留其他页面刚写入的谱面。
export async function saveBackdrops(id, files, thumbnail) {
    const db = await open();
    return new Promise((resolve, reject) => {
        const tx = db.transaction(['media','projects'], 'readwrite');
        tx.oncomplete = () => resolve();
        tx.onabort = () => reject(tx.error || Error(tr('无法保存背景素材')));
        tx.objectStore('media').put(files, id);
        const projects = tx.objectStore('projects');
        const request = projects.get(id);
        request.onsuccess = () => {
            if (request.result) projects.put({ ...request.result, thumbnail }, id);
        };
    });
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
        changes[0][2] = { ...record, handle: undefined };
        await write(changes);
    }
}
export async function retrieve(id, recovery = false) {
    const [item,files] = await Promise.all([read(recovery ? 'drafts' : 'projects',id), read('media',id)]);
    if (!item) throw Error(tr('未找到本机副本'));
    return { ...item, media: files || {} };
}
export function storageMessage(e) {
    if (e.name === 'QuotaExceededError') return tr('本机存储空间不足，请导出曲包后再清理空间');
    if (e.name === 'SecurityError' || e.name === 'InvalidStateError') return tr('当前容器禁止本机存储，请导出文件');
    return e.message || tr('本机存储不可用');
}
