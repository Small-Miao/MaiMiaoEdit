// 仅使用内存中的测试曲包和静音视频，完整经过新建按钮、文件浏览器和本机副本。
import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { osz } from './source-fixture.mjs';
import { setTimeout as delay } from 'node:timers/promises';
import { withBrowser } from './browser.mjs';
import { movie } from './alpha-media.mjs';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});

async function setup(same, different) {
    const { studio } = await import('./core.js');
    const { scene } = await import('./canvas.js');
    const { Projects, snapshot } = await import('./projects.js');
    const { pack, unpack } = await import('./archives.js');
    const { webmAudioDelay } = await import('./webm-timing.js');
    // 500 ms 的簇时间，块相对位置 40 ms，声音轨自身延迟 6 ms。先遇到的画面块须忽略。
    const element = (id, body) => [...id, 0x80 + body.length, ...body];
    const tracks = element([0x16,0x54,0xae,0x6b],element([0xae],
        [0xd7,0x81,2, 0x83,0x81,2, 0x56,0xaa,0x83,0x5b,0x8d,0x80]));
    const cluster = element([0x1f,0x43,0xb6,0x75],[0xe7,0x82,1,244, 0xa3,0x84,0x81,0,0,0, 0xa3,0x84,0x82,0,40,0]);
    const webm = new Uint8Array([0x18,0x53,0x80,0x67,0xff,...tracks,...cluster]);
    if (webmAudioDelay(webm.buffer) !== .534 || webmAudioDelay(webm.slice(0,-1).buffer) !== 0)
        throw Error('WebM 音频块时间或截断处理有误');
    const handle = Projects.prototype.handle;
    Projects.prototype.handle = function (...args) {
        window.projects = this;
        window.audio = this.audio;
        return handle.apply(this,args);
    };
    studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()), Muted:true, OsuCursor:false}));
    function click(x,y) {
        for (const kind of ['down','up']) studio.Pointer(kind,scene.w/2+x,scene.h/2+y,0,0,0);
    }
    function key(name,ctrl=0) {
        studio.Keyboard(name,ctrl,true,false);
        studio.Keyboard(name,ctrl,false,false);
    }
    const file = (b64,name) => new File([Uint8Array.from(atob(b64),c=>c.charCodeAt(0))], name);
    const normal = file(same,'normal.osz'), choose = file(different,'multi.osz');
    const button = label => [...document.querySelectorAll('dialog[open] button')].find(b => b.textContent === label);
    const select = file => {
        window.showOpenFilePicker = async options => {
            window.accepted = Object.values(options.types[0].accept).flat();
            return [{kind:'file', name:file.name, getFile:async () => file}];
        };
        button('选择文件').click();
    };
    async function roundtrip() {
        const old = snapshot(true);
        const media = projects.media;
        const packageFile = new File([await pack({...old,media})],'check.maiz');
        const opened = await unpack(packageFile,async () => true);
        const hash = async f => String(new Uint8Array(await crypto.subtle.digest('SHA-256',await f.arrayBuffer())));
        if (old.text !== opened.text) throw Error('导出重开后谱面正文变化 ' + JSON.stringify([old.text, opened.text]));
        if (Object.keys(media).length !== Object.keys(opened.media).length)
            throw Error('导出重开后素材变化 ' + JSON.stringify([Object.keys(media), Object.keys(opened.media)]));
        for (const [slot,source] of Object.entries(media))
            if (await hash(source) !== await hash(opened.media[slot])) throw Error(slot + ' 摘要不匹配');
        return true;
    }
    const drop = file => {
        const dataTransfer = new DataTransfer();
        dataTransfer.items.add(file);
        window.dispatchEvent(new DragEvent('drop',{dataTransfer}));
    };
    Object.assign(window,{ studio,scene,snapshot,click,key,normal,choose,button,select,roundtrip,drop });
}

