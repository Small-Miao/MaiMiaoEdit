import assert from 'node:assert/strict';
import { withBrowser, waitWorkspace } from './browser.mjs';

const root = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await withBrowser(root, '/', async ({ call, url, evaluate, waitFor }) => {
    await call('Page.navigate', { url });
    await waitFor('document.documentElement.dataset.ready === "true"');
    await evaluate(`(async () => {
        const { studio } = await import('./core.js');
        window.snapshot = (save=false) => JSON.parse(studio.Snapshot(save));
        window.clickAt = (x,y) => {
            for (const kind of ['down','up']) studio.Pointer(kind,x,y,0,0,0);
        };
        const WorkerClass = window.Worker;
        window.Worker = class extends WorkerClass {
            constructor(...args) {
                super(...args);
                this.addEventListener('message', e => {
                    if(e.data.source) window.workerComplete = true;
                    if(e.data.error) window.workerFailure = e.data.error;
                });
            }
        };
        studio.OpenProject('&lv_5=10\\n&inote_5=(120){4}1,2,3,4,5,6,7,8,E',5,3000,'',null);
        studio.Keyboard('F3',0,true,false);
        studio.Keyboard('F3',0,false,false);
    })()`);
    await waitWorkspace(waitFor,3);
    await evaluate('clickAt(48,48)');
    await waitFor('!!snapshot().companion');
    assert.equal(await evaluate('window.workerFailure || !!window.workerComplete'),true);
    await evaluate('clickAt(196,183)');
    await waitFor('snapshot().companion.includes("@place")');
    assert.equal(await evaluate('snapshot(true).companion.includes("@motion") && !snapshot(true).text.includes("@place")'),true);
    console.log('PASS Web Worker 反编译、合成片段、工程及标准谱分离');
});
