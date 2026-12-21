import { editor, studio, connect } from './core.js';
import { scene, paint, makeTexture, imageSize } from './canvas.js';

import { Playback } from './audio.js';
import { controls } from './controls.js';

import { settings } from './settings.js';
import { openText } from './simai.js';
import { shortcuts, credits, changelog } from './dialogs.js';

const canvas = document.querySelector('#studio');
const app = document.querySelector('#app');
const audio = new Playback(notice);
let form;
function notice(msg) {
    queueMicrotask(() => { studio.Notice(msg); refresh(); });
}
function fields(state) {
    form = state;
    const root = document.querySelector('#inputs') || app.appendChild(document.createElement('div'));
    root.id = 'inputs';
    if (!state) { root.replaceChildren(); return; }
    if (root.dataset.id !== String(state.id)) root.replaceChildren();
    root.dataset.id = state.id;
    state.fields.forEach((f, i) => {
        const field = root.children[i] || root.appendChild(document.createElement('input'));
        field.placeholder = f.hint;
        const unitX = canvas.clientWidth * scene.zoom / scene.w, unitY = canvas.clientHeight * scene.zoom / scene.h;
        field.style.cssText = 'position:absolute;left:' + (scene.x + (state.x + f.x)*unitX) +
            'px;top:' + (scene.y + (state.y + f.y)*unitY) + 'px;width:' + f.width*unitX +
            'px;height:' + 44*unitY + 'px;font-size:' + 19*unitX + 'px';
        if (field.value !== f.text) field.value = f.text;
        field.oninput = () => { studio.FieldChanged(i, field.value, false); refresh(); };
        field.onkeydown = e => {
            if (e.isComposing) return;
            if (e.key === 'Enter') { studio.FieldChanged(i, field.value, true); e.preventDefault(); refresh(); }
            if (e.key === 'Escape') { studio.Keyboard('Escape', 0, true, false); refresh(); }
        };
        if (state.focus === i) { field.focus(); field.select(); }
    });
}
async function action(name, value) {
    if (name === 'fullscreen') {
        if (document.fullscreenElement) await document.exitFullscreen();
        else if (document.documentElement.requestFullscreen) {
            await document.documentElement.requestFullscreen();
            if (navigator.maxTouchPoints) await screen.orientation?.lock?.('landscape').catch(() => {});
        } else notice('当前容器不支持全屏，请旋转设备或使用双指缩放');
    } else if (name === 'example' || name === 'new') {
        const files = name === 'example' ? { music: new File([editor.ExampleAudio()], 'Starlight.wav', { type: 'audio/wav' }) } : {};
        const { project } = JSON.parse(studio.Snapshot(false));
        const prepared = await audio.prepare(files);
        if (project !== JSON.parse(studio.Snapshot(false)).project) { audio.dispose(prepared); return; }
        audio.install(prepared, audio.time);
        studio.Media(files.music?.name ?? '', audio.duration, '', '', '');
    } else if (name === 'bpm') {
        if (!audio.assets.wave) throw Error('请先加载音乐');
        studio.Estimate(new Uint8Array(audio.assets.wave.frames.buffer));
    } else if (name === 'text') {
        openText(JSON.parse(value), { save: () => action('save','current') });
    } else if (name === 'settings') settings(audio, value);
    else if (name === 'shortcuts') shortcuts(JSON.parse(value));
    else if (name === 'credits') await credits();
    else if (name === 'changelog') changelog(JSON.parse(value));
    else if (name === 'exit') {
        if (document.fullscreenElement) await document.exitFullscreen();
        else notice('可以关闭当前标签页退出编辑器');
    } else if (name !== 'recent' && name !== 'recover') notice('此预览正在接入文件读写');
    refresh();
}
function signal(name, value) {
    if (name === 'playing') audio.update(value === '1');
    else if (name === 'seek') audio.update(audio.running, Number(value));
    else if (name === 'rate') audio.update(audio.running, audio.time, Number(value));
    else if (name === 'cues') audio.setCues(JSON.parse(value));
    else if (name === 'fields') queueMicrotask(() => fields(JSON.parse(value)));
    else if (name === 'preferences') {
        audio.configure(JSON.parse(value));
        try { localStorage.setItem('maieditor.preferences', value); } catch { notice('设置仅在本次打开期间有效'); }
    }
    else if (name === 'background') audio.select(value);
    else if (name === 'sound') {
        const { name, until } = JSON.parse(value);
        audio.sound(name, until);
    } else queueMicrotask(() => action(name, value).catch(error => {
        if (error.name !== 'AbortError') notice(error.message);
    }));
}
function draw() {
    if (!canvas.clientWidth || !canvas.clientHeight) return;
    audio.tick();
    scene.redraw = false;
    studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, audio.time, audio.running);
}
function refresh() { scene.redraw = true; }
export async function start() {
    connect({ paint, imageSize, makeTexture, signal });
    let pref = '';
    try { pref = localStorage.getItem('maieditor.preferences') || ''; } catch { }
    try { studio.Initialise(pref, false); }
    catch { studio.Initialise('', false); notice('设置读取失败，已载入默认设置'); }
    new ResizeObserver(() => {
        app.style.setProperty('--scale', Math.min(canvas.clientWidth/1440, canvas.clientHeight/982));
        refresh();
    }).observe(app);
    controls(canvas, audio, refresh, () => { if (form) fields({ ...form, focus: -1 }); });
    draw();
    let last = 0;
    function tick(now) {
        if (scene.redraw || audio.running || now - last > 100) {
            draw();
            last = now;
        }
        requestAnimationFrame(tick);
    }
    requestAnimationFrame(tick);
}
