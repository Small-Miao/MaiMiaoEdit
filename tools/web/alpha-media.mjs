// 合成素材全部在临时浏览器中创建。目录句柄测试只记录访问过的文件名。
import assert from 'node:assert/strict';
import { waitWorkspace } from './browser.mjs';

async function setup() {
    const { Projects } = await import('./projects.js');
    const { readSelection } = await import('./files.js');
    const { captionFonts } = await import('./fonts.js');
    const { collectAssets, assetKey } = await import('./alpha-files.js');
    const { retrieve } = await import('./local.js');
    const load = Projects.prototype.load;
    Projects.prototype.load = function (...args) {
        window.projects = this;
        window.playback = this.audio;
        return load.apply(this, args);
    };
    function drop(...files) {
        const dataTransfer = new DataTransfer();
        for (const file of files) dataTransfer.items.add(file);
        window.dispatchEvent(new DragEvent('drop', { dataTransfer }));
    }
    async function image(name, hex) {
        const c = document.createElement('canvas');
        c.width = 96;
        c.height = 64;
        const g = c.getContext('2d');
        g.fillStyle = hex;
        g.fillRect(0,0,c.width,c.height);
        return new File([await new Promise(resolve => c.toBlob(resolve))], name, { type:'image/png' });
    }
    const chart = '&title=Media Test\n&lv_5=12\n&inote_5=\n(120){4}' +
        '<TEXT*("PULSE",4,0,-0.4,34,Alpha.ttf,1,Fade,0.1,FFBBEE,Center)>' +
        '<PVOVERLAY*(True,layer.png)><AUDIO*(True,bass.wav)>1~[head.png]-5~[rail.png][4:1],,' +
        '<PVOVERLAY*(True,two.png,4:1)>2,,<PVOVERLAY*(False,4:1)><AUDIO*(False)>3,,,E';
    const main = new File([chart],'maidata.txt');
    const audio = new File([editor.ExampleAudio()], 'bass.wav', { type:'audio/wav' });
    const font = new File([await (await fetch('./Fonts/Minimoon.ttf')).blob()], 'Alpha.ttf', { type:'font/ttf' });
    const files = await Promise.all([main, audio, font, image('layer.png','#880000'), image('two.png','#008800'),
        image('head.png','#00ffff'), image('rail.png','#fff000'), image('bg.png','#0000aa')]);
    const sample = ms => {
        frame(ms);
        return Array.from(canvas.getContext('2d').getImageData(310,350,1,1).data).slice(0,3);
    };
    Object.assign(window, { chart, files, sample, captionFonts, drop, retrieve, image });
    const directoryReads = [];
    const directory = {
        getDirectoryHandle(name) { directoryReads.push(name); return this; },
        getFileHandle(name) { directoryReads.push(name); return { getFile:() => files[3] }; }
    };
    const invalid = ['/root.png', 'a//b.png', 'c:\\b.png', '..\\p.png', 'data:image/png,test.png',
        'https://example.invalid/test.png', 'a/../b.png', 'a./b.png', 'a /b.png', 'bad\nname.png', 'a.svg'];
    const refs = await collectAssets([...invalid, 'fx/./layer.png', 'FX\\LAYER.PNG'], [],
        { name:'maidata.txt', path:'maidata.txt', directory });
    const scoped = await collectAssets(['fx/head.png'], [
        { name:'head.png', path:'other/fx/head.png', file:files[3] },
        { name:'head.png', path:'song/fx/head.png', file:files[5] }
    ], { name:'maidata.txt', path:'song/maidata.txt' });
    const many = Array.from({ length:257 }, (_,i) => i + '.png');
    const limited = await collectAssets(many, many.map(path => ({ name:path, path, file:files[3] })),
        { name:'maidata.txt', path:'maidata.txt' });
    const record = await readSelection([main,audio,files[3]].map(file => ({ file, name:file.name, path:file.name })));
    const names = studio.AlphaAssetNames(chart + '\n&inote_6=(120){4}<AUDIO*(True,music/other.ogg)>1,E');
    studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), Background:true, Dim:0 }));
    return { error:editor.Validate(chart,5), names, directoryReads, safe:invalid.every(path => !assetKey(path)),
        count:refs.entries.length, slots:Object.keys(record.media), scoped:scoped.entries[0]?.file === files[5],
        limited:[limited.entries.length, limited.skipped] };
}

