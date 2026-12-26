// 用实际的浏览器指针拖动和删除、撤销结果检查选区。测试谱只在内存中打开，使用静音虚拟音轨。
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { withBrowser } from './browser.mjs';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive:true });

async function setup() {
    const { studio } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()), Muted:true, Sfx:0, OsuCursor:false}));
    studio.ReduceMotion(true);
    const notes = '(120){4}1/3/5/7,2/4/6/8,1h[4:2]/3-6[4:2]/5/A5/7,,,,,,,E';
    studio.OpenProject('&title=矩形选择\n&lv_5=12\n&inote_5=\n' + notes, 5, 0, '', null);
    const canvas = document.querySelector('#studio');
    const rect = canvas.getBoundingClientRect();
    const { w, h } = scene;
    Object.assign(window, { studio, snapshot, scene, original:snapshot().text });
    return { w, h, sx:rect.width/w, sy:rect.height/h, x:rect.left, y:rect.top };
}

await withBrowser(root, '/selection/', async ({call, evaluate, waitFor, url, screenshot}) => {
    await call('Emulation.setDeviceMetricsOverride',{ width:1280, height:800, deviceScaleFactor:1, mobile:false });
    await call('Page.navigate',{url});
    await waitFor('document.documentElement.dataset.ready==="true"');
    const { w, h, sx, sy, x, y } = await evaluate('(' + setup.toString() + ')()');
    await waitFor('snapshot().page===1 && !snapshot().home && snapshot().position===0');
    // 直接调用 WASM 的打开和撤销不会经过 DOM 键盘事件。和真实输入一样请求重绘，等命中表更新后再点击。
    const paint = () => evaluate('new Promise(resolve => { scene.redraw = true; requestAnimationFrame(() => requestAnimationFrame(() => resolve(true))); })');
    await paint();
    const point = (type, [u,v], shift) => call('Input.dispatchMouseEvent', {
        type, x:x+u*sx, y:y+v*sy, button:'left', buttons:type==='mouseReleased' ? 0 : 1,
        clickCount:1, modifiers:shift ? 8 : 0
    });
    async function drag(from, to, shift, shot) {
        await point('mousePressed',from,shift);
        await point('mouseMoved',to,shift);
        if (shot) {
            await paint();
            await screenshot('artifacts/web/selection-' + shot + '.png');
        }
        await point('mouseReleased',to,false);
    }
    async function check(first, description) {
        assert.ok(await evaluate('snapshot().text===original && snapshot().position===0'),description + '，框选本身不改谱或定位');
        const remaining = await evaluate(`(() => {
            const key = (name,flags) => {
                studio.Keyboard(name,flags,true,false);
                studio.Keyboard(name,flags,false,false);
            };
            key('Delete',0);
            const text = snapshot().text;
            if (text!==original) key('Z',1);
            return text.split('{4}')[1].split(',').slice(0,3).join(',');
        })()`);
        assert.equal(remaining, first, description);
        assert.ok(await evaluate('snapshot().text===original'),'撤销后保留测试谱原文');
        await paint();
    }

    const width = w-155-28, head = 28+width/2, tx = ms => head + ms*width/6000;
    const notes = '1/3/5/7,2/4/6/8,1h[4:2]/3-6[4:2]/5/A5/7';
    await drag([head-21,94],[tx(500)+20,144],true,'timeline');
    await check('1/7,2/6/8,1h[4:2]/3-6[4:2]/5/A5/7','同拍只选第三至五轨');
    await drag([tx(1000)+16,145],[tx(1000)-16,139],true);
    await check(notes.replace('/A5',''),'反向框选同拍同轨的下半行');
    await drag([tx(1000)+3,59],[tx(1200),71],true);
    await check(notes,'擦过头部但未含中心');
    await drag([tx(1800),59],[tx(2700),109],true);
    await check(notes,'长条、轨迹与尾点不算头部');
    await drag([tx(2000),64],[tx(850),77],true);
    await check(notes.replace('1h[4:2]/',''),'从尾点起拖仍只框选头部');
    await point('mousePressed',[head,173],true);
    await point('mouseReleased',[head,173],true);
    await check(notes.replace('/7,',','),'Shift 单击仍可直接选中物件');

    const cx = (w-120)/2, cy = (h+150)/2;
    const outside = [w-372,212], inside = [cx+12,cy-(h-250)*.27];
    await drag(outside,inside,false,'disc');
    await check(notes.slice(2),'从圆外起拖');
    await drag(inside,[w-45,25],false);
    await check(notes.slice(2),'从圆内拖出至其他面板');
    await point('mousePressed',[head-20,57],true);
    await point('mouseMoved',[tx(1500),195],true);
    await evaluate('window.dispatchEvent(new Event("blur"))');
    await point('mouseReleased',[tx(1500),195],false);
    await check(notes,'失焦取消框选');
    await drag([head-20,191],[head-120,191],false);
    await waitFor('snapshot().position>200');
    assert.ok(await evaluate('snapshot().text===original && JSON.parse(studio.GetPreferences()).Muted'));
    console.log('Web 物件中心、分轨与分行、反向、长条、圆内外、失焦取消、普通拖动定位及撤销通过');
});
