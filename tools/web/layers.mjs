// 使用独立浏览器配置验证旧偏好回退、真实 WASM 图层命中和设置侧栏。
import { withBrowser, waitWorkspace } from './browser.mjs';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive:true });

async function prepare(source) {
    const { studio, editor } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const canvas = document.querySelector('#studio');
    const frame = () => studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, 500, false);
    const act = (x, y, flags = 0) => {
        for (const event of ['down','up']) studio.Pointer(event, x, y, 0, flags, 0);
        frame();
    };
    const press = (key, flags = 0) => {
        studio.Keyboard(key, flags, true, false);
        studio.Keyboard(key, flags, false, false);
        frame();
    };
    const text = () => JSON.parse(studio.Snapshot(false)).text;
    studio.OpenProject(source, 5, 500, '', null);
    studio.Media('layers.wav',4000,'','','');
    // 从实际画布取色，两个重叠区间都包含 650 ms。采样点避开白色播放头和拍线。
    const layerPixels = () => {
        frame();
        const ctx = canvas.getContext('2d'), { w, h } = scene;
        const pixel = (x,y) => Array.from(ctx.getImageData(Math.floor(x * canvas.width / w),
            Math.floor(y * canvas.height / h),1,1).data).slice(0,3);
        const x = 150 + (w-490)*650/4000;
        return { upper:pixel(x,h-18), lower:pixel(x,h-8), track:pixel(w-253,85) };
    };
    Object.assign(window, { studio, editor, frame, act, press, text, layerPixels });
    frame();
}

