import { mkdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';
import { withBrowser, openExample, waitWorkspace } from './browser.mjs';
import { sdk, toyEntry } from './entry.mjs';
import { movie } from './alpha-media.mjs';
import { osz } from './source-fixture.mjs';

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
const index = await readFile(join(dir,'index.html'),'utf8');
const production = process.argv[2] ? index : toyEntry(index);
assert.ok(production.includes('<script data-mai-toy src="' + sdk + '"></script>'));
const testEntry = production.replace(' src="' + sdk + '"','');
assert.ok(!testEntry.includes(sdk));
await mkdir('artifacts/web',{recursive:true});

function fixture(seed,app) {
    const data = window.data = {...seed};
    const mock = window.mock = {profiles:0, denied:true, modes:[], qr:[], shares:[], pictures:[], supported:[], unexpected:[]};
    const onApp = ['share','sharePicture','onContainerChange','getContainerState','setContainerMode','onPageClose','closeBrowser'];
    const state = { deviceType:'phone',orientation:'portrait',immersive:false,viewport:{width:1280,height:800},safeArea:{} };
    function check(method) {
        if (!mock.supported.includes(method)) mock.unexpected.push(method);
    }
    const store = () => {
        if (mock.logout) throw {type:'not_logged_in'};
        if (mock.offline) throw {type:'network_error'};
    };
    const api = {
        async isSupport(name) {
            if (onApp.includes(name) && !app) return false;
            mock.supported.push(name);
            return true;
        },
        async getCloudStorage() { store(); return {...data}; },
        async setCloudStorage(items) {
            store();
            for (const value of Object.values(items))
                if (typeof value !== 'string' || new TextEncoder().encode(value).length > 1024) throw {type:'invalid_param'};
            Object.assign(data,items);
        },
        async removeCloudStorage(keys) { store(); for (const key of keys) delete data[key]; },
        onContainerChange(fn) { mock.state = fn; fn(state); return () => mock.state = null; },
        onPageClose(fn) { mock.close = fn; return () => mock.close = null; },
        async getContainerState() { return state; },
        async setContainerMode(req) { mock.modes.push(req); },
        async getUserProfile() {
            mock.profiles++;
            if (mock.denied) throw {type:'user_denied'};
            return {nickname:'署名测试',avatar:'仅模拟头像',toyOpenId:'禁止写入存档的模拟标识'};
        },
        async getQrCode(params) {
            mock.qr.push(params);
            const image = document.createElement('canvas');
            image.width = image.height = params.size;
            return {base64:image.toDataURL(),url:'index.html'};
        },
        async share(params) { mock.shares.push(params); },
        async sharePicture(params) { mock.pictures.push(params); },
        async closeBrowser() { mock.exited = true; }
    };
    window.toy = Object.fromEntries(Object.entries(api).map(([key,fn]) => [key,(...args) => {
        if (key !== 'isSupport') check(key);
        return fn(...args);
    }]));
    window.draftKeys = () => Object.keys(data).filter(k => k.startsWith('me1_d_'));
    window.buttonByName = label => [...document.querySelectorAll('dialog[open] button')].find(b => b.textContent === label);
}

async function device(app,seed,test) {
    return withBrowser(dir,'/toy/maieditor/',async ({call,evaluate,waitFor,screenshot,url}) => {
        await call('Page.addScriptToEvaluateOnNewDocument',{source:'(' + fixture + ')(' + JSON.stringify(seed) + ',' + app + ')'});
        await call('Emulation.setDeviceMetricsOverride',{width:1280,height:800,deviceScaleFactor:1,mobile:false});
        await call('Page.navigate',{url:url + '?private=不应分享'});
        await waitFor('document.documentElement.dataset.ready === "true"');
        await evaluate(asyncCode(async () => {
            const {studio} = await import('./core.js');
            const {snapshot} = await import('./projects.js');
            window.studio = studio;
            window.snapshot = snapshot;
            window.prefs = () => JSON.parse(studio.GetPreferences());
        }));
        const press = async (x,y) => {
            for (const type of ['mousePressed','mouseReleased'])
                await call('Input.dispatchMouseEvent',{type,x,y,button:'left',clickCount:1});
            await delay(130);
        };
        const click = async name => {
            const get = 'buttonByName(' + JSON.stringify(name) + ')';
            await waitFor('!!' + get + ' && !document.querySelector("dialog[aria-busy]")');
            await evaluate(get + '.click()');
            await delay(135);
        };
        const key = async (code, shift = false) => {
            for (const type of ['rawKeyDown','keyUp'])
                await call('Input.dispatchKeyEvent',{type,code,key:code.slice(-1),modifiers:shift ? 10 : 2});
            await delay(125);
        };
        const menu = async share => {
            await waitFor('!document.querySelector("dialog[open]")');
            await evaluate('new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => done(true))))');
            await press(306,16);
            if (!app) await screenshot('artifacts/web/toy-second-menu.png');
            await press(375,share ? 103 : 76);
            if (!app) await screenshot('artifacts/web/toy-second-share.png');
            await waitFor(share ? '!!document.querySelector("dialog.share[open]")' : '!!document.querySelector("dialog.cloud[open]:not([aria-busy])")');
        };
        await waitFor('!!data.me1_owner');
        await test({press,click,key,menu,evaluate,waitFor,screenshot});
        assert.deepEqual(await evaluate('mock.unexpected'),[]);
    },testEntry);
}
function asyncCode(fn) { return '('+fn.toString()+')()'; }
let saved, original;
await device(true,{}, async ({press,click,key,menu,evaluate,waitFor,screenshot}) => {
    await waitFor('mock.modes.length === 1');
    assert.deepEqual(await evaluate('mock.modes'),[{orientation:'landscape',immersive:true}]);
    assert.equal(await evaluate("document.querySelector('#app').dataset.immersive"),'false');
    await evaluate("mock.state({deviceType:'phone',orientation:'landscape',immersive:true,safeArea:{left:23,top:7}})");
    await waitFor("getComputedStyle(document.querySelector('#app')).left === '23px'");
    await evaluate("mock.state({deviceType:'phone',orientation:'landscape',immersive:true,safeArea:{}})");
    await delay(200);
    await openExample(evaluate);
    await waitFor("snapshot().title === 'Starlight'");
    const untouched = await evaluate('snapshot().text');
    await press(1150,16);
    const input = 'document.querySelector(".simai-pane textarea")';
    await waitFor('!!' + input);
    const start = await evaluate(`(() => {
        const text = ${input}, at = text.value.indexOf('1/5');
        text.focus();
        text.setSelectionRange(at, at + 3);
        return at;
    })()`);
    assert.ok(start >= 0);
    await key('Enter');
    await waitFor('!!document.querySelector(".simai-pane .playing-cell")');
    await screenshot('artifacts/web/toy-playhead.png');
    await key('Enter');
    await waitFor('!document.querySelector(".simai-pane .playing-cell")');
    assert.deepEqual(await evaluate(`[${input}.selectionStart, ${input}.selectionEnd]`), [start,start+3]);
    assert.equal(await evaluate('snapshot().text'),untouched);
    await press(1070,16);
    await waitFor('snapshot().page === 1');
    console.log('Toy 分屏试听定位、暂停与保留选区通过');
    assert.equal(await evaluate('mock.profiles'),0);
    await press(660,16);
    await waitWorkspace(waitFor, 0);
    await press(316,405);
    await waitFor('document.activeElement.classList.contains("project-field") && !!document.querySelector(".project-profile")');
    assert.equal(await evaluate('mock.profiles'),0, '聚焦谱师字段不能请求昵称');
    await screenshot('artifacts/web/toy-author.png');
    await press(499,405);
    assert.equal(await evaluate('mock.profiles'),1);
    assert.equal(await evaluate("document.querySelector('.project-field').value"),'Studio');
    await evaluate('mock.denied = false');
    await press(499,405);
    await waitFor("document.querySelector('.project-field')?.value === '署名测试'");
    assert.ok(!await evaluate("snapshot().text.includes('&des=署名测试')"), '填入昵称须等待确认');
    await press(794,16);
    await waitFor("snapshot().text.includes('&des=署名测试')");
    await waitFor('snapshot().page === 1');
    await key('KeyS');
    await waitFor('!snapshot().dirty');
    assert.deepEqual(await evaluate('draftKeys()'),[]);
    console.log('横屏请求等待状态回调，安全区、生效确认、昵称拒绝与主动署名通过');
    await evaluate("window.previousPref = data.me1_preferences");
    await evaluate('studio.Preferences(JSON.stringify({...prefs(),Language:1,DxSkin:true,PerformanceMonitor:1,GlobalOffset:127,Offset:90,Shortcuts:{Mute:"Ctrl+M"}}))');
    await menu(false);
    assert.equal(await evaluate('document.documentElement.lang'),'en');
    await click('Enable project sync');
    await screenshot('artifacts/web/toy-cloud.png');
    await click('Save & sync');
    await waitFor("draftKeys().length === 1 && snapshot().message.includes('share. Synced this version')");
    original = await evaluate('snapshot().text');
    await menu(true);
    await click('Entry QR code');
    assert.deepEqual(await evaluate('mock.qr'),[{path:'index.html',size:320}]);
    await click('Share editor');
    assert.deepEqual(await evaluate('mock.shares'),[{path:'index.html'}]);
    await click('Create preview');
    assert.equal(await evaluate('mock.pictures.length'),0);
    await waitFor("document.querySelector('figure img')?.naturalWidth > 800");
    await screenshot('artifacts/web/toy-share.png');
    await click('Share preview');
    assert.ok(await evaluate("mock.pictures.length === 1 && Object.keys(mock.pictures[0]).length === 1 && mock.pictures[0].base64Data.length < 2000001 && mock.pictures[0].base64Data === document.querySelector('figure img').src"));
    await click('Back');
    assert.equal(await evaluate('snapshot().text'),original);
    await waitFor('!!data.me1_preferences && data.me1_preferences !== previousPref');
    await delay(200);
    console.log('二维码与分享仅含入口，截图独立确认并限制图片大小通过');
    saved = await evaluate('({...data})');
    await evaluate('mock.offline = true');
    await key('KeyS');
    await waitFor("snapshot().message.includes('share. Cloud sync unconfirmed. ')");
    assert.ok(await evaluate('!snapshot().dirty'));
    await evaluate('mock.offline = false');
    await press(40,16);
    await waitFor("snapshot().home && snapshot().hasProject");
    await openExample(evaluate);
    await waitFor("!snapshot().home && snapshot().text.includes('&des=Studio')");
    await key('KeyS');
    assert.deepEqual(await evaluate('draftKeys()'),Object.keys(saved).filter(k => k.startsWith('me1_d_')));
    assert.deepEqual(await evaluate('Object.keys(data).sort()'),Object.keys(saved).sort());
    assert.equal(await evaluate('data[draftKeys()[0]]'),saved[Object.keys(saved).find(k => k.startsWith('me1_d_'))]);
    assert.ok(await evaluate("!JSON.stringify(localStorage).includes('禁止写入存档的模拟标识')"));
    console.log('项目 A 随保存上传，断网保留本机状态，项目 B 未启用同步通过');
    const previous = await evaluate('snapshot().text');
    await press(1150,16);
    await waitFor('!!' + input);
    await evaluate(`(() => {
        const t = ${input};
        t.value = '(120){4}8,7,6,5,E';
        t.dispatchEvent(new InputEvent('input',{bubbles:true}));
    })()`);
    await waitFor("snapshot().dirty");
    await press(60,16);
    await waitFor("!!buttonByName('Don’t save')");
    await screenshot('artifacts/web/toy-home-confirm.png');
    await click('Don’t save');
    await waitFor("snapshot().home && !snapshot().hasProject");
    assert.ok(await evaluate("import('./local.js').then(async ({records,read})=>{const [r]=await records();return r.text === " +
        JSON.stringify(previous) + " && !await read('drafts',r.id);})"), 'Toy 放弃未保存的内容并保留上次保存版本');
    assert.equal(await evaluate('data[draftKeys()[0]]'),saved[Object.keys(saved).find(k => k.startsWith('me1_d_'))]);
    console.log('Toy 通过左上角返回并放弃修改，其他云端项目保持原样');
});
await device(false,saved,async ({press,click,key,menu,evaluate,waitFor,screenshot}) => {
    await waitFor('prefs().DxSkin && prefs().Language === 1');
    assert.equal(await evaluate('prefs().Shortcuts.Mute'),'Ctrl+M');
    assert.equal(await evaluate('prefs().GlobalOffset'),0);
    assert.equal(await evaluate('prefs().PerformanceMonitor'),0, '性能档位留在本机');
    assert.equal(await evaluate('prefs().Offset'),0);
    assert.equal(await evaluate('mock.profiles'),0);
    await press(475,34);
    await waitFor('!!buttonByName("Resume editing")');
    await screenshot('artifacts/web/toy-restore.png');
    await click('Resume editing');
    await waitFor('!snapshot().home');
    assert.equal(await evaluate('snapshot().text'),original);
    assert.equal(await evaluate("import('./canvas.js').then(({scene}) => !!scene.wave)"),false);
    await menu(true);
    assert.equal(await evaluate("!!buttonByName('Share editor') || !!buttonByName('Create preview')"),false);
    await click('Entry QR code');
    assert.deepEqual(await evaluate('mock.qr'),[{path:'index.html',size:320}]);
    await click('Back');
    await evaluate("data.me1_owner = '11111111111111111111111111111111'");
    await key('KeyS');
    await waitFor("snapshot().message.includes('account')");
    assert.equal(await evaluate('draftKeys().length'),1);
    assert.equal(await evaluate("data[draftKeys()[0]]"),saved[Object.keys(saved).find(k => k.startsWith('me1_d_'))]);
    console.log('第二个浏览器接续草稿、设置与设备偏移隔离、网页版分享降级及账号切换保护通过');
});

// 通过 Toy 的真实拖放、菜单快捷键与浏览器文件系统完成一次交接。
await device(false,{},async ({click,key,evaluate,waitFor}) => {
    await evaluate('(' + movie.toString() + ')(true).then(file => { window.testPV = file; })');
    await evaluate('window.testOsz = new File([Uint8Array.from(atob(' + JSON.stringify(osz()) + '),c=>c.charCodeAt(0))],"maps.osz")');
    const blocked = await evaluate(asyncCode(async () => {
        const { pack, unpack } = await import('./archives.js');
        const { readSelection, dropped } = await import('./files.js');
        const { Projects } = await import('./projects.js');
        const load = Projects.prototype.load;
        Projects.prototype.load = function (...args) {
            window.packageProjects = this;
            return load.apply(this,args);
        };
        const text = '&title=ToyPack\n&inote_5=(120){4}<PVOVERLAY*(True,fx/layer.png)>1,2,E';
        const image = new File([await (await fetch('./MaiEditor.png')).blob()], 'layer.png', {type:'image/png'});
        const project = { text, level:5, position:250, media:{ background:image, video:testPV, alpha:[{path:'fx/layer.png',file:image}] } };
        const file = await pack(project);
        const forbidden = ['maidata.txt','old.maireview','track.wav','renamed.maiz'].map(name => new File([text],name));
        const entry = file => ({ file, name:file.name, path:file.name });
        const data = new DataTransfer();
        data.items.add(file);
        const bad = new DataTransfer();
        bad.items.add(file);
        bad.items.add(forbidden[0]);
        const results = await Promise.allSettled([
            ...forbidden.map(f => readSelection([entry(f)])),
            readSelection([entry(forbidden[0])],'compare'), readSelection([entry(file),entry(file)]),
            readSelection([entry(file)],'music'), readSelection([entry(image)],'video'), readSelection([entry(testPV)],'background'),
            readSelection([entry(testPV)]), dropped(bad), pack(project,true), readSelection([entry(testOsz)])
        ]);
        // Toy 仅在明确新建时复用本地素材，普通打开和导出仍限 .maiz。
        const map = await readSelection([entry(testOsz)],'osz');
        const video = await readSelection([entry(testPV)],'video-project');
        if (!map.fromSource || !map.text.includes('&first=-0.12525') || !map.media.background ||
            !video.fromSource || video.media.video.size !== testPV.size || video.media.music.name !== 'track.wav')
            throw Error('Toy 新建项目素材或时间点不完整');
        window.showSaveFilePicker = async ({ suggestedName }) => {
            const root = await navigator.storage.getDirectory();
            return window.output = await root.getFileHandle(suggestedName, { create:true });
        };
        window.setupMedia = async () => {
            const { retrieve } = await import('./local.js');
            const files = packageProjects.media;
            await packageProjects.open([entry(image)],'background');
            await packageProjects.open([entry(testPV)],'video');
            const stored = await retrieve(packageProjects.id);
            return [stored.media.background.name,stored.media.video.name,
                stored.media.background.size === image.size,stored.media.video.size === testPV.size,
                image.name,files.alpha[0].path];
        };
        window.checkEdits = async () => {
            const badNote = text.replace('1,2,E', '1,Z,E');
            const changed = text.replace('fx/layer.png', 'fx/other.png');
            const results = await Promise.allSettled([pack({...project, text:badNote}), pack({...project, text:changed})]);
            const mixed = await unpack(await pack({...project, text:text.replace('1,2,E','1，2，')}));
            return [results[0].status, results[1].status, mixed.text === text];
        };
        window.openOutput = async () => {
            const out = await output.getFile();
            const saved = await unpack(out);
            const baseline = await readSelection([entry(out)],'compare');
            const item = saved.media.alpha[0];
            return [out.name,saved.text === text,item.path,item.file.size === image.size,
                saved.media.background.size === image.size,saved.media.video.size === testPV.size,baseline.text === text,Object.keys(baseline.media)];
        };
        window.dispatchEvent(new DragEvent('drop',{dataTransfer:data}));
        return results.map(result => result.status);
    }));
    assert.deepEqual(blocked,Array(13).fill('rejected'));
    await waitFor('!!buttonByName("包含素材")');
    await click('包含素材');
    await waitFor('snapshot().title === "ToyPack" && !window.packageProjects?.busy');
    await waitFor('packageProjects.audio.assets.video?.videoWidth > 0 && packageProjects.audio.assets.background?.naturalWidth > 0');
    await evaluate("studio.Preferences(JSON.stringify({...prefs(),VideoBackground:false}))");
    assert.deepEqual(await evaluate('setupMedia()'), ['bg.png','pv.mp4',true,true,'layer.png','fx/layer.png'],
        'Toy 在项目副本中规范命名 BG 和 PV，保留原件及 Alpha 相对路径');
    assert.deepEqual(await evaluate('checkEdits()'), ['rejected','rejected',true], '打开后修改谱面必须重新校验语法、附件与分格');
    await key('KeyS');
    await waitFor('snapshot().message.includes("本机副本")');
    await key('KeyS',true);
    await waitFor('!!document.querySelector(".export[open]")');
    assert.ok(await evaluate('document.querySelector(".export").textContent.includes("fx/layer.png")'));
    await click('导出');
    await waitFor('!!buttonByName("保存 .maiz")');
    await click('保存 .maiz');
    await waitFor('snapshot().message.includes("已写入")');
    assert.deepEqual(await evaluate('openOutput()'),['ToyPack.maiz',true,'fx/layer.png',true,true,true,true,[]]);
    assert.equal(await evaluate('draftKeys().length'),0);
    console.log('Toy 拒绝散谱、单独审阅包、伪造扩展名和多文件，单包拖放、保存、附带 BG、PV 和 Alpha 导出与原稿回读通过');
});
