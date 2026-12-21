// 通过浏览器中的真实 WASM 文档和画布命中区检查 Design，始终使用独立临时配置。
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { withBrowser } from './browser.mjs';
import { mediaTests } from './alpha-media.mjs';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive: true });

async function prepare() {
    const { studio, editor } = await import('./core.js');
    const { scene, previewSurface } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    const { filterBackend } = await import('./filters.js');
    const canvas = document.querySelector('#studio');
    const frame = (ms = 1120) => studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, ms, false);
    const point = (kind, x, y, flags = 0, button = 0) => studio.Pointer(kind, x, y, button, flags, 0);
    const act = (x, y, flags = 0) => { point('down',x,y,flags); point('up',x,y,flags); frame(); };
    const press = (key, flags = 0) => {
        studio.Keyboard(key, flags, true, false);
        studio.Keyboard(key, flags, false, false);
        frame();
    };
    const edit = value => { studio.FieldChanged(0, value, true); frame(); };
    const drag = (x,y,dx,dy,end = 'up') => {
        point('down',x,y);
        point('move',x+dx,y+dy);
        frame();
        const during = snapshot().text;
        if (end === 'Escape') press('Escape');
        point(end === 'cancel' ? end : 'up',x+dx,y+dy);
        frame();
        return during;
    };
    studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), Muted:true, OsuCursor:false }));
    Object.assign(window, { studio, editor, snapshot, canvas, frame, point, act, press, edit, drag, scene,
        filterBackend, previewSurface, text: () => snapshot().text, undo: () => press('Z',1), esc: () => press('Escape'),
        centre: scene.w/2-60, right: scene.w-360, span: scene.w-600 });
}

// 大量同拍标记只投影一次。截取真正交给画布的两行，验证位置和更新条件。
function installSummaryProbe() {
    const ctx = canvas.getContext('2d'), draw = ctx.drawImage.bind(ctx);
    let rows = [], last;
    ctx.drawImage = (image, ...args) => {
        if (image.height === 2 && args[2] === image.width && args[3] === 1)
            rows.push({ image, top:args[1], smooth:ctx.imageSmoothingEnabled });
        draw(image, ...args);
    };
    window.summaryChart = (colour, ms) => {
        const source = '&inote_5=(120){4}1,,,,\n' + ('@' + colour + '\n').repeat(2000) + '@{4}3,\n2,E';
        studio.OpenProject(source,5,0,'',null);
        studio.Media('Starlight.wav',ms,'','','');
        return editor.Validate(source,5);
    };
    window.readSummary = (ms, duration) => {
        rows = [];
        frame(ms);
        const image = rows[0]?.image;
        if (!image || rows.length !== 2 || rows[1].image !== image || rows[0].top !== 0 ||
            rows[1].top !== 1 || rows.some(r=>r.smooth)) throw Error('概览应使用同一贴图的两行，禁用插值');
        const pixels = image.getContext('2d').getImageData(0,0,image.width,2).data;
        const x = Math.floor(image.width * 2000 / duration);
        const read = at => Array.from(pixels.slice(4*at,4*at+4));
        const same = last === image;
        last = image;
        return { same, width:image.width, event:read(x), stream:read(image.width+x),
            visible:pixels.reduce((sum,v,i)=>sum+(i%4===3 && v>0 ? 1 : 0),0) };
    };
}

async function summaryTests(call, evaluate) {
    await evaluate('(' + installSummaryProbe.toString() + ')()');
    assert.equal(await evaluate('summaryChart("AB01EF",12000)'), '');
    const first = await evaluate('readSummary(0,12000)');
    assert.deepEqual(first.event,[171,1,239,255]);
    assert.deepEqual(first.stream,[102,255,204,255]);
    assert.equal(first.visible,2);
    assert.deepEqual(await evaluate('readSummary(5000,12000)'),{...first,same:true},'拖动播放头复用概览');
    await evaluate('studio.Media("Starlight.wav",6000,"","","")');
    assert.deepEqual(await evaluate('readSummary(0,6000)'),first,'时长变化重新投影');
    assert.equal(await evaluate('summaryChart("FFCC00",6000)'), '');
    const changed = await evaluate('readSummary(0,6000)');
    assert.deepEqual(changed,{...first,event:[255,204,0,255]},'换曲重新着色');
    await call('Emulation.setDeviceMetricsOverride', {width:1280,height:800,deviceScaleFactor:2,mobile:false});
    const resized = await evaluate('readSummary(0,6000)');
    assert.notEqual(resized.width,first.width);
    assert.deepEqual(resized,{...changed,width:resized.width},'高分屏改变宽度后仍分行显示');
}

