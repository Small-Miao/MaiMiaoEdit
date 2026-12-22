// 使用临时浏览器的 IndexedDB，比对旧版示例、用户副本、可见行与原生恢复草稿。
import { withBrowser, openExample, waitWorkspace } from './browser.mjs';
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';

async function inspectHome() {
    const { studio, editor } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    const { read, write, records } = await import('./local.js');
    const canvas = document.querySelector('#studio'), ctx = canvas.getContext('2d');
    // 文本可能被字体图集缓存。直接读取提交给画布的行和滑块，独立于字体后备路径。
    const fill = ctx.fillRect.bind(ctx), round = ctx.roundRect.bind(ctx);
    let rows, thumb, drop;
    ctx.fillRect = (x,y,w,h) => {
        if (w === 6 && h > 24) thumb = { y:y - (scene.h/2-296) - 92, height:h };
        fill(x,y,w,h);
    };
    ctx.roundRect = (x,y,w,h,...args) => {
        if (w === 732 && h === 86) rows++;
        if (w === 732 && h === 470) drop = true;
        return round(x,y,w,h,...args);
    };
    const draw = () => {
        rows = 0; drop = false; thumb = null;
        studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, 1120, false);
        return { rows, thumb, drop };
    };
    const point = (kind,x,y,delta=0) => studio.Pointer(kind,scene.w/2-152+x,scene.h/2-296+y,0,0,delta);
    const click = (x,y) => { point('down',x,y); point('up',x,y); draw(); };
    const key = name => { studio.Keyboard(name,0,true,false); studio.Keyboard(name,0,false,false); draw(); };
    Object.assign(window,{ studio, editor, read, write, records, snapshot, draw, point, click, key, scene });
}

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});
await withBrowser(root,'/home/',async ({call,evaluate,waitFor,screenshot,url,reload}) => {
    await call('Page.navigate',{url});
    const ready = async () => {
        await waitFor('document.documentElement.dataset.ready === "true"');
        await evaluate('('+inspectHome+')()');
        await waitFor("snapshot().home && (draw().drop || draw().rows > 0)");
    };
    await ready();
    assert.ok(await evaluate("draw().drop && draw().rows===0"), '空历史只保留打开区');
    await openExample(evaluate);
    await waitFor("import('./canvas.js').then(({scene})=>scene.duration===12000)");
    assert.equal(await evaluate('records().then(r=>r.length)'),0,'内置示例不自动写入历史');
    await evaluate('key("F6")');
    await waitWorkspace(waitFor,5);
    await evaluate(`(() => {
        const t = document.querySelector('.simai-pane textarea');
        t.value = '(150){4}1,2,3,4,E';
        t.dispatchEvent(new InputEvent('input',{bubbles:true}));
    })()`);
    await waitFor("read('drafts').then(rows=>rows.length===1)");
    assert.ok(await evaluate("read('media').then(files=>files.length===0)"), '示例草稿不重复保存内置音轨');
    async function restore(duration) {
        await reload();
        await ready();
        await evaluate('click(scene.w/2+22,scene.h/2+264)');
        await waitFor('!!document.querySelector("dialog.recovery section button")');
        await evaluate('document.querySelector("dialog.recovery section button").click()');
        await waitFor("!snapshot().home && scene.duration==="+duration+" && snapshot().text.includes('(150){4}1,2,3,4,E')");
    }
    await restore(12000);
    assert.equal(await evaluate('records().then(r=>r.length)'),0,'恢复草稿可带回音轨且不创建历史记录');
    // 已有替换音乐时，优先读用户文件。测试用内置 PCM 的双倍采样率构造 6 秒音轨。
    await evaluate(`(async ()=>{
        const [draft] = await read('drafts');
        const bytes = new Uint8Array(editor.ExampleAudio()), wav = new DataView(bytes.buffer);
        for(const p of [24,28]) wav.setUint32(p,wav.getUint32(p,true)*2,true);
        await write([['media',draft.id,{music:new File([bytes],'replacement.wav',{type:'audio/wav'})}]]);
    })()`);
    await restore(6000);
    await evaluate(`(async ()=>{
        const seed = {text:editor.Example(),folder:'内置示例',title:'旧版自动示例',level:5,artist:'MaiEditor',opened:5000};
        const entries = [{...seed,id:'old'}, {...seed,id:'saved',title:'练习 1',stamp:null,opened:1000},
            ...Array.from({length:7},(_,i)=>({...seed,id:'case'+i,title:'练习 '+(i+2),opened:999-i,
                text:seed.text.replace('Starlight','练习 '+(i+2))}))];
        await write(entries.map(r=>['projects',r.id,r]));
    })()`);
    await reload();
    await ready();
    await waitFor('draw().rows===5');
    assert.equal(await evaluate("draw().thumb?.height"), 470*5/8,
        '隐藏旧版自动示例，保留用户保存记录');
    await evaluate("point('wheel',260,250,1)");
    assert.equal(await evaluate('draw().thumb.y'),470/8);
    await evaluate("key('PageUp');point('down',771,120);point('move',736,585);point('up',736,585);draw()");
    assert.equal(await evaluate('draw().thumb.y'), 470*3/8, '拖出轨道后仍能到底');
    await screenshot('artifacts/web/home-recent.png');
    await evaluate('click(724,135)');
    await waitFor("Math.abs(draw().thumb?.y-470*2/7)<.01");
    assert.ok(await evaluate("read('projects','case2').then(r=>r.hidden && !!r.text)"),'移除记录只隐藏条目');
    await evaluate('click(207,135)');
    await waitFor("!snapshot().home && snapshot().title==='练习 3'");
    console.log('起始页空态、示例恢复、旧版记录、滚轮、拖动、移除及重开通过');
});