export async function movie(withAudio = false) {
    const types = withAudio ? ['video/mp4;codecs="avc1.42001E,mp4a.40.2"'] : ['video/mp4;codecs=avc1.42E01E','video/mp4'];
    const codec = types.find(t => MediaRecorder.isTypeSupported(t));
    if (!codec) throw Error('测试浏览器不支持生成 MP4');
    const c = document.createElement('canvas');
    c.width = 160;
    c.height = 120;
    const g = c.getContext('2d',{alpha:false});
    g.fillRect(0,0,160,120);
    const stream = c.captureStream(30);
    const context = withAudio && new AudioContext({ sampleRate:48000 });
    try {
        if (context) {
            // 只录制全零缓冲区。输出给录制器，不连接扬声器。
            await context.resume();
            const out = context.createMediaStreamDestination();
            const silence = context.createBufferSource();
            silence.buffer = context.createBuffer(2, 48000 * 4, 48000);
            silence.connect(out);
            silence.start();
            stream.addTrack(out.stream.getAudioTracks()[0]);
        }
        const recorder = new MediaRecorder(stream, { mimeType:codec });
        const chunks = [];
        recorder.ondataavailable = e => chunks.push(e.data);
        const finished = new Promise((resolve,reject) => {
            recorder.onstop = resolve;
            recorder.onerror = e => reject(e.error);
        });
        // 短片一次封装，避免机器繁忙时第一个时间片只有音频。
        const video = stream.getVideoTracks()[0];
        recorder.start();
        for (let i = 0; i < 60; i++) {
            g.fillStyle = i < 10 ? '#eebb00' : '#00bbee';
            g.fillRect(0,0,c.width,c.height);
            g.fillStyle = '#777';
            g.fillRect(i,0,1,1);
            video.requestFrame?.();
            await new Promise(resolve => setTimeout(resolve,40));
        }
        recorder.stop();
        await finished;
        const result = new File(chunks,'cut.mp4',{ type:'video/mp4' });
        const boxes = await result.text();
        if (!boxes.includes('vide') || withAudio && !boxes.includes('soun'))
            throw Error('测试录制未生成所需的 MP4 视频轨或声音轨');
        return result;
    } finally {
        for (const track of stream.getTracks()) track.stop();
        if (context) await context.close();
    }
}

