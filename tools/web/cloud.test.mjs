import test from 'node:test';
import assert from 'node:assert/strict';
import { randomBytes } from 'node:crypto';
import { Vault } from '../../MaiEditor.Web/wwwroot/toy/vault.js';
import { preferences } from '../../MaiEditor.Web/wwwroot/toy/preferences.js';
import { randomId } from '../../MaiEditor.Web/wwwroot/local.js';

const enabled = new Set(['getCloudStorage','setCloudStorage','removeCloudStorage']);
const rate = { type:'http_error', code:307044 };
function client() {
    let data = {};
    const log = [], delays = [], messages = [];
    const sdk = {
        async getCloudStorage() {
            log.push('read');
            return {...data};
        },
        async setCloudStorage(items) {
            for (const [key,value] of Object.entries(items)) {
                assert.match(key,/^(?!__)[\w-]{1,128}$/);
                assert.equal(typeof value,'string');
                assert.ok(Buffer.byteLength(value) <= 1024);
            }
            assert.ok(Object.keys({...data,...items}).length <= 128);
            log.push(['set',items]);
            Object.assign(data,items);
        },
        async removeCloudStorage(keys) {
            log.push(['remove',keys]);
            for (const key of keys) delete data[key];
        }
    };
    const device = () => new Vault(sdk,enabled,msg => messages.push(msg),ms => delays.push(ms));
    return { get data() { return data; }, switch: other => { data = other; }, sdk, log, delays, messages, device, vault:device() };
}
const sample = (text = '&inote_5=\n(150){4}1z5[4:1],E\n') => ({
    title:'谱面🎵'.repeat(1000), level:5, position:250.375, text,
    artist:'不应单独记录', review:{ Before:'仅本机讨论' }, handle:'/private/file.txt', media:{music:'本机原声'}
});
const kind = kind => e => e.kind === kind;

test('多字节边界、批量上传、读回、更新、删除与媒体隔离', async () => {
    const c = client(), id = randomId(), v = c.vault, other = c.device();
    await v.refresh();
    const record = sample('多难度谱面\r\n' + randomBytes(8000).toString('base64'));
    const first = await v.save(id,null,record);
    const writes = c.log.filter(([op]) => op === 'set');
    assert.equal(writes.length,3);
    assert.ok(Object.keys(writes[1][1]).length > 2);
    assert.doesNotMatch(JSON.stringify(c.data),/仅本机讨论|private|本机原声|不应单独记录/);
    await other.refresh();
    assert.equal(other.list()[0].rev, first);
    const read = await other.read(id,first);
    assert.deepEqual(read,{text:record.text,level:5,position:250.375});
    assert.equal(await v.save(id,first,record),first);
    const second = await other.save(id,first,sample());
    assert.equal(other.count,3);
    assert.notEqual(second,first);
    await assert.rejects(v.remove(id,first),kind('conflict'));
    await other.remove(id,second);
    assert.deepEqual(await v.refresh(),[]);
    assert.equal(v.count,1);
});

test('工程随标准谱原样往返，容量不足时旧工程仍可打开', async () => {
    const c = client(), v = c.vault, id = randomId();
    await v.refresh();
    const record = { ...sample(),companion:JSON.stringify({ schemaVersion:1, label:'演出层',source:'@at 2b 1{fake}' }) };
    const rev = await v.save(id,null,record);
    const returned = await v.read(id,rev);
    assert.equal(returned.companion,record.companion);
    assert.equal(returned.text,record.text);
    await assert.rejects(v.save(id,rev,{ ...record,companion:randomBytes(150000).toString('base64') }),kind('capacity'));
    assert.deepEqual(await v.read(id,rev),returned);
});

test('两台设备在分段写入之间发生冲突，保留另一端并可另存新副本', async () => {
    const c = client(), a = c.vault, b = c.device(), id = randomId();
    await a.refresh();
    const rev = await a.save(id,null,sample());
    await b.refresh();
    const set = c.sdk.setCloudStorage;
    let remote;
    c.sdk.setCloudStorage = async items => {
        c.sdk.setCloudStorage = set;
        await set(items);
        remote = await b.save(id,rev,sample('手机改 Slide'));
    };
    await assert.rejects(a.save(id,rev,sample('电脑改 BPM')),kind('conflict'));
    assert.equal((await a.read(id,remote)).text,'手机改 Slide');
    assert.equal(a.count,3);
    await a.save(randomId(),null,sample('电脑改 BPM'));
    assert.equal((await b.refresh()).length,2);
});

