// 在相同音频、逻辑坐标和指定时间下核对真实 WASM 编辑器与 Canvas 输出。
import { withBrowser } from './browser.mjs';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';

async function setupTiming() {
    const { studio } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    const { Playback } = await import('./audio.js');
    const canvas = document.querySelector('#studio'), ctx = canvas.getContext('2d');
    const rows = [], ticks = [], rates = [], angles = [];
    const drawImage = ctx.drawImage.bind(ctx), rotate = ctx.rotate.bind(ctx);
    ctx.drawImage = (image, ...a) => {
        if (image.width === 688 && image.height === 45 && a[2] === 344)
            rows.push([image, a[1], ctx.globalAlpha]);
        drawImage(image, ...a);
    };
    ctx.rotate = angle => { angles.push(angle); rotate(angle); };
    const update = Playback.prototype.update;
    Playback.prototype.update = function(...args) {
        if (args[2]) rates.push(args[2]);
        return update.apply(this,args);
    };
    Playback.prototype.sound = name => { ticks.push(name); };
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()), Muted:true, OsuCursor:false,
        Shortcuts:{LoopStart:'Ctrl+Number1',LoopEnd:'Ctrl+Number2',LoopClear:'Ctrl+Number3'}}));
    const frame = (ms = 0, playing = false) => {
        rows.length = angles.length = 0;
        studio.Frame(performance.now(),canvas.clientWidth,canvas.clientHeight,ms,playing);
    };
    const pointer = (kind,x,y) => studio.Pointer(kind,x,y,0,0,0);
    const click = (x,y) => { pointer('down',x,y); pointer('up',x,y); };
    const key = (name,flags = 0) => {
        studio.Keyboard(name,flags,true,false);
        studio.Keyboard(name,flags,false,false);
    };
    const rgb = (x,y) => Array.from(ctx.getImageData(x*canvas.width/scene.w,y*canvas.height/scene.h,1,1).data).slice(0,3);
    const w = scene.w, h = scene.h, top = (h-820)/2;
    Object.assign(window,{studio,scene,frame,pointer,click,key,snapshot,rows,ticks,rates,angles,w,h,topY:top,rgb,
        leftX:w-367, waveY:top+188, original:snapshot().text});
    frame();
}
const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});
await withBrowser(dir,'/',async ({call,evaluate,waitFor,url,screenshot,errors})=>{
    await call('Emulation.setDeviceMetricsOverride',{width:1280,height:800,deviceScaleFactor:1,mobile:false});
    await call('Page.addScriptToEvaluateOnNewDocument',{source:`
        const nativeFrame = requestAnimationFrame;
        window.requestAnimationFrame = task => nativeFrame(t => { if (!window.manual) task(t); });
    `});
    await call('Page.navigate',{url});
    await waitFor('document.documentElement.dataset.ready === "true"');
    for (const type of ['mousePressed','mouseReleased'])
        await call('Input.dispatchMouseEvent',{type,x:668,y:613,button:'left',clickCount:1});
    await waitFor("import('./canvas.js').then(({scene})=>scene.duration===12000 && !!scene.track)");
    await delay(350);
    await evaluate('window.manual=true; ('+setupTiming.toString()+')()');
    const run = code => evaluate('(()=>{'+code+'})()');
    const shot = name => screenshot('artifacts/web/timing-'+name+'.png');
    const check = async (expression, description) => assert.ok(await evaluate(expression),description);
    await run("click(w-265,h-14);frame();key('F4');frame();click(w-265,h-14);frame();");
    await shot('start');
    await check('snapshot().page===2 && rates.length===2 && rates[0]===.25 && rates[1]===1','Timing 固定原速');
    await check('rgb(leftX+172,waveY+15).every(v=>v>240)','波形白色中线');
    await check('rows.length===4 && rows[0][1]===waveY+90','零时刻前四拍留空');
    await delay(260);
    await run('frame(1120);');
    await shot('desktop-time');
    await run('frame(1799);window.atBeat=rows[4][0];frame(1999);');
    await check('rows.length===8 && rows[4][0]===atBeat','跨过半拍前后沿用同一组八行波形');
    await run('frame(2001);');
    await check('rows[3][0]===atBeat','按整拍边界推进');
    await run("pointer('move',leftX+90,waveY+35);frame(2001);window.hovered=rows[4][0];click(leftX+90,waveY+35);pointer('move',50,50);frame(0);");
    await delay(115);
    await run('frame(0);');
    await shot('locked');
    await check('rows[4][0]===hovered && rgb(leftX+6,waveY+1)[0]>210','横移浏览与点击锁定');
    await run("click(leftX+25,waveY+5);pointer('move',10,10);frame(0);click(310,topY+144);frame(0);");
    await shot('events');
    await check('rows.length===4 && rgb(leftX+172,waveY+15).every(v=>v>240)','谱面事件页保留对拍工具');
    await run("click(180,topY+144);frame(4800);");
    await check('rows.length===8 && rows[3][2]<.3 && rows[4][2]===1','变速边界前的拍降低亮度');
    await run('frame(5200,true);frame(5210,true);');
    await check('ticks.length===0','半拍处开始播放不会多响');
    await run('frame(5470,true);frame(5475,true);');
    await check("ticks.join()==='clock' && angles.some(a=>Math.abs(a)>.01)",'实际播放点驱动节拍和摆锤');
    await run("studio.Keyboard('ControlLeft',1,true,false);frame(5640,true);studio.Keyboard('ControlLeft',0,false,false);frame(5645,true);");
    await check('ticks.length===2','Ctrl 加密节拍，松键不触发重复音效');
    await shot('swing');
    await run("frame(0);key('Number1',1);frame(1200);key('Number2',1);click(w-410,topY+535);");
    await check("snapshot().message.includes('4 秒') && snapshot().text===original",'短区间不分析、不改谱');
    await run("key('Number3',1);frame(4800);key('Number1',1);frame(11000);key('Number2',1);frame(0);click(w-410,topY+535);");
    await delay(150);
    await run('frame(0);');
    await delay(360);
    await run('frame(0);');
    await shot('bpm');
    await check('snapshot().text===original','应用前保持原文');
    await run("key('Escape');frame(0);click(w-410,topY+535);");
    await delay(150);
    await run('frame(0);click(w/2-200,h/2+28);frame(0);key("Enter");frame(0);');
    await check("snapshot().text===original && snapshot().message.includes('控制点与下一段冲突')",
        '半速导致音符跨越下一变速点时拒绝修改');
    await run("click(w-410,topY+535);");
    await delay(150);
    await run('frame(0);click(w/2+200,h/2+28);frame(0);click(w/2,h/2+28);frame(0);key("Enter");frame(0);');
    await check("snapshot().text.match(/[(]180[)]/g)?.length===2",'循环区间识别为 180，估算值应用到第一个控制点');
    await run("key('Z',1);key('Number3',1);frame(0);");
    await check('snapshot().text===original','BPM 操作可撤销');
    await evaluate(`(async()=>{
        for(let i=0;i<8;i++) {
            if (i%2) key('T');
            else click(w-250,topY+536);
            frame(0);
            if(i<7) await new Promise(r=>setTimeout(r,250));
        }
    })()`);
    await shot('tap');
    await check("snapshot().text!==original && Math.abs(Number(snapshot().text.split('(')[1].split(')')[0])-240)<40",
        '鼠标与 T 键共用八次打拍，忽略最初四次');
    await run("key('Z',1); frame(0);");
    await delay(1100);
    await run("key('T');frame(0);");
    await check("snapshot().text===original","释放一秒后重置打拍");
    assert.deepEqual(errors,[]);
    console.log('Timing 对拍、锁定、变速、调速限制、节拍器、循环 BPM 与打拍通过');
});