await withBrowser(root,'/create/',async ({ call, url, evaluate, waitFor, screenshot, reload }) => {
    await call('Page.navigate',{url});
    async function ready() {
        await waitFor('document.documentElement.dataset.ready === "true"');
        await evaluate('('+setup.toString()+')('+ JSON.stringify(osz(false)) + ',' + JSON.stringify(osz(true)) + ')');
        await waitFor('snapshot().home && scene.w>0');
        await delay(1800);
    }
    async function pick(variable, name, video=false, home=false) {
        await evaluate(home ? 'click(-424,156)' : 'key("N",1)');
        await waitFor('document.querySelectorAll("#inputs input").length===3');
        await delay(450);
        if (home) await screenshot('artifacts/web/source-new.png');
        await evaluate(video ? 'click(150,-115)' : 'click(-176,-115)');
        await waitFor('!!button("选择文件")');
        await evaluate('select('+variable+')');
        await waitFor('!!button('+JSON.stringify(name)+')');
        assert.ok(await evaluate(video ? 'accepted.includes(".mp4") && !accepted.includes(".osz")' :
            'accepted.length===1 && accepted[0]===".osz"'));
        await evaluate('button("打开").click()');
    }
    await ready();
    await pick('normal','normal.osz',false,true);
    await waitFor('window.projects && !projects.busy && audio.assets.background && audio.assets.track');
    const text = await evaluate('snapshot().text');
    assert.ok(text.includes('&first=-0.12525') && text.includes('(150)') && text.includes('@3/4') &&
        !text.includes('128,128') && text.includes('晴空航线'));
    assert.deepEqual(await evaluate('[projects.media.music.name,projects.media.background.name,!!audio.assets.wave]'),
        ['track.wav','bg.png',true]);
    assert.ok(await evaluate('roundtrip()'));
    await evaluate('key("F4")');
    await delay(550);
    await screenshot('artifacts/web/source-timing.png');
    await evaluate('window.initial=projects.id;drop(choose)');
    await waitFor('document.querySelectorAll(".source-project[open] section button").length===2');
    await delay(300);
    await screenshot('artifacts/web/source-choice.png');
    await evaluate('button("取消").click()');
    await waitFor('!projects.busy');
    assert.ok(await evaluate('projects.id===initial'));
    // 模拟选择期间尚未提交的文本输入，不能让异步加载结果覆盖输入。
    await evaluate('window.pendingSource=projects.open([{name:choose.name,file:choose}],"osz").then(()=>"成功",e=>e.message);void 0');
    await waitFor('document.querySelectorAll(".source-project[open] section button").length===2');
    await evaluate('projects.raw="尚未应用";document.querySelector(".source-project[open] section button").click()');
    assert.ok(await evaluate('pendingSource.then(e=>e.includes("当前项目已经改变") && projects.id===initial && projects.raw==="尚未应用")'));
    await evaluate('projects.raw=null; drop(choose)');
    await waitFor('document.querySelectorAll(".source-project[open] section button").length===2');
    await evaluate('document.querySelectorAll(".source-project[open] section button")[1].click()');
    await waitFor('!projects.busy && projects.id!==initial');
    assert.ok(await evaluate('snapshot().text.includes("&first=0.06")'));
    await evaluate('('+movie.toString()+')(true).then(f=>{window.film=f})');
    // 明确覆盖元数据事件先到，下一次读取才能拿到画面尺寸的浏览器。
    await evaluate(`{
        const proto = HTMLVideoElement.prototype;
        const original = Object.getOwnPropertyDescriptor(proto,"videoWidth");
        // 只注入一次，不把浏览器原型对象序列化到测试进程。
        void Object.defineProperty(proto,"videoWidth",{ configurable:true, get() {
            Object.defineProperty(proto,"videoWidth",original);
            window.sawPendingWidth = true;
            return 0;
        } });
    }`);
    await pick('film','cut.mp4',true);
    await waitFor('!projects.busy && audio.assets.video?.readyState>=2');
    assert.ok(await evaluate('sawPendingWidth && projects.media.music.name==="track.wav" && projects.media.video.name==="pv.mp4" && audio.assets.video.muted && !audio.running && audio.duration>1500 && !projects.media.background'));
    assert.ok(await evaluate('roundtrip()'));
    await delay(400);
    await screenshot('artifacts/web/source-video.png');
    const id = await evaluate('projects.id');
    await evaluate('drop(new File([film],"wrong.avi"))');
    await waitFor('!projects.busy && snapshot().message.includes("扩展名不符")');
    assert.equal(await evaluate('projects.id'),id,'容器不符时保留当前项目');
    await evaluate('('+movie.toString()+')().then(f=>drop(f))');
    await waitFor('!projects.busy && snapshot().message.includes("没有音轨")');
    assert.equal(await evaluate('projects.id'),id,'没有音频时保留当前项目');
    await reload();
    await ready();
    await evaluate('click(-80,-170)');
    await waitFor('window.projects && !projects.busy && audio.assets.video?.readyState>=2');
    assert.equal(await evaluate('projects.id'),id,'重新打开最近项目');
    assert.ok(await evaluate('audio.duration>1500 && audio.assets.video.muted && roundtrip()'));
    console.log('Web 新建项目通过，同源、选难度、取消、视频音轨、错误保护、最近项目和曲包回读');
});
