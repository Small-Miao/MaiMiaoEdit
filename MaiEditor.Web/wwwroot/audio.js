import { tr } from './locale.js';
import { scene } from './canvas.js';
import { AlphaMedia, prepareAlpha } from './alpha-media.js';
import { analyseWaveform } from './waveform.js';

export const names = ['answer', 'break_slide_start', 'break_slide', 'break', 'clock', 'hanabi', 'judge_break_slide',
    'judge_break', 'judge_ex', 'judge', 'slide', 'touch', 'touchHold_riser', 'track_start', 'all_perfect'];
const clamp = (v, to = 1) => Math.max(0, Math.min(v, to));

// 与 BpmAnalyzer.Frame 对应。每 5 毫秒取左右声道的较大峰值，并保留高低频起音。
function analyse(buffer) {
    const { sampleRate, length } = buffer, step = sampleRate * .005;
    const count = Math.ceil(length / step);
    const frames = new Float32Array(count * 3);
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
            frames[i*3] = Math.max(frames[i*3], clamp(p));
            frames[i*3+1] = Math.max(frames[i*3+1], b);
            frames[i*3+2] = Math.max(frames[i*3+2], t);
        }
    }
    return frames;
}

export class Playback {
    context;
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
        this.music.connect(this.master).connect(context.destination);
        this.configure(this.settings);
        return context;
    }
    unlock() {
        if (!window.AudioContext) return;
        const context = this.init();
        if (context.state !== 'running') context.resume().catch(() => this.notice(tr('请点击页面后再播放')));
    }
    configure(settings) {
        this.settings = settings;
        if (!this.context) return;
        this.master.gain.value = settings.Muted ? 0 : clamp(settings.Master);
        this.music.gain.value = clamp(settings.Volume);
        for (const { name, gain } of this.voices) gain.gain.value = this.gain(name);
    }
    gain(name) { return clamp(this.settings.Sfx * (this.settings.Volumes[name] ?? 1)); }
    sample(name) {
        if (!names.includes(name)) return;
        if (!this.samples.has(name)) {
            const task = fetch('./SFX/' + name + '.wav')
                .then(r => r.arrayBuffer()).then(b => this.init().decodeAudioData(b))
                .catch(() => { this.samples.delete(name); this.notice(tr('音效加载失败 ') + name); });
            this.samples.set(name, task);
        }
        return this.samples.get(name);
    }
    async sound(name, until = 0, when = 0, audition = false) {
        const downbeat = name === 'clock-downbeat';
        if (downbeat) name = 'clock';
        const version = this.generation;
        const buffer = await this.sample(name);
        if (!buffer || version !== this.generation) return;
        const ctx = this.context;
        if (when && when < ctx.currentTime - .25) return;
        const source = ctx.createBufferSource(), gain = ctx.createGain();
        const voice = { source, name, gain };
        gain.gain.value = this.gain(name);
        source.buffer = buffer;
        // 重拍只提高音高，继续遵守 clock 分轨音量。
        if (downbeat) source.playbackRate.value = 1.25;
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
        if (running && !this.running) this.notice(tr('此浏览器不支持 Web Audio，无法试听'));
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
        const enable = kind === 'both' || kind === 'video';
        const resume = enable && !this.showVideo;
        this.showVideo = enable;
        this.showPicture = kind === 'both' || kind === 'background';
        if (!enable) this.assets.video?.pause();
        this.syncVideo(resume);
    }
    refreshMedia() {
        const { video, background } = this.assets;
        // 同步始终跟随视频本身。首帧未就绪、跳转或解码失败时，主背景只绘制底图。
        const ready = this.showVideo && video && !video.error && !video.seeking &&
            video.readyState >= HTMLMediaElement.HAVE_CURRENT_DATA && video.videoWidth > 0 &&
            (!this.running || video.ended || video.readyState >= HTMLMediaElement.HAVE_FUTURE_DATA);
        const media = ready ? video : this.showPicture && background ? background : null;
        if (scene.media !== media) {
            scene.media = media;
            scene.redraw = true;
        }
        if (video?.error && this.failedVideo !== video) {
            this.failedVideo = video;
            this.notice(media ? tr('PV 无法解码，已显示 BG 并保留视频文件') : tr('PV 无法解码，已保留视频文件'));
        }
    }
    syncVideo(force) {
        const video = this.assets.video;
        if (!this.showVideo || !video || video.error || !video.readyState || !video.duration)
            return this.refreshMedia();
        const seconds = clamp(this.time / 1000, video.duration);
        if ((force || !video.seeking) && Math.abs(video.currentTime - seconds) > (force ? .0001 : .095))
            video.currentTime = seconds;
        if (video.playbackRate !== this.rate) video.playbackRate = this.rate;
        if (!this.running || seconds >= video.duration) video.pause();
        else if (video.paused && this.resuming !== video) {
            this.resuming = video;
            video.play().catch(e => {
                if (this.assets.video === video && this.showVideo && e.name === 'NotAllowedError')
                    this.notice(tr('请轻触页面后播放视频'));
            }).finally(() => { if (this.resuming === video) this.resuming = null; });
        }
        this.refreshMedia();
    }
    async prepareBackdrop(kind, file) {
        if (kind === 'background') {
            const image = new Image();
            image.src = URL.createObjectURL(file);
            try {
                await image.decode().catch(() => { throw Error(tr('无法解码背景图片')); });
                if (Math.max(image.width, image.height) > 16384) throw Error(tr('背景图片尺寸过大'));
                return image;
            } catch (e) { URL.revokeObjectURL(image.src); throw e; }
        }
        const v = document.createElement('video');
        v.muted = true;
        v.playsInline = true;
        v.preload = 'auto';
        v.onloadedmetadata = () => { if (this.assets.video === v) this.syncVideo(true); };
        v.onloadeddata = v.oncanplay = v.onseeking = v.onseeked = v.onwaiting = v.onerror = () => {
            if (this.assets.video !== v) return;
            this.refreshMedia();
            scene.redraw = true;
        };
        // PV 解码与打开工程分离，不能因为浏览器不支持某种编码而丢弃音乐或 BG。
        v.src = URL.createObjectURL(file);
        return v;
    }
    replaceBackdrop(kind, media, files) {
        this.dispose({ [kind]: this.assets[kind] });
        this.assets[kind] = media;
        this.assets.files = files;
    }
    async prepare(files, decoded) {
        const next = { files };
        try {
            if (files.music) {
                if (files.music === this.assets.files?.music) {
                    next.track = this.assets.track;
                    next.wave = this.assets.wave;
                } else {
                    try { next.track = decoded ?? await this.init().decodeAudioData(await files.music.arrayBuffer()); }
                    catch { throw Error(tr('无法解码音乐，请选择浏览器支持的音频文件')); }
                    next.wave = { frames:analyse(next.track), graph:await analyseWaveform(next.track) };
                }
            }
            if (files.background) {
                try { next.background = await this.prepareBackdrop('background', files.background); }
                catch (error) { this.notice(error.message + tr('，已保留原文件')); }
            }
            if (files.video) next.video = await this.prepareBackdrop('video', files.video);
            if (files.alpha?.length) next.alpha = await prepareAlpha(files.alpha, this.alpha.assets);
            return next;
        } catch (error) { this.dispose(next); throw error; }
    }
    dispose(assets) {
        const v = assets.video;
        if (v) {
            v.onloadedmetadata = v.onloadeddata = v.oncanplay = v.onseeking = v.onseeked = v.onwaiting = v.onerror = null;
            if (this.failedVideo === v) this.failedVideo = null;
            v.pause();
            URL.revokeObjectURL(v.src);
            v.removeAttribute('src');
            v.load();
        }
        if (assets.background) URL.revokeObjectURL(assets.background.src);
    }
    install(next, position) {
        this.update(false, position);
        this.dispose(this.assets);
        this.assets = next;
        this.showVideo = this.showPicture = false;
        this.alpha.install(next.alpha);
        scene.wave = next.wave?.graph;
        scene.track = next.track;
        scene.duration = this.duration;
        scene.media = null;
    }
}
