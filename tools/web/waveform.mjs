// 只使用内存中的测试 PCM，左右声道、峰值位置和颜色都在浏览器画布上验证。
import { withBrowser } from './browser.mjs';
import assert from 'node:assert/strict';

async function exercise(sampleRate) {
    const { analyseWaveform, drawWaveform } = await import('./waveform.js');
    const buffer = new AudioBuffer({length:sampleRate*3, sampleRate, numberOfChannels:2});
    const left = buffer.getChannelData(0), right = buffer.getChannelData(1);
    for (let i = 0; i < sampleRate; i++) {
        const time = i / sampleRate;
        left[i] = .75 * Math.sin(2*Math.PI * 60*time);
        right[i+sampleRate] = .65 * Math.sin(2*Math.PI * 1000*time);
        left[i+2*sampleRate] = right[i+2*sampleRate] = .5 * Math.sin(2*Math.PI * 5000*time);
    }
    const graph = await analyseWaveform(buffer);
    const canvas = document.createElement('canvas');
    canvas.width = 1200;
    canvas.height = 200;
    const ctx = canvas.getContext('2d');
    function draw(ms, span, comparison = false) {
        ctx.clearRect(0,0,1200,200);
        drawWaveform(ctx, graph, 0, 56, comparison ? 344 : 1200, comparison ? 22.5 : 144, ms, span, comparison);
    }
    const pixel = (x,y) => Array.from(ctx.getImageData(x,y,1,1).data);
    draw(1500,3000);
    const first = graph.strip;
    const samples = [pixel(200,110),pixel(600,146),pixel(1000,110)];
    const blank = [pixel(200,146),pixel(600,110),pixel(1000,40)];
    draw(1550,3000);
    const reused = graph.strip === first;
    draw(0,1000);
    const leading = pixel(590,110)[3], beat = pixel(654,110)[3], zoomed = first !== graph.strip;
    draw(3000,500);
    const trailing = pixel(630,110)[3];
    draw(500,300,true);
    const row = [pixel(172,65)[3],pixel(172,70)[3]];
    for (let i=0; i<24; ++i) draw(100+i*100,300,true);
    const mono = new AudioBuffer({length:sampleRate, sampleRate, numberOfChannels:1});
    mono.getChannelData(0).fill(1.5);
    const single = await analyseWaveform(mono);
    mono.getChannelData(0).fill(0);
    const silent = await analyseWaveform(mono);
    ctx.clearRect(0,0,1200,200);
    drawWaveform(ctx,silent,0,56,1200,144,500,1000,false);
    return {samples, blank, reused, leading, beat, zoomed, trailing, row, cache:graph.rows.size,
        clipped:Array.from(single.points.slice(0,2)), silent:pixel(600,128)[3]};
}

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await withBrowser(dir,'/wave/',async ({call,url,evaluate}) => {
    await call('Page.navigate',{url});
    for (const rate of [44100,48000]) {
        const result = await evaluate('('+exercise+')('+rate+')');
        const { samples:[low,mid,high], blank, reused, leading, beat, zoomed, trailing, row, cache, clipped, silent } = result;
        assert.ok(low[3] && mid[3] && high[3] && blank.every(p => !p[3]), '左声道在上，右声道在下，标尺留空');
        assert.ok(low[0] > mid[0] && mid[0] > high[0], '三种频段使用桌面时间轴配色 ' + JSON.stringify([low,mid,high]));
        assert.ok(!leading && !trailing && beat && reused && zoomed, '首尾裁剪、滚动复用和切换缩放');
        assert.ok(row[0] && !row[1] && cache <= 16, '对拍窗口使用同一组声道并限制缓存');
        assert.deepEqual(clipped,[1,1]);
        assert.equal(silent,0);
        console.log(rate, 'Hz 双声道、频段、静音、缩放、缓存与对拍波形通过');
    }
},'<!doctype html><meta charset="utf-8"><link rel="icon" href="data:,">');
