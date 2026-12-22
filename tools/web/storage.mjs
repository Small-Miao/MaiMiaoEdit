import { withBrowser } from './browser.mjs';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});
await withBrowser(dir, '/editor/', async ({ call, evaluate, waitFor, url, screenshot, reload }) => {
    const run = f => evaluate('(' + f.toString() + ')()');
    const ready = async () => {
        await waitFor('document.documentElement.dataset.ready === "true"');
        await run(async () => {
            const { studio, editor } = await import('./core.js');
            const { snapshot } = await import('./projects.js');
            const { read } = await import('./local.js');
            const root = await navigator.storage.getDirectory();
            const make = async (name, text) => {
                const handle = await root.getFileHandle(name, {create:true});
                const writer = await handle.createWritable();
                await writer.write(text);
                await writer.close();
                return handle;
            };
            Object.assign(window,{ studio, editor, snapshot, read, root, make });
        });
    };
    async function shortcut(letter, shift = false) {
        for (const type of ['rawKeyDown','keyUp']) await call('Input.dispatchKeyEvent', { type, key: letter, code:'Key'+letter, modifiers: shift ? 10 : 2 });
        await delay(110);
    }
    async function click(selector) {
        await waitFor('!!document.querySelector(' + JSON.stringify(selector) + ')');
        await evaluate('document.querySelector(' + JSON.stringify(selector) + ').click()');
        await delay(125);
    }
    async function edit(raw, finish = true) {
        await shortcut('T');
        await waitFor('!!document.querySelector(".code textarea")');
        await evaluate(`(() => {
            const input = document.querySelector('.code textarea');
            input.value = ${JSON.stringify(raw)};
            input.dispatchEvent(new InputEvent('input', { bubbles:true }));
        })()`);
        if (finish) await click('.code footer .primary');
    }
    await call('Page.navigate',{ url });
    await ready();
    await run(async () => {
        window.original = await make('majdata.txt',editor.Example() + '&custom=保留\n&inote_2=\n(120){4}1,3,E\n');
        window.music = await make('track.wav',editor.ExampleAudio());
        const testImage = document.createElement('canvas');
        testImage.width = 114;
        testImage.height = 72;
        const ctx = testImage.getContext('2d');
        ctx.fillStyle = '#385396';
        ctx.fillRect(0,0,114,72);
        const cover = await make('bg.png', await new Promise(resolve => testImage.toBlob(resolve)));
        window.showOpenFilePicker = async () => [original,music,cover];
        window.showSaveFilePicker = async ({suggestedName}) => root.getFileHandle(suggestedName,{create:true});
    });
    await shortcut('O');
    await click('dialog.browser nav button');
    await screenshot('artifacts/web/browse.png');
    await click('dialog.browser footer .primary');
    await waitFor("snapshot().hasProject && snapshot().title === 'Starlight'");
    await edit('(150){8}1z5[4:1],2,3,E');
    assert.ok(await evaluate('snapshot().dirty'));
    await shortcut('S');
    await waitFor("!snapshot().dirty && snapshot().message.includes('已写入')");
    const written = await run(async () => (await original.getFile()).text());
    assert.ok(written.includes('1z5') && written.includes('&custom=保留') && written.includes('&inote_2'));
    assert.deepEqual(await run(async () => {
        const records = await read('projects');
        const item = records[0];
        return [records.length,item.levels,item.thumbnail?.length,item.thumbnail?.[0]];
    }),[1,(1<<2)|(1<<5),72*72*4,0x38], '最近项目持久化难度和方形曲封');
    await edit('(150){8}1,2h[4:1],3,E');
    await run(() => make('majdata.txt',editor.Example().replace('Starlight','外部编辑')));
    await shortcut('S');
    await waitFor('!!document.querySelector("dialog[aria-label=原文件已被修改]")');
    await screenshot('artifacts/web/overwrite.png');
    await click('dialog footer button:first-of-type');
    assert.ok(await evaluate('snapshot().dirty'));
    assert.match(await run(async () => (await original.getFile()).text()),/外部编辑/);
    await shortcut('S');
    await click('dialog footer button:nth-of-type(2)');
    await waitFor('!snapshot().dirty');
    assert.match(await evaluate('snapshot().message'),/本机副本/);
    assert.match(await run(async () => (await original.getFile()).text()),/外部编辑/);
    await edit('(150){8}1,2h[4:1],4,E');
    await shortcut('S',true);
    await waitFor("!snapshot().dirty && snapshot().message.includes('maidata.txt')");
    assert.match(await run(async () => (await (await root.getFileHandle('maidata.txt')).getFile()).text()),/2h\[4:1\],4/);
    console.log('写回、外部变更检测、取消、独立本机副本与另存通过');
    await shortcut('E',true);
    await click('dialog.export footer .primary');
    await waitFor("snapshot().message.includes('已写入 谱面包')");
    const result = await run(async () => {
        const { unpack } = await import('./archives.js');
        const record = await unpack(await (await root.getFileHandle('Starlight.maiz')).getFile());
        return [record.text === snapshot().text, record.media.music.size === (await music.getFile()).size];
    });
    assert.deepEqual(result,[true,true]);
    await run(() => studio.Compare(editor.Example()));
    const press = async (x,y) => {
        for (const type of ['mousePressed','mouseReleased']) await call('Input.dispatchMouseEvent',
            { type,x,y,button:'left',clickCount:1 });
        await delay(135);
    };
    const fill = async text => {
        await waitFor('!!document.querySelector("#inputs input")');
        await evaluate(`(() => {
            const input = document.querySelector('#inputs input');
            input.value = ${JSON.stringify(text)};
            input.dispatchEvent(new InputEvent('input',{bubbles:true}));
            input.dispatchEvent(new KeyboardEvent('keydown',{key:'Enter'}));
        })()`);
        await delay(175);
    };
    await delay(180);
    await press(989,214);
    await screenshot('artifacts/web/parallel.png');
    const beforeRestore = await evaluate('snapshot().text');
    await press(1190,334);
    await press(700,818);
    assert.notEqual(await evaluate('snapshot().text'), beforeRestore, '并排审阅单处还原写入新版');
    await screenshot('artifacts/web/review-undo.png');
    await press(700,818);
    assert.equal(await evaluate('snapshot().text'), beforeRestore, '按钮撤销只回退刚刚的还原');
    assert.equal(await evaluate('snapshot().review.Before'), await evaluate('editor.Example()'), '原稿只读');
    await press(979,819);
    await press(1249,821);
    await fill('检查这段滑轨');
    await waitFor('snapshot().review.Marks.length === 1');
    await press(1249,821);
    await fill('已核对时间');
    await press(1330,274);
    await waitFor('snapshot().review.Marks[0].Resolved');
    await screenshot('artifacts/web/thread.png');
    assert.equal(await evaluate('snapshot().review.Marks[0].Replies[0].Text'),'已核对时间');
    await shortcut('S');
    await click('dialog.export footer .primary');
    await waitFor("snapshot().message.includes('审阅包')");
    assert.ok(await run(async () => {
        const { unpack } = await import('./archives.js');
        const saved = await unpack(await (await root.getFileHandle('Starlight.maireview')).getFile());
        return saved.review.Before === editor.Example() && saved.review.After === snapshot().text &&
            saved.review.Marks[0].Resolved && saved.review.Marks[0].Replies[0].Text === '已核对时间' &&
            !snapshot().reviewDirty &&
            await (await (await root.getFileHandle('maidata.txt')).getFile()).text() === snapshot().text;
    }));
    console.log('真实浏览器文件系统写入并复读 .maiz 和 .maireview 通过');
    await shortcut('T');
    await waitFor('!!document.querySelector(".code[open]")');
    await run(() => {
        const input = document.querySelector('.code textarea');
        input.value = '(120){4}1z9[4:';
        input.dispatchEvent(new InputEvent('input',{bubbles:true}));
    });
    await waitFor("read('drafts').then(rows => rows.some(r => r.raw === '(120){4}1z9[4:'))");
    console.log('已保留未通过语法检查的临时输入，准备刷新');
    await reload();
    await delay(200);
    await ready();
    await shortcut('R');
    await click('dialog.recovery section button');
    await waitFor('!!document.querySelector(".code[open] textarea")');
    assert.equal(await evaluate("document.querySelector('.code textarea').value"),'(120){4}1z9[4:');
    assert.ok(await evaluate("!snapshot().chartDirty && snapshot().review.Marks[0].Resolved"));
    console.log('刷新后恢复未通过语法检查的 Simai 原文及已保存的审阅状态通过');
    assert.deepEqual(await run(async () => {
        const { writeOriginal, readSelection } = await import('./files.js');
        let denied = false, failed = false, aborted = false, invalid = false;
        try { await writeOriginal({ requestPermission: async () => 'denied' },new Blob()); } catch { denied = true; }
        try { await writeOriginal({ createWritable: async () => ({
            write: async () => { throw Error('磁盘写入失败'); }, abort: async () => { aborted = true; }
        }) },new Blob()); } catch { failed = true; }
        try { await readSelection([{name:'maidata.txt',file:new File(['不是谱面'],'maidata.txt')}]); } catch { invalid = true; }
        return [denied,failed,aborted,invalid];
    }),[true,true,true,true]);
    await run(() => {
        const input = document.querySelector('.code textarea');
        input.value = '(120){4}1,2,3,E';
        input.dispatchEvent(new InputEvent('input',{bubbles:true}));
    });
    await click('.code footer .primary');
    await run(() => {
        const put = IDBObjectStore.prototype.put;
        IDBObjectStore.prototype.put = function(...args) {
            if (this.name === 'projects') throw new DOMException('空间不足','QuotaExceededError');
            return put.apply(this,args);
        };
        studio.RestorePage(false,false);
    });
    await shortcut('S');
    await waitFor("snapshot().message.includes('空间不足')");
    assert.ok(await evaluate("snapshot().dirty && snapshot().text.includes('1,2,3,E')"));
    console.log('文件权限、写入中断、无效文本与存储配额失败时保留原稿通过');
});
