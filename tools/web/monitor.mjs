import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import { withBrowser, openExample } from './browser.mjs';

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive: true });
await withBrowser(dir, '/', async ({ call, evaluate, waitFor, reload, url, screenshot, errors }) => {
    const ready = () => waitFor('document.documentElement.dataset.ready === "true"');
    const click = async (x, y) => {
        for (const type of ['mousePressed', 'mouseReleased'])
            await call('Input.dispatchMouseEvent', { type, x, y, button: 'left', clickCount: 1 });
        await delay(120);
    };
    const prefs = () => evaluate("import('./core.js').then(({studio})=>JSON.parse(studio.GetPreferences()).PerformanceMonitor)");
    const monitor = 'document.querySelector("#frame-monitor")';
    const mode = async i => {
        await evaluate('document.querySelectorAll(".prefs .monitor-modes button")[' + i + '].click()');
        assert.equal(await prefs(), i);
    };
    await call('Emulation.setDeviceMetricsOverride', {width:1280, height:800, deviceScaleFactor:1, mobile:false});
    await call('Page.navigate', { url });
    await ready();
    assert.equal(await prefs(), 0);
    assert.equal(await evaluate('!!' + monitor), false);
    await openExample(evaluate);
    await waitFor("import('./canvas.js').then(({scene}) => scene.duration === 12000)");
    await evaluate(`import('./audio.js').then(({Playback})=>{
        const set = Playback.prototype.setCues;
        window.cueChanges = 0;
        Playback.prototype.setCues = function (...args) { window.cueChanges++; return set.apply(this, args); };
    })`);
    await click(254,16);
    await waitFor('!!document.querySelector(".prefs[open]")');
    await evaluate(`const search=document.querySelector('.prefs header input'); search.value='FPS';search.dispatchEvent(new Event('input'))`);
    assert.ok(await evaluate("document.querySelector('.monitor-modes').offsetHeight > 0"));
    await mode(1);
    await waitFor(monitor + '?.textContent.includes("FPS")');
    assert.equal(await evaluate('!!document.querySelector("#frame-monitor canvas")'), false);
    await screenshot('artifacts/web/monitor-settings.png');
    await mode(2);
    assert.equal(await evaluate('window.cueChanges'), 0, '切换性能档位不会重建音效队列');
    await evaluate("document.querySelector('.prefs').close()");
    const full = monitor + '?.textContent.includes("MiB")';
    await waitFor(full);
    assert.equal(await evaluate('getComputedStyle(' + monitor + ').pointerEvents'), 'none');
    for (const type of ['rawKeyDown','keyUp'])
        await call('Input.dispatchKeyEvent',{type,code:'Space',key:' '});
    await delay(1250);
    const actual = await evaluate(monitor + '.textContent');
    assert.match(actual,/\d+ FPS.*ms\/帧.*rAF.*更新.*画布\s.*\n峰值.*托管堆.*MiB/);
    assert.match(actual, /最长 rAF 间隔 [\d.]+ ms/);
    assert.doesNotMatch(actual,/NaN|Infinity/);
    assert.ok(parseInt(actual, 10) > 0 && Number(actual.match(/托管堆 (\d+)/)[1]) > 0, '实测帧率和堆大小');
    // 只数 16.7 ms 参考线下方的柱，不让标签或虚线误通过。
    assert.ok(await evaluate('document.querySelector("#frame-monitor canvas").getContext("2d").getImageData(0,62,480,46).data.some((n,i) => i%4===1 && n>90)'));
    await screenshot('artifacts/web/monitor-full.png');
    const stalled = await evaluate(`import('./monitor.js').then(({FrameMonitor})=>{
        const monitor = new FrameMonitor(document.createElement('div'), () => 1048576);
        monitor.configure(2);
        monitor.reset(0);
        monitor.tick(16); monitor.sample(6, 2);
        monitor.tick(1616); monitor.sample(4, 1);
        return monitor.detail.textContent;
    })`);
    assert.match(stalled, /峰值 6.0 ms.*\n最长 rAF 间隔 1600.0 ms/, '前台停顿不能误判为切换后台');
    await reload();
    await ready();
    await waitFor(full);
    assert.equal(await prefs(), 2);
    await evaluate("import('./core.js').then(({studio})=>studio.Preferences(JSON.stringify({...JSON.parse(studio.GetPreferences()),PerformanceMonitor:0})))");
    await waitFor('!' + monitor);
    await reload();
    await ready();
    assert.equal(await prefs(), 0);
    assert.deepEqual(errors, []);
    console.log('性能监视器的设置、采样、关闭与重载验证通过', actual);
});
