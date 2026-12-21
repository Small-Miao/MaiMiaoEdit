import { scene } from './canvas.js';
import { AlphaMedia, prepareAlpha } from './alpha-media.js';

export const names = ['answer', 'break_slide_start', 'break_slide', 'break', 'clock', 'hanabi', 'judge_break_slide',
    'judge_break', 'judge_ex', 'judge', 'slide', 'touch', 'touchHold_riser', 'track_start', 'all_perfect'];
const clamp = (v, to = 1) => Math.max(0, Math.min(v, to));

// 与 BpmAnalyzer.Frame 对应。每 5 毫秒取左右声道的较大峰值，并保留高低频起音。
function analyse(buffer) {
    const { sampleRate, length } = buffer, step = sampleRate * .005;
    const count = Math.ceil(length / step);
    const frames = new Float32Array(count * 3), peaks = new Float32Array(count);
    const low = 1 - Math.exp(-2 * Math.PI * 150 / sampleRate);
    const high = 1 - Math.exp(-2 * Math.PI * 4000 / sampleRate);
    for (let c = 0; c < Math.min(buffer.numberOfChannels, 2); c++) {
        const samples = buffer.getChannelData(c);
        let bass = 0, mid = 0, j = 0;
        for (let i = 0; i < count; ++i) {
            let p = 0, b = 0, t = 0;
            for (const end = Math.min(length, Math.round((i+1)*step)); j < end; j++) {
                const v = samples[j];
                bass += (v - bass) * low;
                mid += (v - mid) * high;
                p = Math.max(p, Math.abs(v));
                b = Math.max(b, Math.abs(bass));
                t = Math.max(t, Math.abs(v - mid));
            }
            peaks[i] = frames[i*3] = Math.max(peaks[i], clamp(p));
            frames[i*3+1] = Math.max(frames[i*3+1], b);
            frames[i*3+2] = Math.max(frames[i*3+2], t);
        }
    }
    return { peaks, frames };
}

