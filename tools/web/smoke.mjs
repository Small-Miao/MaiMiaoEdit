import { withBrowser } from './browser.mjs';
import assert from 'node:assert/strict';

const directory = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
for (const prefix of ['/', '/toy/test/']) {
    await withBrowser(directory, prefix, async ({ call, evaluate, waitFor, url }) => {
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
    });
}