export async function mediaTests({ evaluate, waitFor, screenshot }) {
    const info = await evaluate('(' + setup.toString() + ')()');
    assert.equal(info.error, '');
    const expected = ['layer.png', 'bass.wav', 'two.png', 'Alpha.ttf', 'head.png', 'rail.png'];
    assert.deepEqual(info.names, [...expected, 'music/other.ogg']);
    assert.ok(info.safe && info.count === 1 && info.scoped);
    assert.deepEqual(info.limited,[256,1]);
    assert.deepEqual(info.directoryReads, ['fx','layer.png']);
    assert.deepEqual(info.slots, ['alpha'], '附加素材不应被误判为主音画');
    await evaluate('drop(...files)');
    await waitFor('window.projects && !projects.busy && playback.alpha.sound?.buffer');
    const saved = await evaluate('window.savedId = projects.id; projects.media.alpha.map(item => item.path)');
    assert.deepEqual(saved, expected);
    assert.ok(await evaluate('document.fonts.check("20px " + captionFonts.get("alpha.ttf"))'));
    const [red, mix, green, blue, back] = await evaluate('[450,1250,1870,2700,1250].map(sample)');
    assert.ok(red[0] > 90 && red[1] === 0 && mix[0] > 0 && mix[1] > 0);
    assert.ok(green[1] > 90 && green[0] === 0 && blue[2] > 150);
    assert.deepEqual(back,mix,'倒退时交叉淡化应复现同一帧');
    await screenshot('artifacts/web/alpha-media.png');
    assert.deepEqual(await evaluate('(() => {' +
        'playback.unlock(); playback.update(true,450,.5); frame(450); const a = playback.alpha.source;' +
        'const speed = a?.playbackRate.value; playback.update(true,1350,1); frame(1350);' +
        'const moved = playback.alpha.source !== a; playback.update(false,1350);' +
        'const paused = !playback.alpha.source; frame(2200); return [speed,moved,paused,playback.alpha.sound.key];})()'),
        [.5,true,true,'']);

    await evaluate('press("F3")');
    await waitWorkspace(waitFor, 3);
    await evaluate('act(right+80,460);act(right+195,317)');
    assert.deepEqual(await evaluate('[55,2050,2300].map(t => {frame(t);return playback.alpha.sound.key})'),
        ['', 'bass.wav', ''], '移动开始事件时应连同结束事件一起偏移');
    await evaluate('press("Delete")');
    assert.doesNotMatch(await evaluate('text()'), /AUDIO/);
    await evaluate('undo();undo()');
    assert.equal(await evaluate('text()'), await evaluate('chart'));
    await evaluate('esc();act(right+80,460)');
    async function chooseAudio(valid) {
        await evaluate('act(right+324,552)');
        await waitFor('!!document.querySelector(".browser[open]")');
        await evaluate('window.showOpenFilePicker=async()=>[{kind:"file",name:"extra.wav",' +
            'getFile:async()=>new File([' + (valid ? 'files[1]' : '"broken"') + '],"extra.wav",{type:"audio/wav"})}];' +
            'document.querySelector(".browser[open] nav button").click()');
        await waitFor('document.querySelector(".browser[open] article")?.innerText.includes("extra.wav")');
        await evaluate('document.querySelector(".browser[open] footer .primary").click()');
        await waitFor('!projects.busy');
    }
    await chooseAudio(false);
    assert.ok(await evaluate('text() === chart && !projects.media.alpha.some(e=>e.path==="extra.wav")'));
    await chooseAudio(true);
    assert.ok(await evaluate('text().includes("extra.wav")'));
    assert.equal(await evaluate('retrieve(savedId).then(item => item.media.alpha.at(-1).file.name)'), 'extra.wav');
    await evaluate('undo();void projects.handle("save","package")');
    await waitFor('!!document.querySelector(".export[open]")');
    const selected = await evaluate('document.querySelector(".export").textContent');
    assert.doesNotMatch(selected, /extra\.wav|NaN/);
    for (const path of expected) assert.ok(selected.includes(path), '清单遗漏 ' + path);
    await evaluate(`window.showSaveFilePicker = async ({ suggestedName }) => {
        const root = await navigator.storage.getDirectory();
        return window.packageHandle = await root.getFileHandle(suggestedName, { create:true });
    }; document.querySelector('.export footer .primary').click()`);
    await waitFor('!projects.busy');
    const roundTrip = await evaluate(`(async () => {
        const { unpack } = await import('./archives.js');
        const file = await packageHandle.getFile();
        const all = await unpack(file);
        const bare = await unpack(file, () => false);
        return [all.media.alpha.map(entry => entry.path), all.media.background.name,
            Object.keys(bare.media), all.text === snapshot(true).text && bare.text === all.text && text() === chart];
    })()`);
    assert.deepEqual(roundTrip,[expected,'bg.png',[],true], '导出只带已引用的 Alpha 素材，允许跳过全部素材');

    const file = await evaluate('(' + movie.toString() + ')().then(file=>{window.cut=file;return file.size})');
    assert.ok(file > 0,'浏览器没有编码出有效的 MP4');
    await evaluate(String.raw`drop(new File(['&title=Movie\n&inote_5=(120){4}<PVOVERLAY*(True,cut.mp4)>1,,,,,,,,,E'],'maidata.txt'),cut)`);
    await waitFor('snapshot().title === "Movie" && scene.overlays[1]?.videoWidth === 160');
    assert.ok(await evaluate('!captionFonts.size && !playback.alpha.source'));
    await evaluate('window.video = scene.overlays[1];playback.update(false,600)');
    await waitFor('!video.seeking && Math.abs(video.currentTime - .6) < .015');
    await evaluate('playback.update(false,150)');
    await waitFor('!video.seeking && Math.abs(video.currentTime - .15) < .015');
    assert.ok(await evaluate('frame(4000);!scene.overlays[1]'), '结束的视频应让出主背景');

    await evaluate(String.raw`drop(new File(['&title=Broken\n&inote_5=(120){4}<PVOVERLAY*(True,broken.png)>1,,,E'],'maidata.txt'),new File(['broken'],'broken.png'),files.at(-1))`);
    await waitFor('snapshot().title === "Broken" && !projects.busy');
    assert.equal(await evaluate('video.hasAttribute("src")'), false, '切换工程后应释放旧视频');
    assert.ok(await evaluate('sample(500)[2] > 150 && !scene.overlays[1]'), '缺失或损坏素材不能遮住主背景');
    await evaluate('projects.handle("openRecent",savedId)');
    await waitFor('snapshot().title === "Media Test" && captionFonts.has("alpha.ttf")');
    assert.deepEqual(await evaluate('sample(1250)'), mix);
    console.log('目录边界、叠加图像和视频、附加音轨、贴图、字体、素材选择、配对编辑、导出与恢复通过');
}
