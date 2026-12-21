// 使用与桌面 AlphaFilterSmoke 相同的色块和时间点，单独检查滤镜，不受字体或皮肤采样影响。
import { withBrowser } from './browser.mjs';
import { mkdir, writeFile } from 'node:fs/promises';
import assert from 'node:assert/strict';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
const output = 'artifacts/alpha-effects';
await mkdir(output, { recursive:true });

async function renderCards() {
    const { studio, editor } = await import('./core.js');
    const { previewSurface } = await import('./canvas.js');
    const { filters, filterBackend, prepareFilters, beginFilters, endFilters } = await import('./filters.js');
    prepareFilters(studio, true);
    studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), Muted:true }));
    const width = 1280, height = 800;
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const target = canvas.getContext('2d', { alpha:false, willReadFrequently:true });
    const shots = {}, pixels = {};
    function card(name, source, time = 1250, x = .25) {
        if (source) {
            const text = '&title=Filters\n&inote_5=(120){4}' + source + '1,,,,,,E';
            const error = editor.Validate(text,5);
            if (error) throw Error(error);
            studio.OpenProject(text,5,time,'',null);
            for (const key of ['F5','Space']) {
                studio.Keyboard(key,0,true,false);
                studio.Keyboard(key,0,false,false);
            }
        }
        // 关闭状态不发滤镜指令，先给它中性参数。其他参数全部取自 WASM 当帧采样。
        const initial = new Float32Array(36);
        initial[1] = width/height;
        filters(new Uint8Array(initial.buffer),-1,false);
        previewSurface(() => studio.Frame(performance.now(),width,height,time,false));
        const g = beginFilters(target,0,0,width,height);
        function box(color,x,y,w,h) {
            g.fillStyle = color;
            g.fillRect(x*width,y*height,w*width,h*height);
        }
        box('white',x,.25,.375,.125);
        box('red',.7,.47,.12,.11);
        box('blue',.2,.62,.13,.07);
        endFilters(target,0,0,width,height,false);
        shots[name] = canvas.toDataURL().split(',')[1];
        pixels[name] = target.getImageData(0,0,width,height).data;
    }
    card('original','<GLITCH*(False)>');
    card('flip','<FLIP*(True,0,False)>');
    card('notes-only','<FLIP*(True,0,True)>');
    card('shake','<SHAKE*(True,1,18)>',500);
    card('gaussian','<GAUSSIAN*(True,7)>');
    card('glitch','<GLITCH*(True,1)>');
    card('neon','<NEON*(True,1)>');
    card('rainbow','<RAINBOW*(True,1)>');
    card('separate','<SPLIT*(True,1)>');
    card('stack','<NEON*(True,1)><BLOOM*(True,1)><SATURATION*(True,1)><INVERT*(True,1)>');
    card('tint','<INVERT*(True,1)><FLASH*(True,-1)><TINT*(True,00FF00,1)>');
    card('black','<VIGNETTE*(True,1)>');
    card('trail','<TRAIL*(True,1)>');
    card('trail-next',null,1260,.52);
    card('trail-reset',null,1250,.52);
    card('glass-zero','<SHATTER*(True,1)>',0);
    card('glass-cracked','<SHATTER*(True,0.3)>',600);
    card('glass-moving','<SHATTER*(True,1)>',630);
    card('glass-replay','<SHATTER*(True,0.3)>',600);
    const v = (name,x=360,y=250,c=0) => pixels[name][4*(width*y+x)+c];
    const checks = {
        '镜像作用层': v('original') > 250 && v('flip') < 5 && v('flip',360,550) > 250 && v('notes-only') > 250,
        '抖动偏移': v('shake',338) < 100 && v('shake',340) > 200 && v('shake',361,196) < 100 && v('shake',361,198) > 200,
        '轴向高斯': v('gaussian',317) > 43 && v('gaussian',317) < 57 && v('gaussian',317,197) < 5,
        '分带方向': v('separate',233) < 5 && v('separate',241) > 250,
        '极角着色': v('rainbow',380) !== v('rainbow',380,250,2),
        '闪光染色与光圈': v('tint') < 5 && v('tint',360,250,1) > 250 && v('black') < 5,
        '残影保留和回拖': v('trail-next') > 240 && v('trail-reset') === 0,
        '玻璃冲击光': v('glass-zero',640,400) > 28 && v('glass-zero',640,400) < 36,
        '碎裂可复现': shots['glass-cracked'] === shots['glass-replay'] && shots['glass-cracked'] !== shots['glass-moving']
    };
    return { shots, checks, backend:filterBackend() };
}

await withBrowser(root, '/', async ({ call, url, evaluate, waitFor }) => {
    await call('Page.navigate', { url });
    await waitFor('document.documentElement.dataset.ready === "true"');
    const { shots, checks, backend } = await evaluate('(' + renderCards.toString() + ')()');
    for (const [key, png] of Object.entries(shots))
        await writeFile(output + '/' + key + '.png', Buffer.from(png,'base64'));
    assert.equal(backend, 'webgl2');
    assert.deepEqual(Object.keys(checks).filter(key => !checks[key]), []);
    console.log('WebGL 滤镜通过', Object.keys(shots).length, '张对照帧');
});
