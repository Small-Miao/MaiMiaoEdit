import { withBrowser, openExample, waitWorkspace } from './browser.mjs';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive: true });
await withBrowser(dir, '/', async ({ call, evaluate, waitFor, url, screenshot, errors }) => {
    const size = (width, height, mobile = false) => call('Emulation.setDeviceMetricsOverride',
        { width, height, deviceScaleFactor: 1, mobile });
    const snap = () => evaluate("import('./core.js').then(({studio}) => JSON.parse(studio.Snapshot(false)))");
    async function click(x,y) {
        for (const type of ['mousePressed','mouseReleased'])
            await call('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
        await delay(100);
    }
    async function key(code, modifiers = 0) {
        for (const type of ['rawKeyDown','keyUp']) await call('Input.dispatchKeyEvent', { type, code,
            // 触发浏览器对原生 dialog 的 Escape 默认操作。
            windowsVirtualKeyCode: code === 'Escape' ? 27 : undefined,
            key: code.replace(/^Key/, ''), modifiers });
        await delay(110);
    }
    async function capture(name) {
        await delay(320);
        await screenshot('artifacts/web/' + name + '.png');
        if (errors.length) throw Error(errors.join('\n'));
    }
    await size(1280,800);
    const start = Date.now();
    await call('Page.navigate', { url });
    await waitFor('document.documentElement.dataset.ready === "true"');
    console.log('冷启动',Date.now()-start,'ms');
    await capture('home');
    await openExample(evaluate);
    await waitFor("import('./canvas.js').then(({scene}) => scene.duration === 12000 && scene.wave.length >= 12000 && scene.wave.length < 12100)");
    const original = await snap();
    assert.equal(original.title,'Starlight');
    await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 168, y: 440 });
    await capture('compose');
    await click(254,16);
    await waitFor('!!document.querySelector(".prefs[open]")');
    await capture('audio');
    await evaluate(`document.querySelector('.prefs [role="switch"]').click()`);
    assert.equal(await evaluate("import('./core.js').then(({studio}) => JSON.parse(studio.GetPreferences()).Ticks)"),false);
    await evaluate(`document.querySelector('.prefs [role="switch"]').click();document.querySelector('.prefs').close()`);
    await key('KeyK',2);
    await waitFor('!!document.querySelector(".keymap[open]")');
    await evaluate(`(() => {
        const search = document.querySelector('.keymap input');
        search.value = 'Alt + B';
        search.dispatchEvent(new Event('input'));
    })()`);
    assert.equal(await evaluate("document.querySelectorAll('.keymap section div').length"),1);
    await evaluate("document.querySelector('.keymap section div button').click()");
    await key('KeyB');
    assert.match(await evaluate("document.querySelector('.keymap footer span').textContent"), /已用于/);
    await key('Escape');
    await capture('shortcut');
    await evaluate(`document.querySelector('.keymap nav button[data-group="文件"]').click()`);
    assert.equal(await evaluate("document.querySelectorAll('.keymap section div').length"),0);
    await evaluate(`document.querySelector('.keymap nav button[data-group="物件修饰"]').click()`);
    assert.equal(await evaluate("document.querySelectorAll('.keymap nav button[aria-pressed=true]').length"),1);
    assert.equal(await evaluate("document.querySelectorAll('.keymap section div').length"),1);
    await evaluate("document.querySelector('.keymap .reset-bindings').click()");
    await waitFor('document.querySelectorAll("dialog[open]").length === 2');
    await key('Escape');
    await waitFor('document.querySelectorAll("dialog[open]").length === 1');
    await capture('key-filter');
    await key('Escape');
    await waitFor('!document.querySelector(".keymap[open]")');
    await key('Space');
    await delay(400);
    await key('Space');
    assert.ok((await snap()).position > original.position + 160, '音乐播放时钟未前进');
    await key('KeyT',2);
    await waitFor('!!document.querySelector(".code[open] textarea")');
    await capture('text');
    const edit = value => evaluate(`(() => {
        const input = document.querySelector('.code textarea');
        input.value = ${JSON.stringify(value)};
        input.dispatchEvent(new InputEvent('input', {bubbles:true}));
        document.querySelector('.code footer button.primary').click();
    })()`);
    await edit('(150){8}1z9[4:1],E');
    assert.ok(await evaluate('!!document.querySelector(".code .error")'));
    assert.equal((await snap()).text, original.text);
    await edit('(150){8}1z5[4:1],2,3,E');
    assert.match((await snap()).text,/1z5/);
    await key('KeyZ',2);
    assert.equal((await snap()).text, original.text);
    await key('KeyY',2);
    assert.match((await snap()).text,/1z5/);
    await key('KeyZ',2);
    console.log('编辑、校验、设置、播放与撤销重做通过');
    for (const [x,name,page] of [[660,'setup',0],[861,'design',3],[727,'timing',2],[928,'verify',4],[995,'review',6],[794,'return',1]]) {
        await click(x,16);
        await waitWorkspace(waitFor, page);
        assert.equal((await snap()).page,page, '从常驻页签切换到 ' + name);
        if (page === 0) {
            await click(235,291);
            await waitFor('document.activeElement.classList.contains("project-field")');
            await evaluate("document.activeElement.value='曲名测试'");
            await key('Tab');
            assert.equal((await snap()).title,'曲名测试');
            assert.equal(await evaluate('document.activeElement.placeholder'),'输入作曲者');
            await evaluate("document.activeElement.value='取消测试'");
            await key('Escape');
            assert.equal((await snap()).artist,original.artist);
            await key('KeyZ',2);
            assert.equal((await snap()).text, original.text);
        }
        await capture(name);
        if (page === 4) {
            await click(462,320);
            assert.ok(Math.abs((await snap()).position-6133) < 10, '峰值指向示例曲最密集一秒的第一个判定');
        }
    }
    await key('F5');
    await capture('preview');
    await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 364, y: 758 });
    await delay(230);
    await click(364,758);
    const paused = (await snap()).position;
    await delay(170);
    assert.equal((await snap()).position, paused, '全屏暂停');
    await click(817,758);
    for (const [type,x] of [['mousePressed',520],['mouseMoved',600],['mouseMoved',702],['mouseReleased',702]])
        await call('Input.dispatchMouseEvent', {type,x,y:758,button:'left',buttons:type==='mouseReleased'?0:1,clickCount:1});
    await delay(210);
    assert.ok(Math.abs((await snap()).position-9000)<100, '全屏拖动到四分之三');
    await capture('preview-bar');
    // Starlight 9 秒处没有待判定物件。沿中心竖线测量圆环底部到控制条上沿的空白。
    async function checkGap() {
        const gap = await evaluate(`(() => {
            const canvas = document.querySelector('#studio');
            const h = canvas.height, y0 = Math.floor(h * .83);
            const rgba = canvas.getContext('2d').getImageData(Math.floor(canvas.width / 2),y0,1,h-y0).data;
            let ring = -1;
            for (let i = 0; i < rgba.length; i += 4) {
                const high = Math.max(rgba[i],rgba[i+1],rgba[i+2]);
                if (high > 140) ring = i / 4;
                else if (ring >= 0 && i / 4 > ring + 3 && high > 12)
                    return (i / 4 - ring - 1) * canvas.clientHeight / h;
            }
            return -1;
        })()`);
        console.log('判定环与全屏控制条间距', gap, 'px');
        assert.ok(gap >= 24);
    }
    await checkGap();
    await size(1570,980);
    await waitFor('document.querySelector("#studio").clientWidth === 1570');
    await call('Input.dispatchMouseEvent', { type: 'mouseMoved', x: 700, y: 934 });
    await capture('preview-wide');
    await checkGap();
    await size(1280,800);
    await waitFor('document.querySelector("#studio").clientWidth === 1280');
    await waitFor('document.querySelector("#studio").classList.contains("preview-idle")');
    await click(903,758);
    assert.ok((await snap()).full, '初次触碰隐藏按钮只唤醒');
    await delay(180);
    await click(903,758);
    assert.ok(!(await snap()).full && (await snap()).page === 1, '退出按钮返回编排');
    if ((await snap()).position !== original.position) await key('Home');
    await size(896,560,true);
    await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 });
    await delay(250);
    const point = (x,y,id=1) => ({ x:x*.7, y:y*.7, id });
    const touch = (type, ...touchPoints) => call('Input.dispatchTouchEvent',{ type, touchPoints });
    async function tap(x,y) {
        await touch('touchStart',point(x,y));
        await touch('touchEnd');
        await delay(125);
    }
    await tap(74,413);
    await capture('zones');
    await touch('touchStart',point(670,277));
    await touch('touchStart',point(670,277),point(512,641,2));
    await touch('touchMove',point(712,201),point(470,717,2));
    await touch('touchEnd');
    await delay(160);
    const zoom = await evaluate("import('./canvas.js').then(({scene}) => scene.zoom)");
    assert.ok(zoom > 1.25);
    assert.equal((await snap()).text,original.text);
    await capture('zoom');
    await size(560,896,true);
    await delay(150);
    await size(896,560,true);
    await delay(200);
    await tap(667,276);
    await tap(688,418);
    await tap(591,460);
    await capture('slide');
    await tap(1200,425);
    await capture('slide-applied');
    assert.match((await snap()).text,/1z5\[/);
    console.log('手机横竖屏、缩放、触摸区 A1 → B2 → C 采用 1z5 通过');
    console.log('页面内存', Math.round((await call('Runtime.getHeapUsage')).usedSize/1048576), 'MiB JS 堆');
});