export class Playback {
    context;
    silent = document.querySelector('meta[name="maieditor-debug"]')?.content === 'silent';
    position = 0;
    started = 0;
    rate = 1;
    running = false;
    schedule = { duration: 30000, events: [], offset: 0 };
    settings = { Volume: .7, Master: 1, Sfx: .65, Volumes: {} };
    samples = new Map();
    voices = new Set();
    generation = 0;
    assets = {};
    index = 0;
    constructor(notice) {
        this.notice = notice;
        this.alpha = new AlphaMedia(this);
    }
    get time() {
        const delta = this.running ? (this.context.currentTime - this.started) * this.rate * 1000 : 0;
        return clamp(this.position + delta, this.schedule.duration);
    }
    get duration() { return (this.assets.track?.duration || 0) * 1000; }
    init() {
        if (this.context) return this.context;
        const context = new AudioContext({ latencyHint: 'interactive' });
        this.context = context;
        this.master = context.createGain();
        this.music = context.createGain();
        this.music.connect(this.master);
        // 调试时保留播放时钟、波形和音轨同步，整个混音图不接扬声器。
        if (!this.silent) this.master.connect(context.destination);
        this.configure(this.settings);
        return context;
    }
    unlock() {
        if (!window.AudioContext) return;
        const context = this.init();
        if (context.state !== 'running') context.resume().catch(() => this.notice('请点击页面后再播放'));
    }
    configure(settings) {
        this.settings = settings;
        if (!this.context) return;
        this.master.gain.value = this.silent || settings.Muted ? 0 : clamp(settings.Master);
        this.music.gain.value = clamp(settings.Volume);
        for (const { name, gain } of this.voices) gain.gain.value = this.gain(name);
    }
    gain(name) { return clamp(this.settings.Sfx * (this.settings.Volumes[name] ?? 1)); }
    sample(name) {
        if (!names.includes(name)) return;
        if (!this.samples.has(name)) {
            const task = fetch('./SFX/' + name + '.wav')
                .then(r => r.arrayBuffer()).then(b => this.init().decodeAudioData(b))
                .catch(() => { this.samples.delete(name); this.notice('音效加载失败 ' + name); });
            this.samples.set(name, task);
        }
        return this.samples.get(name);
    }
    async sound(name, until = 0, when = 0, audition = false) {
        if (this.silent) return;
        const version = this.generation;
        const buffer = await this.sample(name);
        if (!buffer || version !== this.generation) return;
        const ctx = this.context;
        if (when && when < ctx.currentTime - .25) return;
        const source = ctx.createBufferSource(), gain = ctx.createGain();
        const voice = { source, name, gain };
        gain.gain.value = this.gain(name);
        source.buffer = buffer;
        source.connect(gain).connect(this.master);
        this.voices.add(voice);
        source.onended = () => { gain.disconnect(); this.voices.delete(voice); };
        source.start(Math.max(ctx.currentTime, when));
        if (until > 0) source.stop(ctx.currentTime + Math.max(0, until - this.time + this.schedule.offset) / this.rate / 1000);
        if (audition) source.stop(ctx.currentTime + 2);
    }
    stopVoices() {
        this.generation++;
        for (const { source } of this.voices) source.stop();
        this.voices.clear();
    }
    setCues(schedule) {
        this.schedule = schedule;
        if (this.running) this.resetCues();
    }
    resetCues() {
        this.stopVoices();
        const { events, offset } = this.schedule;
        if (this.silent) { this.index = events.length; return; }
        const start = this.time - offset - .1;
        this.index = 0;
        while (this.index < events.length && events[this.index].Time < start) {
            const cue = events[this.index++];
            if (cue.Until > start && cue.Name === 'touchHold_riser') this.sound(cue.Name, cue.Until);
        }
        for (const name of new Set(events.map(e => e.Name))) this.sample(name);
        this.tick();
    }
    update(running, position = this.time, rate = this.rate) {
        this.alpha.stop();
        this.source?.stop();
        this.source = null;
        this.stopVoices();
        this.position = clamp(position, this.schedule.duration);
        this.running = running && !!window.AudioContext;
        this.rate = rate;
        if (running && !this.running) this.notice('此浏览器不支持 Web Audio，无法试听');
        if (this.running) {
            const ctx = this.init();
            this.started = ctx.currentTime;
            if (this.assets.track && position < this.duration) {
                const src = this.source = ctx.createBufferSource();
                src.buffer = this.assets.track;
                src.playbackRate.value = rate;
                src.connect(this.music);
                src.start(this.started, this.position / 1000);
            }
            this.resetCues();
        }
        this.syncVideo(true);
        scene.redraw = true;
    }
    tick() {
        if (!this.running) return;
        const { offset, events, duration } = this.schedule;
        const now = this.time;
        if (now >= duration) { this.update(false, duration); return; }
        // 用 AudioContext 的时钟预排，绘制帧率不参与计算音符间距。
        const until = now - offset + 100 * this.rate;
        while (this.index < events.length && events[this.index].Time <= until) {
            const cue = events[this.index++];
            if (cue.Time < now - offset - 250) continue;
            this.sound(cue.Name, cue.Until, this.started + (cue.Time + offset - this.position) / this.rate / 1000);
        }
        this.syncVideo(false);
    }
    select(kind) {
        if (scene.media instanceof HTMLVideoElement) scene.media.pause();
        scene.media = this.assets[kind] || null;
        this.syncVideo(true);
    }
    syncVideo(force) {
        const video = scene.media;
        if (!(video instanceof HTMLVideoElement)) return;
        const seconds = clamp(this.time / 1000, video.duration);
        if (force || Math.abs(video.currentTime - seconds) > .095) video.currentTime = seconds;
        if (video.playbackRate !== this.rate) video.playbackRate = this.rate;
        if (!this.running || seconds >= video.duration) video.pause();
        else if (video.paused && !this.resuming) {
            this.resuming = true;
            video.play().catch(() => this.notice('请轻触页面后播放视频')).finally(() => { this.resuming = false; });
        }
    }
    async prepare(files) {
        const next = { files };
        try {
            if (files.music) {
                if (files.music === this.assets.files?.music) {
                    next.track = this.assets.track;
                    next.wave = this.assets.wave;
                } else {
                    try { next.track = await this.init().decodeAudioData(await files.music.arrayBuffer()); }
                    catch { throw Error('无法解码音乐，请选择浏览器支持的音频文件'); }
                    next.wave = analyse(next.track);
                }
            }
            if (files.background) {
                const img = next.background = new Image();
                img.src = URL.createObjectURL(files.background);
                try { await img.decode(); } catch { throw Error('无法解码背景图片'); }
                if (Math.max(img.width, img.height) > 16384) throw Error('背景图片尺寸过大');
            }
            if (files.video) {
                const v = next.video = document.createElement('video');
                v.muted = true;
                v.playsInline = true;
                v.preload = 'auto';
                v.onseeked = () => { scene.redraw = true; };
                await new Promise((resolve, reject) => {
                    const timeout = setTimeout(() => reject(Error('视频加载超时')), 20000);
                    v.onloadedmetadata = () => { clearTimeout(timeout); resolve(); };
                    v.onerror = () => { clearTimeout(timeout); reject(Error('无法解码视频，请更换视频或只加载谱面')); };
                    v.src = URL.createObjectURL(files.video);
                });
            }
            if (files.alpha?.length) next.alpha = await prepareAlpha(files.alpha, this.alpha.assets);
            return next;
        } catch (error) { this.dispose(next); throw error; }
    }
    dispose(assets) {
        assets.video?.pause();
        for (const media of [assets.video, assets.background]) if (media) URL.revokeObjectURL(media.src);
    }
    install(next, position) {
        this.update(false, position);
        this.dispose(this.assets);
        this.assets = next;
        this.alpha.install(next.alpha);
        scene.wave = next.wave?.peaks;
        scene.duration = this.duration;
        scene.media = null;
    }
}
