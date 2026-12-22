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
    const timingTab = w - 308 - 4.5 * Math.min(109, Math.floor((w - 1072) / 6));
    const boxes = [], roundRect = ctx.roundRect.bind(ctx);
    ctx.roundRect = (x,y,width,height,...rest) => {
        boxes.push({x,y,width,height,alpha:ctx.globalAlpha,scale:ctx.getTransform().a*w/canvas.width});
        return roundRect(x,y,width,height,...rest);
    };
    const ticks = [], fill = ctx.fillRect.bind(ctx);
    ctx.fillRect = (x,y,width,height) => {
        if (x > 28 && width < 2 && y < 100 && height > 80)
            ticks.push({colour:ctx.fillStyle, y, end:y+height});
        fill(x,y,width,height);
    };
    let now = performance.now() + 2000;
    const frame = step => {
        now += step;
        scene.redraw = false;
        boxes.length = ticks.length = 0;
        studio.Frame(now,canvas.clientWidth,canvas.clientHeight,1120,false);
    };
    const pointer = (kind,x,y) => studio.Pointer(kind,x,y,0,0,0);
    const click = (x,y) => { pointer('down',x,y); pointer('up',x,y); };
    const key = name => { studio.Keyboard(name,0,true,false); studio.Keyboard(name,0,false,false); };
    const rgb = (x,y) => Array.from(ctx.getImageData(x*canvas.width/w,y*canvas.height/h,1,1).data).slice(0,3);
    const box = width => boxes.find(b => b.width === width);
    Object.assign(window,{frame, pointer, click, key, rgb, box, ticks, studio, scene, snapshot, w, h, timingTab});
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
    await run('frame(0);frame(600);window.original=snapshot().text;');
    for (const colour of ['#66ccff', '#ed1121', '#ffffff']) {
        const marks = await evaluate(`ticks.filter(t=>t.colour==='${colour}')`);
        assert.ok(marks.some(t=>t.y===56) && marks.every(t=>(t.y===56 || colour==='#ffffff' && t.y===44) && t.end===200),
            colour + ' 细分线应占满八条轨道，只有小节首拍可延伸至标尺');
    }
    const flatBar = '[30,134,190,249,309,365,420].every(x=>rgb(x,4).join() === "69,84,79")';
    await check(flatBar, '标志、快捷菜单和曲名共用顶栏底色');
    await run('pointer("move",134,20);frame(0);frame(110);');
    const fileActive = 'rgb(134,4).join() === "92,112,105" && rgb(190,4).join() === "69,84,79"';
    await check(fileActive, '悬停只提亮文件菜单');
    await shot('menu-hover');
    await run('click(134,20);frame(0);frame(12)');
    await check('box(270)?.alpha>0 && box(270).alpha<1','菜单淡入');
    await run('frame(120);pointer("move",160,90);frame(0);frame(80)');
    await check('box(270).alpha===1 && box(262).alpha===1','菜单行高亮');
    await check(fileActive, '移入子菜单后保留文件入口的展开状态');
    await shot('menu');
    await run('key("Escape");frame(0);frame(40);');
    await check('box(270)?.alpha>0 && box(270).alpha<1','关闭菜单淡出');
    await run('frame(60); key("F4"); frame(0);window.idle=rgb(timingTab,7); frame(130);');
    await check(flatBar, '收起菜单恢复统一底色');
    await check('!box(270) && snapshot().page===2 && scene.redraw && rgb(timingTab,7)[1]>idle[1]','切换到 Timing 页签');
    assert.ok(await run('frame(1200); frame(200); return !scene.redraw && snapshot().text===original;'),
        '过渡停止后回到低频刷新，不修改谱面');
    await run('key("F5");frame(0);');
    await check('snapshot().full && !box(786)', '进入全屏后无多余控件');
    await run('pointer("move", w/2, h-66);frame(70);');
    await check('box(786)?.alpha>0 && box(786).alpha<.8', '移动唤醒控制条并淡入');
    await run('frame(160);pointer("down",w/2,h-66);frame(2400);');
    await check('box(786)?.alpha>.9', '按住进度条时不隐藏');
    await run('pointer("up",w/2,h-66);frame(2100);');
    await check('box(786)?.alpha>0 && box(786).alpha<.8', '松开进度条两秒后淡出');
    await run('frame(220);');
    await check('!box(786) && snapshot().full', '淡出后仍保留演示');
    await run('key("Escape");frame(0);');
    // matches 先变化，媒体查询的 change 回调要到下一次渲染才派发。
    await evaluate(`matchMedia('(prefers-reduced-motion: reduce)').addEventListener('change',
        event => { window.motionUpdated = event.matches; }, {once:true})`);
    await motion('reduce');
    await waitFor('window.motionUpdated===true');
    await run('frame(100); click(134,20);frame(0);');
    await check('box(270)?.alpha===1','减少动态效果时菜单立即显示');
    await run('key("Escape");frame(0);');
    await check('!box(270)','减少动态效果时菜单立即退出');
    await run('key("F5");frame(0);pointer("move", w/2, h-66);frame(0);');
    await check('box(786)?.alpha>.9', '减少动态效果时控制条立即显示');
    await run('frame(2001);');
    await check('!box(786) && snapshot().full', '减少动态效果时按时隐藏控制条');
    await run('key("Escape");frame(0);');
    console.log('启动跳过、悬停、抽屉、弹窗输入、菜单、切页、静止和减少动态效果通过');
});
