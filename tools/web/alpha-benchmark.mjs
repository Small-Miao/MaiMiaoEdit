// 可选本机压力测试。通过文件选择器导入工程包，谱面和附加媒体仅留在隔离的浏览器会话。
import assert from 'node:assert/strict';
import { mkdir, stat } from 'node:fs/promises';
import { resolve } from 'node:path';
import { withBrowser,waitWorkspace } from './browser.mjs';

const [root, path] = process.argv.slice(2);
if (!root || !path) throw Error('用法 node tools/web/alpha-benchmark.mjs 发布目录/wwwroot 本机工程包.maiz');
assert.ok((await stat(path)).isFile());
await mkdir('artifacts/web',{ recursive:true });

async function setup() {
    const { studio } = await import('./core.js');
    const { Projects, snapshot } = await import('./projects.js');
    const { scene } = await import('./canvas.js');
    const canvas = document.querySelector('#studio');
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()), Muted:true, OsuCursor:false}));
    const input = document.createElement('input');
    window.times = {};
    input.type = 'file';
    input.hidden = true;
    input.id = 'local-test';
    document.body.append(input);
    const load = Projects.prototype.load;
    Projects.prototype.load = async function(record,...args) {
        const started = performance.now();
        const prepare = this.audio.prepare.bind(this.audio);
        this.audio.prepare = async (...media) => {
            const result = await prepare(...media);
            window.times.decode = performance.now()-started;
            return result;
        };
        const result = await load.call(this,{...record,position:75000},...args);
        this.audio.prepare = prepare;
        window.loaded = {ms:Math.round(performance.now()-started), assets:this.media.alpha?.length || 0,
            failed:this.audio.alpha.assets.failed?.size || 0, decodeMs:Math.round(window.times.decode), bytes:record.text.length};
        window.expected = record.text;
        return result;
    };
    const frame = () => studio.Frame(performance.now(),canvas.clientWidth,canvas.clientHeight,75000,false);
    const key = (k,f=0) => { studio.Keyboard(k,f,true,false); studio.Keyboard(k,f,false,false); frame(); };
    const test = () => {
        const result = [];
        for (let i=0;i<30;i++) {
            const start = performance.now();
            frame();
            result.push(performance.now()-start);
        }
        result.sort((a,b)=>a-b);
        return { medianMs:+result[15].toFixed(2),p95Ms:+result[28].toFixed(2) };
    };
    Object.assign(window,{ studio,snapshot,frame,key,scene,test });
}

