import { withBrowser, openExample } from './browser.mjs';
import { mkdir } from 'node:fs/promises';
import assert from 'node:assert/strict';

const directory = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts', { recursive: true });
for (const prefix of ['/', '/toy/test/']) {
    await withBrowser(directory, prefix, async ({ call, evaluate, waitFor, screenshot, url }) => {
        await call('Page.navigate', { url });
        await waitFor('document.documentElement.dataset.ready === "true"');
        assert.ok(await evaluate('document.fonts.load("18px Minimoon").then(fonts => fonts.length)'));
        assert.ok(await evaluate('document.querySelector("#boot img").decode().then(() => true)'));
        const result = await evaluate(`(async () => {
            const { editor } = await import('./core.js');
            const source = editor.Example().replace('1/5,2,3b', '1/5,1z5[4:1],3b');
            const text = await new Blob([editor.ExportText(source)]).text();
            const audio = new AudioContext();
            const track = await audio.decodeAudioData(editor.ExampleAudio().slice().buffer);
            await audio.close();
            return [text.includes('1z5[4:1]'), editor.Validate(text, 5), track.duration];
        })()`);
        assert.deepEqual(result, [true, '', 12]);
        const paths = await evaluate('performance.getEntriesByType("resource").map(e => e.name)');
        assert.ok(paths.every(s => s.startsWith(url)));
        assert.ok(paths.some(s => /MaiEditor.Simai.*\.wasm/.test(s)));
        console.log(prefix, 'WebAssembly 和示例谱面加载通过', paths.length, '项资源');
        if (prefix === '/') await screenshot('artifacts/web-home.png');
        await openExample(evaluate);
        await waitFor(`import('./core.js').then(({studio}) => JSON.parse(studio.Snapshot(false)).hasProject)`);
        await evaluate('new Promise(r => setTimeout(r, 500))');
        if (prefix === '/') await screenshot('artifacts/web-compose.png');
        const transfer = await evaluate(`(async () => {
            const { pack, unpack } = await import('./archives.js');
            const { editor } = await import('./core.js');
            const text = editor.Example() + '&custom=保留\\n&inote_2=\\n(120){4}1,2,3,4,E\\n';
            const music = new File([editor.ExampleAudio()], 'demo.wav');
            const review = { Before: editor.Example(), Marks: [{ Id: crypto.randomUUID(), Level: 5,
                Time: 200, Lane: 2, Subject: 'Tap', Author: '甲', Text: '对齐', Replies: [{
                    Id: crypto.randomUUID(), Author: '乙', Text: '已确认', Created: Date.now() }] }] };
            const source = { text, level: 5, position: 1120, review, media: { music } };
            const chart = await pack(source);
            const restored = await unpack(chart);
            const without = await unpack(chart, () => false);
            const sidecar = await unpack(await pack(restored, true));
            const original = new Uint8Array(await music.arrayBuffer());
            const actual = new Uint8Array(await sidecar.media.music.arrayBuffer());
            let broken = false;
            try { await unpack(new File([chart.slice(0, -1)], 't.maiz')); } catch { broken = true; }
            const formatted = editor.ExportText(text);
            return [restored.text === formatted && formatted.includes('&custom=保留') && formatted.includes('&inote_2='),
                restored.level, restored.position, sidecar.review.Before === editor.Example(),
                sidecar.review.Marks[0].Replies[0].Text, Object.keys(without.media).length, broken,
                actual.length === original.length && original.every((v, i) => v === actual[i])];
        })()`);
        assert.deepEqual(transfer, [true, 5, 1120, true, '已确认', 0, true, true]);
        console.log(prefix, '曲包、审阅、音轨和损坏检查通过');
    });
}
