import { withBrowser } from './browser.mjs';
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
    await click(668,613);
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
    for (const [x,name] of [[990,'setup'],[1099,'design'],[1152,'timing'],[1200,'verify'],[1255,'review'],[1044,'return']]) {
        await click(x,16);
        await capture(name);
    }
    await key('F5');
    await capture('preview');
    await key('Escape');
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