async function exercise({ call, evaluate, waitFor, screenshot }, software) {
    await evaluate('act(scene.w/2+235,scene.h/2+260)');
    await waitFor('scene.wave?.length > 0 && snapshot().page === 3');
    const original = await evaluate('text()');
    assert.match(original, /Simai Alpha/);
    assert.equal(await evaluate('editor.Validate(text(),5)'), '');
    const backend = software ? 'canvas2d' : 'webgl2';
    await waitFor('filterBackend() !== "idle"');
    const composed = await evaluate(`(() => {
        const pixel = () => canvas.getContext('2d').getImageData(42,650,1,1).data.join(',');
        frame();
        const before = pixel();
        for (const ms of [2020,3880,5340,6710,7650,7900]) frame(ms);
        const width = previewSurface(() => studio.RenderPreview()).width;
        const later = pixel();
        frame();
        return { backend:filterBackend(), width, before, later, after:snapshot().page, full:snapshot().full };
    })()`);
    assert.equal(composed.backend, backend);
    assert.ok(composed.width >= 1440 && composed.after === 3 && !composed.full);
    assert.equal(composed.before, composed.later, '滤镜越过圆盘视口');
    assert.equal(await evaluate('text()'), original);
    if (software) { console.log('禁用 WebGL 后保留 Canvas 预览和编辑'); return; }

    const checkOriginal = async () => assert.equal(await evaluate('text()'), original);
    const rewind = async () => { await evaluate('undo()'); await checkOriginal(); };
    const shifted = await evaluate('drag(centre,236,span*.1,73);text()');
    assert.match(shifted, /"STARLIGHT",3\.2,0\.1,-0\.35,38/);
    assert.match(shifted, /"Simai Alpha",3\.2,0,0\.45,24/);
    await rewind();
    assert.equal(await evaluate('press("Y",1);text()'), shifted);
    await rewind();
    for (const end of ['Escape','cancel']) {
        assert.equal(await evaluate('drag(centre,236,60,50,"' + end + '")'), original);
        await checkOriginal();
    }
    await evaluate('act(centre,236);act(right+50,555)');
    assert.equal(await evaluate('drag(right+100,720,79,0)'), original, '滑杆中途写入了文档');
    assert.match(await evaluate('text()'), /"STARLIGHT",3\.2,0,-0\.45,38/);
    await evaluate('act(right+50,555);drag(right+110,720,70,0,"cancel")');
    await checkOriginal();
    assert.equal(await evaluate('drag(right+110,720,70,0)'), original);
    assert.match(await evaluate('text()'), /"STARLIGHT",3\.2,0\.007,-0\.45,38/);
    await rewind();
    await evaluate('act(right+200,477);edit("测试字幕");act(right+200,633);edit("NaN")');
    const changed = original.replace('STARLIGHT','测试字幕');
    assert.equal(await evaluate('text()'), changed, '无效字号改动了原谱面');
    await evaluate('esc()');
    await rewind();
    assert.match(await evaluate('act(centre,236);act(right+325,757);act(right+56,594);act(right+32,683);text()'),
        /Typewriter,0\.8,FFFFFF,Center/);
    await rewind();
    await evaluate('esc();act(195,230);edit("audio");act(80,342)');
    assert.match(await evaluate('text()'), /<AUDIO\*\(True,sound\.ogg\)>/);
    await rewind();
    await evaluate('esc();act(50,285);act(202,291);act(92,345)');
    assert.match(await evaluate('text()'), /"字幕".*Allerta,2,Fade/, '应选择未占用的字幕层');
    await rewind();
    await evaluate('esc();act(centre,236);act(centre,894,2);press("Delete")');
    assert.doesNotMatch(await evaluate('text()'), /"STARLIGHT",3\.2|"Simai Alpha",3\.2/);
    await rewind();
    await evaluate('esc();act(right+100,342);drag(centre+span*.08,565,span*.1,-73)');
    assert.match(await evaluate('text()'), /MOVE\*\(True,0\.18,0\.1,0\.6,False\)/);
    await rewind();
    await evaluate('esc();act(centre,236)');
    await screenshot('artifacts/web/alpha-inspector.png');
    const overlap = original.replace('"Simai Alpha",3.2,0,0.45', '"Simai Alpha",3.2,0,-0.45');
    await evaluate('studio.OpenProject(' + JSON.stringify(overlap) + ',5,1120,"",null);frame();act(scene.w-220,19);drag(centre,236,span*.1,73)');
    assert.equal(await evaluate('text()'), overlap.replace('"Simai Alpha",3.2,0,-0.45','"Simai Alpha",3.2,0.1,-0.35'),
        '重叠字幕应优先选中最上层');
    assert.equal(await evaluate('filterBackend()'), backend);
    await call('Emulation.setDeviceMetricsOverride', { width:896, height:560, deviceScaleFactor:1, mobile:true });
    await call('Emulation.setTouchEmulationEnabled', { enabled:true, maxTouchPoints:5 });
    await evaluate('studio.OpenProject(' + JSON.stringify(original) + ',5,1120,"",null);frame();act(scene.w-220,19)');
    await waitFor('canvas.clientWidth === 896 && snapshot().page === 3');
    const [start, end] = await evaluate(`(() => {
        const b = canvas.getBoundingClientRect();
        const touch = (x,y) => ({x:b.left+x*b.width/scene.w, y:b.top+y*b.height/scene.h,id:1});
        return [touch(centre,236),touch(centre+span*.12,236+730*.15)];
    })()`);
    for (const [type, touchPoints] of [['touchStart',[start]],['touchMove',[end]],['touchEnd',[]]])
        await call('Input.dispatchTouchEvent', { type, touchPoints });
    await waitFor('text() !== ' + JSON.stringify(original));
    const fields = (await evaluate('text()')).split('"STARLIGHT",3.2,')[1].split(',');
    assert.ok(Math.abs(Number(fields[0])-.12) < .005 && Math.abs(Number(fields[1])+.30) < .005, '触摸拖动字幕位置错误');
    await rewind();
    await call('Emulation.setTouchEmulationEnabled', { enabled:false });
    await call('Emulation.setDeviceMetricsOverride', { width:1440, height:900, deviceScaleFactor:1, mobile:false });
    // 同一个 1 号位在旋转、平移和镜像后都必须落回 1 轨。测试点在 A1 触摸区。
    for (const [effects, dx, dy] of [
        ['<ROTATE*(True,90,0,False)><MOVE*(True,0.1,0,0,False)>', -.92388, -.382683],
        ['<FLIP*(True,90,False)>', -.382683, -.92388],
        ['<FLIP*(True,90,True)>', -.382683, -.92388]
    ]) {
        const source = '&title=Camera\n&lv_5=13\n&inote_5=(120){4}' + effects + '5,,,,,,E';
        const x = 'centre + span * ' + (effects.includes('MOVE') ? .1 : 0) + ' + ' + dx * 245;
        const y = 565 + dy * 245;
        await evaluate('studio.OpenProject(' + JSON.stringify(source) + ',5,1120,"",null);frame();act(105,460)');
        assert.match(await evaluate('act(' + x + ',' + y + ');text()'), /,1h\[/, effects);
        await evaluate('undo();act(105,557)');
        assert.match(await evaluate('act(' + x + ',' + y + ');text()'), /,A1,/, effects);
    }
    await summaryTests(call,evaluate);
    console.log('Alpha 镜头、字幕、选层、多选、参数校验、搜索、取消、撤销重做与全曲概览通过');
}

for (const test of ['design','software','media']) {
    await withBrowser(root, '/', async browser => {
        const { call, url, evaluate, waitFor } = browser;
        if (test === 'software') {
            await call('Page.addScriptToEvaluateOnNewDocument', { source:
                'const original = HTMLCanvasElement.prototype.getContext;' +
                'HTMLCanvasElement.prototype.getContext = function(type,...args) {' +
                'return type.startsWith("webgl") ? null : original.call(this,type,...args);};' });
        }
        await call('Page.navigate', { url });
        await waitFor('document.documentElement.dataset.ready === "true"');
        await evaluate('(' + prepare.toString() + ')()');
        if (test === 'media') await mediaTests(browser);
        else await exercise(browser,test === 'software');
    });
}