test('空间不足、分段损坏或断网时，上一版可继续读取', async () => {
    const c = client(), v = c.vault, id = randomId();
    await v.refresh();
    const rev = await v.save(id,null,sample());
    const backup = {...c.data};
    await assert.rejects(v.save(id,rev,sample(randomBytes(125000).toString('base64'))),kind('capacity'));
    while (Object.keys(c.data).length < 128) c.data['user_'+Object.keys(c.data).length] = 'x';
    await assert.rejects(v.save(id,rev,sample('变更')),kind('capacity'));
    c.switch({...backup});
    const set = c.sdk.setCloudStorage;
    c.sdk.setCloudStorage = items => set({ [Object.keys(items)[0]]:'被截断的值' });
    await assert.rejects(v.save(id,rev,sample('新稿')),kind('corrupt'));
    assert.deepEqual(c.data,backup);
    c.sdk.setCloudStorage = async items => { await set(items); throw Error('offline'); };
    await assert.rejects(v.save(id,rev,sample('再一次修改')),kind('network'));
    assert.equal((await v.read(id,rev)).text,sample().text);
    assert.deepEqual(c.data,backup);
    c.data[Object.keys(c.data).find(k => k.startsWith('me1_p_'))] = 'xxxx';
    await assert.rejects(v.read(id,rev),kind('corrupt'));
});

test('登录状态、账号切换、请求退避与云设置并发写入', async () => {
    const c = client(), v = c.vault;
    const get = c.sdk.getCloudStorage;
    c.sdk.getCloudStorage = async () => { throw {type:'not_logged_in'}; };
    await assert.rejects(v.refresh(),kind('not_logged_in'));
    assert.ok(!v.connected);
    let count = 0;
    c.sdk.getCloudStorage = () => { if (count++ < 2) throw rate; return get(); };
    await v.refresh();
    assert.deepEqual(c.delays,[1000,2000]);
    const pref = JSON.stringify({Language:1});
    const rev = await v.savePreferences(null,pref);
    assert.deepEqual(await v.preferences(),{rev,text:pref});
    await assert.rejects(v.savePreferences(null,'{}'),kind('conflict'));
    const userB = { me1_owner:randomId() };
    c.switch(userB);
    await assert.rejects(v.save(randomId(),null,sample()),kind('account'));
    assert.ok(!v.connected);
    assert.deepEqual(Object.keys(userB),['me1_owner']);
    assert.deepEqual(v.list(),[]);
});

test('索引写入后网络回执丢失不会提前报成功，重复相同保存可核对', async () => {
    const c = client(), v = c.vault, id = randomId();
    await v.refresh();
    const set = c.sdk.setCloudStorage;
    c.sdk.setCloudStorage = async items => {
        await set(items);
        if (items['me1_d_'+id]) throw Error('offline');
    };
    await assert.rejects(v.save(id,null,sample()),kind('network'));
    c.sdk.setCloudStorage = set;
    const rev = await v.save(id,null,sample());
    assert.equal((await v.read(id,rev)).text,sample().text);
    assert.equal(v.count,3);
});

test('设置白名单排除账号资料、路径与校准，拒绝越界数值或异常字典', () => {
    const allowed = { DxSkin:true, Language:2, Shortcuts:{Mute:'Ctrl+M'}, Volumes:{judge_break:.8} };
    assert.deepEqual(JSON.parse(preferences(JSON.stringify({...allowed, GlobalOffset:10, Offset:-89,
        filename:'private/audio.wav', uid:111, profile:'不应同步', token:'不应保存'}))),allowed);
    for (const text of ['null','{}','{"Speed":999}','{"Language":1.25}','{"Shortcuts":{"__proto__":"x"}}',
        '{"Volumes":{"x":2}}','{"ComboDisplay":10}']) assert.throws(() => preferences(text),kind('corrupt'));
});

test('分段写入后切换账号会中止索引更新', async () => {
    const c = client(), v = c.vault;
    await v.refresh();
    const set = c.sdk.setCloudStorage;
    c.sdk.setCloudStorage = async items => { await set(items); c.switch({me1_owner:randomId()}); };
    await assert.rejects(v.save(randomId(),null,sample()),kind('account'));
    assert.deepEqual(Object.keys(c.data),['me1_owner']);
    assert.ok(!v.connected);
});
