import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { withBrowser, waitWorkspace } from './browser.mjs';
import { movie } from './alpha-media.mjs';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web',{recursive:true});

async function setup() {
    const { studio, editor } = await import('./core.js');
    const { Projects, snapshot } = await import('./projects.js');
    const { scene } = await import('./canvas.js');
    const { pack, unpack } = await import('./archives.js');
    const { readSelection } = await import('./files.js');
    const { retrieve } = await import('./local.js');
    const load = Projects.prototype.load;
    const phases = [];
    Projects.prototype.load = function (...args) {
        if (!window.projects) {
            window.projects = this;
            const audio = window.audio = this.audio;
            const select = audio.select.bind(audio);
            audio.select = kind => {
                select(kind);
                phases.push([kind, scene.media === audio.assets.background, !!audio.assets.video?.readyState]);
            };
        }
        return load.apply(this,args);
    };
    const entry = file => ({ name:file.name, path:file.name, file });
    const attach = (file,kind) => projects.open([entry(file)],kind);
    const key = k => { studio.Keyboard(k,0,true,false); studio.Keyboard(k,0,false,false); };
    const click = (video,action = 'preview') => {
        const x = action === 'pick' ? 205 : Math.round((scene.w-12)*.44) - (action === 'remove' ? 68 : 155);
        const y = (video ? 727 : 676) + (scene.h-820)/2;
        for (const event of ['down','up']) studio.Pointer(event,x,y,0,0,0);
    };
    const button = label => Array.from(document.querySelectorAll('dialog[open] button')).find(b => b.textContent === label);
    const choose = (file,video) => {
        window.showOpenFilePicker = async options => {
            window.accepted = Object.values(options.types[0].accept).flat();
            return [{ kind:'file',name:file.name,getFile:async () => file }];
        };
        click(video,'pick');
    };
    const configure = options => studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), ...options }));
    configure({ Muted:true, OsuCursor:false });
    const text = '&title=BG PV\n&inote_5=(120){4}1,2,3,4,E';
    const chart = new File([text],'maidata.txt');
    const bg = new File([await (await fetch('./MaiEditor.png')).blob()],'海边.PNG',{ type:'image/png' });
    const bad = new File(['not a video'],'broken.mp4',{ type:'video/mp4' });
    const music = new File([editor.ExampleAudio()],'track.wav',{ type:'audio/wav' });
    const roundtrip = async () => {
        const saved = await unpack(await pack({...snapshot(true),media:projects.media}));
        return Promise.all(['background','video','music'].map(async slot => {
            const actual = new Uint8Array(await saved.media[slot].arrayBuffer());
            const source = new Uint8Array(await projects.media[slot].arrayBuffer());
            return actual.length === source.length && source.every((x,i) => x === actual[i]);
        }));
    };
    Object.assign(window,{ studio,scene,snapshot,click,key,configure,entry,attach,bg,bad,chart,text,music,button,choose,
        readSelection,retrieve,phases,roundtrip });
    const dataTransfer = new DataTransfer();
    dataTransfer.items.add(chart);
    dataTransfer.items.add(music);
    window.dispatchEvent(new DragEvent('drop',{dataTransfer}));
}

