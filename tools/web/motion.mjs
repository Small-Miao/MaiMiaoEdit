// 固定界面时钟检查实际 WASM 绘制，谱面时钟始终暂停，避免过渡快慢影响断言。
import assert from 'node:assert/strict';
import { withBrowser } from './browser.mjs';
import { mkdir } from 'node:fs/promises';

async function setup() {
    const { studio } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { snapshot } = await import('./projects.js');
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()), Muted:true, OsuCursor:false}));
    const canvas = document.querySelector('#studio'), ctx = canvas.getContext('2d');
    const {w,h} = scene;
    const boxes = [], roundRect = ctx.roundRect.bind(ctx);
    ctx.roundRect = (x,y,width,height,...rest) => {
        boxes.push({x,y,width,height,alpha:ctx.globalAlpha,scale:ctx.getTransform().a*w/canvas.width});
        return roundRect(x,y,width,height,...rest);
    };
    let now = performance.now() + 2000;
    const frame = step => {
        now += step;
        scene.redraw = false;
        boxes.length = 0;
        studio.Frame(now,canvas.clientWidth,canvas.clientHeight,1120,false);
    };
    const pointer = (kind,x,y) => studio.Pointer(kind,x,y,0,0,0);
    const click = (x,y) => { pointer('down',x,y); pointer('up',x,y); };
    const key = name => { studio.Keyboard(name,0,true,false); studio.Keyboard(name,0,false,false); };
    const rgb = (x,y) => Array.from(ctx.getImageData(x*canvas.width/w,y*canvas.height/h,1,1).data).slice(0,3);
    const box = width => boxes.find(b => b.width === width);
    Object.assign(window,{frame, pointer, click, key, rgb, box, studio, scene, snapshot, w, h});
    frame(0);
}

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});
await withBrowser(dir,'/motion/', async ({call,evaluate,waitFor,screenshot,url}) => {
    const motion = state => call('Emulation.setEmulatedMedia',{features:[{name:'prefers-reduced-motion',value:state}]});
    const shot = name => screenshot('artifacts/web/motion-'+name+'.png');
    await call('Emulation.setDeviceMetricsOverride',{width:1280,height:800,deviceScaleFactor:1,mobile:false});
    await motion('no-preference');
    await call('Page.addScriptToEvaluateOnNewDocument',{source:`
        const raf = requestAnimationFrame;
        window.requestAnimationFrame = fn => raf(t => { if (!window.manual) fn(t); });
    `});
    await call('Page.navigate',{url});
    await waitFor('document.querySelector("#boot span")?.textContent==="按任意键跳过"');
    assert.equal(await evaluate('document.querySelectorAll("#boot i").length'),3);
    await evaluate('document.querySelectorAll("#boot *").forEach(el=>el.getAnimations().forEach(a=>{a.pause();a.currentTime=750}))');
    await shot('opening');
    await call('Input.dispatchKeyEvent',{type:'rawKeyDown',key:'Escape',code:'Escape'});
    await call('Input.dispatchKeyEvent',{type:'keyUp',key:'Escape',code:'Escape'});
    await waitFor('document.documentElement.dataset.ready==="true"');
    await evaluate('window.manual=true; ('+setup+')()');
    function run(body) { return evaluate('(()=>{'+body+'})()'); }
    const check = async (expr,what) => assert.ok(await evaluate(expr),what);
    await run('frame(500);window.rest=rgb(220,650);pointer("move",220,650);frame(0);frame(60);');
    await check('rgb(220,650)[0] > rest[0]','起始页按钮进入悬停');
    await run('pointer("move",50,40);frame(0);frame(850);');
    await check('rgb(220,650)[0]===rest[0]','按钮离开后恢复底色');
    await run('click(810,44);frame(0)');
    await waitFor('!!document.querySelector(".prefs[open]")');
    await waitFor('document.querySelector(".prefs").getAnimations().some(a=>a.transitionProperty==="transform")');
    await evaluate('Promise.all(document.querySelector(".prefs").getAnimations().map(a=>a.finished)).then(()=>true)');
    await check('document.querySelector(".prefs .stripe").offsetHeight>0','设置选中标记');
    await shot('settings');
    await evaluate('document.querySelector(".prefs").close()');
    await waitFor('!document.querySelector(".prefs")');
    await run('click(310,650);frame(0);frame(50);');
    await check('!!document.querySelector("#inputs input") && box(650).scale!==1 && box(650).alpha<1 && scene.redraw',
        '新建弹窗与输入框进入');
    await shot('dialog');
    await run('frame(400); key("Escape"); frame(1);');
    await check('!document.querySelector("#inputs input") && scene.redraw','关闭弹窗立即释放输入');
    await run('frame(130);click(820,750);');
    await waitFor('scene.duration===12000');
    await run('frame(0);frame(600);window.original=snapshot().text;click(134,20);frame(0);frame(12)');
    await check('box(270)?.alpha>0 && box(270).alpha<1','菜单淡入');
    await run('frame(120);pointer("move",160,90);frame(0);frame(80)');
    await check('box(270).alpha===1 && box(262).alpha===1','菜单行高亮');
    await shot('menu');
    await run('key("Escape");frame(0);frame(40);');
    await check('box(270)?.alpha>0 && box(270).alpha<1','关闭菜单淡出');
    await run('frame(60); key("F4"); frame(0);window.idle=rgb(w-170,7); frame(130);');
    await check('!box(270) && snapshot().page===2 && scene.redraw && rgb(w-170,7)[0]>idle[0]','切换到 Timing 页签');
    assert.ok(await run('frame(1200); frame(200); return !scene.redraw && snapshot().text===original;'),
        '过渡停止后回到低频刷新，不修改谱面');
    // matches 先变化，媒体查询的 change 回调要到下一次渲染才派发。
    await evaluate(`matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change',
        event => { window.motionUpdated = event.matches; }, {once:true})`);
    await motion('reduce');
    await waitFor('window.motionUpdated===true');
    await run('frame(100); click(134,20);frame(0);');
    await check('box(270)?.alpha===1','减少动态效果时菜单立即显示');
    await run('key("Escape");frame(0);');
    await check('!box(270)','减少动态效果时菜单立即退出');
    console.log('启动跳过、悬停、抽屉、弹窗输入、菜单、切页、静止和减少动态效果通过');
});
