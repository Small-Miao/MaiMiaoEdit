// 可选的外部曲包只在本机临时浏览器中打开，不复制到站点或测试产物中。
import { withBrowser } from './browser.mjs';
import { mkdir, readFile, writeFile, readdir } from 'node:fs/promises';
import { resolve, dirname, join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';

const [dir='MaiEditor.Web/bin/Release/net10.0/publish/wwwroot', label='noise', path, points, mode] = process.argv.slice(2);
if (!/^[\w-]+$/.test(label)) throw Error('无效的截图目录名');
const folder = resolve('artifacts',label);
await mkdir(folder,{recursive:true});
const file = path && path !== '-' ? resolve(path) : null;
const text = file ? (await readFile(file,'utf8')).replace(/^\ufeff/,'') :
    '&title=Noise\n&inote_5=(120){4},,XC[4:4]/XE1[4:2],XB1[4:1],,,,,,,,E\n';
const times = points && points !== '-' ? points.split(',').map(Number) : [780,1220,1550,1780,2900,3000];
const live = mode === 'media';
async function prepare() {
    const { studio, editor } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()),Muted:true,OsuCursor:false}));
    const key = code => { studio.Keyboard(code,0,true,false); studio.Keyboard(code,0,false,false); };
    const canvas = document.querySelector('#studio');
    const frame = ms => studio.Frame(performance.now(),canvas.clientWidth,canvas.clientHeight,ms,false);
    Object.assign(window,{studio,editor,snapshot,key,canvas,frame,scene});
}
async function measure([at,live,preview]) {
    const sleep = ms => new Promise(resolve => setTimeout(resolve,ms));
    const raf = () => new Promise(resolve => requestAnimationFrame(resolve));
    const frames = [];
    if (live) {
        studio.OpenProject(snapshot().text,5,Math.max(0,at-250),'',null);
        studio.Media('track.mp3',scene.duration,'bg.jpg','pv.mp4','video');
        await sleep(230);
        key(preview ? 'F5' : 'Space');
        await sleep(250);
        const started = performance.now();
        await raf();
        let previous = performance.now();
        while (performance.now()-started<4000) {
            await raf();
            const now = performance.now();
            frames.push(now-previous);
            previous = now;
        }
        key('Space');
        if (preview) key('Escape');
    } else {
        for (let i=-12;i<104;i++) {
            const now = performance.now();
            frame(at + i * 16.667);
            if (i>=0) frames.push(performance.now()-now);
        }
    }
    const fps = 1000*frames.length/frames.reduce((a,b)=>a+b,0);
    frames.sort((a,b)=>a-b);
    const pct = p => +frames[Math.min(frames.length-1,Math.floor(frames.length*p))].toFixed(2);
    return {at, frames:frames.length, ...(live ? {fps:+fps.toFixed(1),end:snapshot().position} : {}),
        median:pct(.5),p95:pct(.95),max:pct(1)};
}
await withBrowser(dir,'/',async ({call,evaluate,url,waitFor}) => {
    await call('Emulation.setDeviceMetricsOverride',{ width:1280,height:800,deviceScaleFactor:1,mobile:false });
    if (mode === 'software') {
        await call('Page.addScriptToEvaluateOnNewDocument',{source:
            "const get = HTMLCanvasElement.prototype.getContext; HTMLCanvasElement.prototype.getContext = function(type,...args) { return type === 'webgl2' ? null : get.call(this,type,...args); }"});
    }
    await call('Page.navigate',{url});
    await waitFor('document.documentElement.dataset.ready === "true"');
    await evaluate('('+prepare+')()');
    if (live) {
        if (!file) throw Error('请提供含音轨的本机谱面');
        await evaluate("document.body.appendChild(Object.assign(document.createElement('input'),{id:'fixture',type:'file',multiple:true,hidden:true})) && true");
        const files = (await readdir(dirname(file))).filter(n => /^(ma[ij]data\.txt|track\.(wav|mp3|ogg|flac)|pv\.(mp4|webm)|bg\.(jpg|png))$/i.test(n));
        const {root} = await call('DOM.getDocument');
        const {nodeId} = await call('DOM.querySelector',{nodeId:root.nodeId,selector:'#fixture'});
        await call('DOM.setFileInputFiles',{nodeId,files:files.map(name => join(dirname(file),name))});
        await evaluate("(() => { const dataTransfer = new DataTransfer(); for(const f of document.querySelector('#fixture').files) dataTransfer.items.add(f); window.dispatchEvent(new DragEvent('drop',{dataTransfer})); })()");
        await waitFor('snapshot().hasProject && scene.duration > 6000');
    } else {
        await evaluate('studio.OpenProject(' + JSON.stringify(text) + ',5,0,"",null)');
    }
    await delay(290);
    const report = await evaluate('({webgl2:!!document.createElement("canvas").getContext("webgl2"),audio:!!scene.wave,video:scene.media instanceof HTMLVideoElement,error:editor.Validate(snapshot().text,5).slice(0,240)})');
    report.backend = await evaluate('typeof studio.NoiseShaders === "function" ? import("./noise.js").then(m => m.noiseBackend()) : "unavailable"');
    console.log(label, report);
    if (!file) assert.equal(report.backend, report.webgl2 ? 'webgl2' : 'canvas2d');
    const measurements = [];
    if (!live) {
        await evaluate('frame(0); key("F5");key("Space");frame(0)');
        assert.ok(await evaluate('snapshot().full'));
        for (const ms of times) {
            if (!Number.isSafeInteger(ms) || ms<0) throw Error('无效的帧时间');
            await evaluate('frame('+ms+')');
            await delay(240);
            const image = await evaluate('frame('+ms+');canvas.toDataURL()');
            await writeFile(join(folder,ms+'.png'),Buffer.from(image.split(',')[1],'base64'));
        }
        if (mode !== 'bench' && mode !== 'profile') return;
        await evaluate('key("Escape")');
    }
    for (const view of ['Compose','F5']) {
        if (view === 'F5' && !live) await evaluate('key("F5");key("Space")');
        if (mode === 'profile') {
            await call('Profiler.enable');
            await call('Profiler.start');
        }
        for (const t of times) {
            const m = await evaluate('('+measure+')('+JSON.stringify([t,live,view==='F5'])+')');
            measurements.push({view,...m});
            console.log(view,JSON.stringify(m));
        }
        if (mode === 'profile') {
            const {profile} = await call('Profiler.stop');
            await writeFile(join(folder,view+'.cpuprofile'),JSON.stringify(profile));
            const hits = {};
            for (const n of profile.nodes) {
                const name = n.callFrame.functionName;
                hits[name] = (hits[name] || 0) + n.hitCount;
            }
            console.log(Object.entries(hits).sort((a,b) => b[1]-a[1]).slice(0,14));
            await call('Profiler.disable');
        }
    }
    await writeFile(join(folder,'measurements.json'),JSON.stringify({report,measurements},null,2));
});
