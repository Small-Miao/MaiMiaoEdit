import { studio, connect } from './core.js';
import { FrameMonitor } from './monitor.js';
import { isToy } from './platform.js';
import { scene, paint, makeTexture, summaryTexture, imageSize } from './canvas.js';
import { captionWidth } from './fonts.js';

import { noise, prepareNoise } from './noise.js';
import { filters, prepareFilters } from './filters.js';
import { Playback } from './audio.js';
import { controls } from './controls.js';

import { Projects, snapshot } from './projects.js';
import { settings } from './settings.js';
import { openText } from './simai.js';
import { shortcuts, credits, changelog, node } from './dialogs.js';

const canvas = document.querySelector('#studio');
const app = document.querySelector('#app');
const monitor = new FrameMonitor(app, () => studio.ManagedBytes());
const audio = new Playback(notice);
const projects = new Projects(audio, notice);
const preferencesKey = isToy ? 'maieditor.preferences:' + new URL('.',location.href).pathname : 'maieditor.preferences';
let form, toy;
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
    if (name === 'profile' && toy) await toy.profile(value);
    else if (name === 'cloud' && toy) await toy.showCloud();
    else if (name === 'share' && toy) toy.share();
    else if (name === 'fullscreen' && toy?.abilities.has('setContainerMode')) await toy.mode();
    else if (name === 'fullscreen') {
        if (document.fullscreenElement) await document.exitFullscreen();
        else if (document.documentElement.requestFullscreen) {
            await document.documentElement.requestFullscreen();
            if (navigator.maxTouchPoints) await screen.orientation?.lock?.('landscape').catch(() => {});
        } else notice('当前容器不支持全屏，请旋转设备或使用双指缩放');
    } else if (name === 'bpm') {
        if (!audio.assets.wave) throw Error('请先加载音乐');
        studio.Estimate(new Uint8Array(audio.assets.wave.frames.buffer));
    } else if (name === 'text') {
        openText(JSON.parse(value), {
            restore: projects.raw,
            recover: raw => projects.rawChanged(raw),
            save: () => projects.handle('save', !isToy && snapshot().reviewing ? 'review' : 'current')
        });
    } else if (name === 'settings') settings(audio, value);
    else if (name === 'shortcuts') shortcuts(JSON.parse(value));
    else if (name === 'credits') await credits();
    else if (name === 'changelog') changelog(JSON.parse(value));
    else if (name === 'exit') {
        if (toy?.abilities.has('closeBrowser')) await toy.sdk.closeBrowser();
        else if (document.fullscreenElement) await document.exitFullscreen();
        else notice('可以关闭当前标签页退出编辑器');
    } else await projects.handle(name, value);
    refresh();
}
let scriptPane, destroyScript, scriptFocus;
function layoutScript() {
    if (!scriptPane || scriptPane.hidden) return;
    const x = canvas.clientWidth * scene.zoom / scene.w, y = canvas.clientHeight * scene.zoom / scene.h;
    scriptPane.style.width = Math.floor(scene.w / 2) + 'px';
    scriptPane.style.height = (scene.h - 250) + 'px';
    scriptPane.style.transform = 'translate(' + scene.x + 'px,' + (scene.y + y * 200) + 'px) scale(' + x + ',' + y + ')';
}
function openScript(value) {
    destroyScript?.();
    scriptPane = destroyScript = scriptFocus = undefined;
    if (!value) return;
    const request = JSON.parse(value);
    const dialog = scriptPane = node('aside', '', 'sheet code simai-pane');
    const head = node('header'), info = node('span'), status = node('span'), body = node('section'), foot = node('footer');
    head.append(node('strong', 'Simai    /    ' + request.data.difficulty), info);
    status.role = 'status';
    foot.append(status);
    dialog.append(head, body, foot);
    app.append(dialog);
    layoutScript();
    destroyScript = openText(request, { pane: { body, dialog, info, status, foot }, refresh, unlock: () => audio.unlock() });
}
function signal(name, value) {
    if (name === 'script-pane') queueMicrotask(() => openScript(value));
    else if (name === 'script-hide') queueMicrotask(() => {
        if (!scriptPane) return;
        if (value === '1') scriptFocus = scriptPane.contains(document.activeElement) ? document.activeElement : null;
        scriptPane.hidden = value === '1';
        layoutScript();
        if (!scriptPane.hidden) scriptFocus?.focus({ preventScroll: true });
    });
    else if (name === 'script-saved') queueMicrotask(() => scriptPane?.dispatchEvent(new Event('saved')));
    else if (name === 'playing') audio.update(value === '1');
    else if (name === 'seek') audio.update(audio.running, Number(value));
    else if (name === 'rate') audio.update(audio.running, audio.time, Number(value));
    else if (name === 'noise-init') queueMicrotask(() => { prepareNoise(studio); refresh(); });
    else if (name === 'filters-init') queueMicrotask(() => { prepareFilters(studio, value === 'glass'); refresh(); });
    else if (name === 'cues') audio.setCues(JSON.parse(value));
    else if (name === 'fields') queueMicrotask(() => fields(JSON.parse(value)));
    else if (name === 'preferences') {
        const preferences = JSON.parse(value);
        audio.configure(preferences);
        monitor.configure(preferences.PerformanceMonitor);
        toy?.changed(value);
        try { localStorage.setItem(preferencesKey, value); } catch { notice('设置仅在本次打开期间有效'); }
    }
    else if (name === 'background') {
        audio.select(value);
        if (projects.item) {
            projects.item.selected = value;
            if (!value) {
                delete projects.media.video;
                delete projects.media.background;
            }
        }
    }
    else if (name === 'sound') {
        const { name, until } = JSON.parse(value);
        audio.sound(name, until);
    } else queueMicrotask(() => action(name, value).catch(error => {
        if (error.name !== 'AbortError') notice(error.message);
    }));
}
let paintTime = 0;
function drawScene(data, names, width, height, moving, fieldScale) {
    if (moving) scene.redraw = true;
    const inputs = form && document.querySelector('#inputs');
    if (inputs) {
        inputs.style.transformOrigin = (scene.x + canvas.clientWidth * scene.zoom / 2) + 'px ' +
            (scene.y + canvas.clientHeight * scene.zoom / 2) + 'px';
        inputs.style.transform = fieldScale === 1 ? '' : 'scale(' + fieldScale + ')';
    }
    if (monitor.mode !== 2) return paint(data, names, width, height);
    const start = performance.now();
    paint(data, names, width, height);
    paintTime += performance.now() - start;
}
function draw() {
    if (!canvas.clientWidth || !canvas.clientHeight) return;
    const start = monitor.mode ? performance.now() : 0;
    paintTime = 0;
    audio.tick();
    scene.redraw = false;
    studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, audio.time, audio.running);
    layoutScript();
    if (start && monitor.mode) monitor.sample(performance.now() - start, paintTime);
}
function refresh() { scene.redraw = true; }
export async function start() {
    connect({ paint: drawScene, imageSize, makeTexture, summaryTexture, signal, noise, captionWidth, filters,
        syncMedia: (...args) => audio.alpha.sync(...args) });
    let pref = '';
    try { pref = localStorage.getItem(preferencesKey) || ''; } catch { }
    try { studio.Initialise(pref, isToy); }
    catch { studio.Initialise('', isToy); notice('设置读取失败，已载入默认设置'); }
    const motion = matchMedia('(prefers-reduced-motion: reduce)');
    const syncMotion = () => { studio.ReduceMotion(motion.matches); refresh(); };
    motion.addEventListener('change', syncMotion);
    syncMotion();
    new ResizeObserver(() => {
        app.style.setProperty('--scale', Math.min(canvas.clientWidth/1440, canvas.clientHeight/982));
        refresh();
    }).observe(app);
    app.addEventListener('close', refresh, true);
    await projects.start();
    if (isToy) {
        const { Toy } = await import('./toy/index.js');
        toy = new Toy(window.toy, projects, notice);
        const startup = toy.start().catch(() => notice('Toy 初始化失败，可继续在本机编辑'));
        // 首次能力探测较慢时，已开启同步的本机项目也不能漏掉保存。
        const pending = (...args) => {
            startup.then(() => { if (projects.afterSave !== pending) projects.afterSave(...args); });
        };
        projects.afterSave = pending;
    }
    controls(canvas, audio, refresh, () => { if (form) fields({ ...form, focus: -1 }); });
    document.addEventListener('visibilitychange', () => {
        if (monitor.mode && !document.hidden) monitor.reset(performance.now());
    });
    draw();
    let last = 0;
    function tick(now) {
        if (monitor.mode) monitor.tick(now);
        if (scene.redraw || audio.running || now - last > 100) {
            draw();
            last = now;
        }
        requestAnimationFrame(tick);
    }
    requestAnimationFrame(tick);
}