await withBrowser(root,'/',async ({call,url,evaluate,waitFor,screenshot}) => {
    await call('Page.navigate',{url});
    await waitFor('document.documentElement.dataset.ready === "true"');
    await evaluate('('+setup.toString()+')()');
    await waitFor('window.projects && !projects.busy && !!audio.assets.track');
    await waitWorkspace(waitFor,1);
    await evaluate('('+movie.toString()+')().then(file=>{window.pv=file})');
    await evaluate('window.track=audio.assets.track;key("F1")');
    await waitWorkspace(waitFor,0);
    for (const [pick,file,ext,other] of [['choose(bg,false)','海边.PNG','.png','.mp4'],['choose(pv,true)','cut.mp4','.mp4','.png']]) {
        await evaluate(pick);
        await waitFor('!!button("选择文件")');
        await evaluate('button("选择文件").click()');
        await waitFor('!!button("'+file+'")');
        const types = await evaluate('window.accepted');
        assert.ok(types.includes(ext) && !types.includes(other),file+' 的文件过滤类型');
        await evaluate('button("打开").click()');
        await waitFor('!projects.busy && !document.querySelector("dialog[open]")');
    }
    assert.ok(await evaluate('phases.some(([m,p,v]) => m==="both" && p && !v)'), '首帧前先显示 BG');
    const showingPV = '!!scene.media && scene.media === audio.assets.video && scene.media.videoWidth>0';
    const showingBG = '!!scene.media && scene.media === audio.assets.background';
    await waitFor(showingPV);
    assert.deepEqual(await evaluate('[bg.name,pv.name,projects.media.background.name,projects.media.video.name]'),
        ['海边.PNG','cut.mp4','bg.png','pv.mp4'], 'Setup 在项目内标准化 BG 和 PV，原文件名不变');
    await evaluate('window.decoder=scene.media');
    await screenshot('artifacts/web/backdrops.png');
    await evaluate('click(true)');
    await waitFor(showingBG);
    assert.deepEqual(await evaluate('roundtrip()'),[true,true,true],'预览关闭时三种媒体逐字节回读');
    await evaluate('click(false)');
    await waitFor('scene.media == null');
    await evaluate('click(true)');
    await waitFor(showingPV);
    await evaluate('click(false,"remove")');
    await waitFor('!projects.busy && !projects.media.background && scene.media === decoder');
    await evaluate('attach(bg,"background")');
    assert.ok(await evaluate('scene.media === decoder && audio.assets.track === track && !!projects.item.thumbnail'),
        '后选底图保持原视频、音轨和封面');
    await evaluate('click(true,"remove")');
    await waitFor('!projects.busy && !projects.media.video && !decoder.hasAttribute("src") && '+showingBG);
    await evaluate('attach(bad,"video")');
    await waitFor('audio.assets.video?.error && '+showingBG);
    assert.ok(await evaluate('projects.media.video.name === "pv.mp4" && projects.media.video.size === bad.size && audio.assets.track === track'), '失败只影响预览');
    await evaluate('attach(pv,"video")');
    await waitFor(showingPV);
    await evaluate('key("F2")');
    await waitWorkspace(waitFor,1);
    await screenshot('artifacts/web/backdrops-pv.png');
    await evaluate('audio.update(true,100)');
    await waitFor('audio.time > 250 && '+showingPV);
    await evaluate('window.src=audio.source;window.clip=scene.media;attach(bg,"background")');
    assert.ok(await evaluate('audio.running && src===audio.source && clip===audio.assets.video && clip.muted'),
        '播放时更换 BG 不重启音轨和静音 PV');
    await evaluate('audio.update(false);configure({VideoBackground:false})');
    await waitFor(showingBG);
    await screenshot('artifacts/web/backdrops-bg.png');
    assert.deepEqual(await evaluate('retrieve(projects.id).then(r=>[r.media.background?.name,r.media.video?.name,r.text])'),
        ['bg.png','pv.mp4',await evaluate('text')], '本机背景更新只改媒体，保留谱面');
    await evaluate('retrieve(projects.id).then(r=>projects.load(r))');
    await waitFor('audio.assets.video?.readyState >= 2 && '+showingBG);
    assert.deepEqual(await evaluate('roundtrip()'),[true,true,true],'本机副本重开保持视频关闭并保留原件');
    await evaluate('configure({VideoBackground:true})');
    await waitFor(showingPV);
    await evaluate('projects.load({text,level:5,media:{music,background:bg,video:bad}})');
    await waitFor('audio.assets.video?.error && audio.assets.track && '+showingBG);
    const names = await evaluate(`(async () => {
        const clips = [new File([bg],'flyer.png'),new File([pv],'layer.mp4'),new File([pv],'mv.mp4'),new File([bg],'cover.jpg')];
        const found = await readSelection([chart,...clips].map(entry));
        return [found.media.background.name,found.media.video.name];
    })()`);
    assert.deepEqual(names,['cover.jpg','mv.mp4'],'目录中有其他图片和视频时优先使用约定名称');
    await evaluate('projects.load({text,level:5,media:{video:pv}})');
    await waitFor(showingPV);
    await evaluate('projects.load({text,level:5,media:{}})');
    await waitFor('!scene.media && !audio.assets.background && !audio.assets.video');
    for (const draft of [false,true]) {
        await evaluate(`(async()=>{
            const { write } = await import('./local.js');
            const record = { id:'old-version',text,level:5,handle:{ name:'maidata.txt' },
                ...(${draft} ? { companion:'original',raw:'未落盘的旧工程' } : { companionFile:'old.mme' }) };
            await write([['${draft?'drafts':'projects'}',record.id,record],['media',record.id,{ background:bg, video:pv }]]);
            window.copyJob=projects.load(await retrieve(record.id,${draft}),${draft});
        })()`);
        await waitFor('!!button("打开标准谱副本")');
        await evaluate('button("打开标准谱副本").click();copyJob');
        await waitFor(showingPV);
        assert.ok(await evaluate('projects.id !== "old-version" && !projects.item.handle && projects.raw == null'),
            '独立副本不继承工程文件句柄或输入草稿');
        await evaluate('projects.changeBackdrop("video")');
        const all = await evaluate(`retrieve("old-version",${draft}).then(r=>[r.companionFile || r.companion,r.media.video.name])`);
        assert.deepEqual(all,[draft ? 'original' : 'old.mme','cut.mp4'],'更改副本不覆盖旧工程与视频');
    }
    console.log('BG/PV 替换、回退、重开、曲包回读和旧版工程副本隔离通过');
});