await withBrowser(root, '/', async ({ call, evaluate, waitFor, url, screenshot, reload }) => {
    const source = '&title=Layers\n&inote_5=\n(120){4}1,\n@*{8}(240)3b,4,*@\n@{4}7h[4:1],8,\n2,6,5,E';
    const ready = 'document.documentElement.dataset.ready === "true"';
    const open = () => evaluate('(' + prepare.toString() + ')(' + JSON.stringify(source) + ')');
    const settings = async () => {
        await evaluate('act(310,20)');
        await waitFor('!!document.querySelector(".prefs[open]")');
        await evaluate(`[...document.querySelectorAll('.prefs nav button')].find(b => b.textContent === '无理检测').click()`);
        await waitFor('!!document.querySelector(".muri-guide:not([hidden])")');
        await delay(600);
    };
    const prefs = () => evaluate('JSON.parse(studio.GetPreferences()).Muri');
    await call('Page.navigate', { url });
    await waitFor(ready);
    await open();
    await waitWorkspace(waitFor, 1);
    assert.equal(await evaluate('editor.Validate(text(),5)'), '');
    const all = await evaluate('layerPixels()');
    assert.ok(all.upper[0] > all.upper[2] && all.lower[0] < all.lower[2], '非独显时底部同时显示橙色、紫色叠加流');
    await screenshot('artifacts/web/layers-all.png');
    const only = await evaluate('act(177,152); layerPixels()');
    assert.deepEqual(only.upper, only.lower, '独显时隐藏底部色带');
    assert.ok(only.track[2] > all.track[2] + 10 && only.track[2] < 230, '独显层的时间轴有半透明紫色背景');
    await screenshot('artifacts/web/layers-solo.png');
    assert.deepEqual(await evaluate('act(177,152); layerPixels()'), all, '退出独显后恢复原色和底部概览');
    await evaluate('act(17,152); act(222,120); press("A",1); press("Delete")');
    const filtered = await evaluate('text()');
    assert.match(filtered, /3b,4,/);
    assert.match(filtered, /7h\[4:1\],8,/);
    assert.doesNotMatch(filtered, /2,6,5,/, '全选删除只改动可编辑层');
    await evaluate('press("Z",1); act(17,152,4); press("A",1); press("Delete")');
    const solo = await evaluate('text()');
    assert.match(solo, /2,6,5,/);
    assert.match(solo, /3b,4,/);
    assert.doesNotMatch(solo, /7h\[4:1\],8,/, '独显仅选中一条叠加流');
    await evaluate('press("Z",1); act(177,152); act(222,120); act(75,120)');
    assert.equal(await evaluate('text()'), source);
    await screenshot('artifacts/web/layers.png');
    await evaluate('act(105,56); act(150,56)');
    assert.match(await evaluate('text()'), /@\*\{8\},\*@/);
    await evaluate('press("Z",1)');
    assert.equal(await evaluate('text()'), source);
    const defaults = { HandRadiusPercent:100, TapOnSlideMs:200 };
    assert.deepEqual(await prefs(), defaults);
    await settings();
    const ranges = await evaluate(`[...document.querySelectorAll('.muri-settings input[type=range]')].map(s => [s.min,s.max,s.step,s.value].map(Number))`);
    assert.deepEqual(ranges, [[0,200,10,100],[150,250,5,200]]);
    const preview = await evaluate(`(() => {
        const sliders = document.querySelectorAll('.muri-settings input[type=range]');
        [160,250].forEach((v,i) => { sliders[i].value = v; sliders[i].dispatchEvent(new Event('input')); });
        const guide = document.querySelector('.muri-guide'), rect = guide.getBoundingClientRect();
        return { text:guide.innerText, fits:rect.left >= document.querySelector('.prefs').getBoundingClientRect().right &&
            rect.right <= innerWidth && rect.bottom <= innerHeight && rect.top >= 0, edge:guide.querySelector('.muri-rail').style.getPropertyValue('--edge') };
    })()`);
    assert.ok(preview.fits);
    assert.match(preview.text,/48 px/);
    assert.match(preview.text,/148 px/);
    assert.match(preview.text,/210 ms · 范围内/);
    assert.equal(preview.edge,'0%');
    assert.equal(await evaluate('text()'),source);
    await screenshot('artifacts/web/muri.png');
    await waitFor("JSON.parse(localStorage.getItem('maieditor.preferences')).Muri?.TapOnSlideMs === 250");
    await reload();
    await waitFor(ready);
    await open();
    await waitWorkspace(waitFor, 1);
    assert.deepEqual(await prefs(), { HandRadiusPercent:160, TapOnSlideMs:250 });
    await settings();
    const maxRadius = await evaluate(`(() => {
        const radius = document.querySelector('.muri-settings input[type=range]');
        radius.value = 200;
        radius.dispatchEvent(new Event('input'));
        const zone = document.querySelector('.muri-zone'), hand = zone.querySelector('.muri-hand');
        const space = zone.getBoundingClientRect(), diameter = hand.getBoundingClientRect().width;
        return { text:zone.parentElement.innerText, margin: (space.width - diameter) / 2 * zone.offsetWidth / space.width,
            ratio:diameter / zone.querySelector('span').getBoundingClientRect().width };
    })()`);
    assert.match(maxRadius.text,/60 px/);
    assert.match(maxRadius.text,/160 px/);
    assert.ok(maxRadius.margin >= 112 && Math.abs(maxRadius.ratio - .6) < .01, '手部最大半径在移动到两端时也能完整显示');
    await call('Emulation.setDeviceMetricsOverride', {width:915,height:480,deviceScaleFactor:1,mobile:false});
    await delay(350);
    await screenshot('artifacts/web/muri-wide.png');
    assert.ok(await evaluate(`(() => {
        const r = document.querySelector('.muri-guide').getBoundingClientRect();
        return r.left >= document.querySelector('.prefs').getBoundingClientRect().right && r.right <= innerWidth &&
            r.top >= 0 && r.bottom <= innerHeight;
    })()`), '小屏横向布局仍看得到完整侧栏');
    await evaluate(`document.querySelector('.muri-settings button').click()`);
    assert.deepEqual(await prefs(), defaults);
    assert.match(await evaluate(`document.querySelector('.muri-guide').innerText`), /210 ms · 范围外/);
    await evaluate(`document.querySelector('.prefs nav button').click()`);
    await waitFor('document.querySelector(".muri-guide").hidden');
    console.log('Web 图层选择、撤销、MiaCode 参数范围、可视化、保存及复位通过');
});