await withBrowser(root,'/',async ({call,url,evaluate,waitFor,screenshot}) => {
    await call('Page.navigate',{url});
    await waitFor('document.documentElement.dataset.ready === "true"');
    await evaluate('('+setup.toString()+')()');
    const {root:doc} = await call('DOM.getDocument');
    const {nodeId} = await call('DOM.querySelector',{nodeId:doc.nodeId,selector:'#local-test'});
    await call('DOM.setFileInputFiles',{nodeId,files:[resolve(path)]});
    const start = Date.now();
    await evaluate(`const dataTransfer = new DataTransfer();
        dataTransfer.items.add(document.querySelector('#local-test').files[0]);
        window.dispatchEvent(new DragEvent('drop',{dataTransfer}));`);
    await waitFor('Array.from(document.querySelectorAll("button")).some(b=>b.textContent==="包含素材")');
    await evaluate('Array.from(document.querySelectorAll("button")).find(b=>b.textContent==="包含素材").click()');
    await waitFor('!!window.loaded');
    const stats = await evaluate('window.loaded');
    console.log('本机导入',Date.now()-start,'ms',stats);
    assert.equal(stats.failed,0);
    await evaluate('frame()');
    await screenshot('artifacts/web/large-layers.png');
    console.log('编排帧',await evaluate('test()'));
    await evaluate('key("F3")');
    await waitFor('snapshot().page===3');
    await screenshot('artifacts/web/large-design.png');
    console.log('演出帧',await evaluate('test()'));
    await evaluate('key("F6")');
    await waitFor('document.querySelector(".project-code textarea")');
    const sourceSize = await evaluate('document.querySelector(".project-code textarea").value.length');
    assert.ok(sourceSize>0);
    await screenshot('artifacts/web/large-source.png');
    const compiled = Date.now();
    await evaluate('document.querySelectorAll(".source-tabs button")[1].click()');
    await waitFor('document.querySelector(".project-code textarea").readOnly');
    const head = await evaluate('document.querySelector(".project-code header").innerText');
    console.log('标准预览',Date.now()-compiled,'ms',sourceSize,head.replaceAll('\n',' '));
    assert.match(head,/等价校验通过/);
    await screenshot('artifacts/web/large-compiled.png');
    const same = await evaluate('snapshot(true).text === window.expected');
    assert.ok(same,'工程重开后标准文本应逐字一致');
    console.log('工程包回读、编排、演出、双视图和回编译一致性通过');
    await evaluate('document.querySelectorAll(".source-tabs button")[0].click()');
    await waitFor('document.querySelector(".project-code textarea")?.readOnly === false');
    await evaluate(`(() => {
        const box = document.querySelector(".project-code textarea");
        window.burst = {box, before:box.value, samples:[]};
        box.focus();
        box.setSelectionRange(box.value.length,box.value.length);
        let now;
        box.addEventListener('beforeinput',()=>{ now=performance.now(); });
        box.addEventListener('input',()=>burst.samples.push(+(performance.now()-now).toFixed(2)));
    })()`);
    // 用浏览器原生输入，避免 setRangeText 反复重建整份大谱。
    for (const text of ["\n|| ","收","尾","测","试"]) await call('Input.insertText',{text});
    const typing = await evaluate(`(() => {
        const {box,before,samples} = burst;
        const press = code => box.dispatchEvent(new KeyboardEvent("keydown",
            { code, ctrlKey:code==="KeyZ", bubbles:true, cancelable:true }));
        const start = performance.now();
        press("F8");
        const syncMs = Math.round(performance.now()-start);
        const out = snapshot(true);
        const saved = JSON.parse(out.companion).difficulties[out.level].source.endsWith("|| 收尾测试");
        press("KeyZ");
        const restored = box.value === before && snapshot(true).text === window.expected;
        return {samples,syncMs,saved,restored};
    })()`);
    console.log('连续输入与即时提交',typing);
    assert.ok(typing.samples.length>=5,'必须触发实际输入事件');
    assert.ok(typing.saved,'最后一笔必须在检查与导出前提交');
    assert.ok(typing.restored,'大谱连续输入一次撤销应恢复原谱');
    if (await evaluate('burst.before.includes("@sprite ")')) {
        await evaluate('key("F2")');
        await waitWorkspace(waitFor,1);
        await evaluate(`(() => {
            const click=(x,y)=>{for(const kind of ["down","up"]) studio.Pointer(kind,x,y,0,0,0);frame()};
            click(165,791);
            key("Down");key("Down");key("Enter");
            key("Down");key("Enter");
        })()`);
        await screenshot('artifacts/web/large-sprites.png');
        const drag = await evaluate(`(() => {
            const start=scene.w-328, durations=[];
            const source=()=>{const s=snapshot(); return JSON.parse(s.companion).difficulties[s.level].source};
            const before=source();
            if (before.replaceAll('\\r\\n','\\n')!==burst.before) throw new Error("进入编排前源码已变化");
            const move=(kind,dx)=>{studio.Pointer(kind,start+dx,805,0,0,0);frame()};
            move('down',0);
            for (let x=1;x<=30;x++) {
                const now=performance.now();
                move('move',x*3);
                durations.push(performance.now()-now);
            }
            const unchanged=!studio.HasChanges() && source()===before;
            const commit=performance.now();
            move('up',90);
            const commitMs=Math.round(performance.now()-commit);
            const after=source(), changed=after!==before && after.includes('@sprite ');
            key("Z",1);
            const restored=source()===before;
            durations.sort((a,b)=>a-b);
            return {medianMs:+durations[15].toFixed(2),p95Ms:+durations[28].toFixed(2),commitMs,unchanged,changed,restored};
        })()`);
        console.log('同图选区横拖',drag);
        assert.ok(drag.unchanged && drag.changed && drag.restored,'同图拖动应在释放时一次写入，且能一次撤销');
    }
},undefined,{timeout:180000});
