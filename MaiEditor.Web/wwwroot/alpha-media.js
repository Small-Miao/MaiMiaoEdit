import { tr, format } from './locale.js';
import { studio } from './core.js';
import { scene, setAlphaImages } from './canvas.js';
import { captionFonts } from './fonts.js';
import { assetKey, alphaTypes, appendAsset } from './alpha-files.js';

const redraw = () => { scene.redraw = true; };
let fontId = 0;

// 属性面板主动换片时先等首帧，失败或取消不替换原文。打开曲包时仍然按时间线懒加载。
export async function checkClip(kind, file) {
    if (kind !== 'audio' && !file.name.toLowerCase().endsWith('.mp4')) return;
    const clip = document.createElement(kind === 'audio' ? 'audio' : 'video');
    clip.muted = true;
    clip.preload = 'auto';
    const url = URL.createObjectURL(file);
    let timer;
    try {
        await new Promise((resolve, reject) => {
            timer = setTimeout(() => reject(Error(tr('读取附加素材超时，原事件未更改'))), 15000);
            clip.onloadeddata = resolve;
            clip.onerror = () => reject(Error(tr('无法解码附加素材，原事件未更改')));
            clip.src = url;
        });
    } finally {
        clearTimeout(timer);
        clip.onloadeddata = clip.onerror = null;
        clip.removeAttribute('src');
        clip.load();
        URL.revokeObjectURL(url);
    }
}

async function decodeImage(file) {
    // 不接受改扩展名的 SVG 或网页。解码后即释放 Blob 地址。
    const signature = new Uint8Array(await file.slice(0, 8).arrayBuffer());
    const png = [137,80,78,71,13,10,26,10].every((v,i) => signature[i] === v);
    const jpeg = signature[0] === 255 && signature[1] === 216 && signature[2] === 255;
    if (!png && !jpeg) throw Error(tr('不支持的图片格式'));
    const image = new Image();
    image.src = URL.createObjectURL(file);
    try {
        await image.decode();
        if (Math.max(image.naturalWidth, image.naturalHeight) > 4096) throw Error(tr('图片边长超过 4096 像素'));
        return image;
    } finally { URL.revokeObjectURL(image.src); }
}

export async function prepareAlpha(entries, cache) {
    const files = new Map(), images = new Map(), fonts = new Map(), failed = new Set();
    let pixels = 0, verified = [];
    for (const { path, file } of entries || []) {
        const key = assetKey(path);
        try {
            verified = appendAsset(verified, path, file);
            const reuse = cache?.files.get(key) === file;
            if (alphaTypes.image.some(ext => key.endsWith(ext))) {
                const image = reuse && cache.images.get(key) || await decodeImage(file);
                const size = image.naturalWidth * image.naturalHeight;
                if (pixels + size > 48 * 1024 * 1024) throw Error(tr('图片像素合计超过限制'));
                pixels += size;
                images.set(key, image);
            } else if (alphaTypes.font.some(ext => key.endsWith(ext))) {
                const face = reuse && cache.fonts.get(key) ||
                    await new FontFace('MaiLocal' + ++fontId, await file.arrayBuffer()).load();
                fonts.set(key, face);
            }
            files.set(key, file);
        } catch { failed.add(key); }
    }
    return { files, images, fonts, failed };
}

// 每层独立保存解码位置。同一路径在切换前后可能有不同的起点。
class Overlay {
    constructor(owner) { this.owner = owner; }
    reset() {
        const video = this.video;
        if (video) {
            video.onloadeddata = video.onseeked = video.onerror = null;
            video.pause();
            URL.revokeObjectURL(video.src);
            video.removeAttribute('src');
            video.load();
        }
        this.video = this.image = null;
        this.key = '';
        this.blocked = this.starting = false;
    }
    open(key) {
        this.reset();
        this.key = key;
        const { images, files } = this.owner.assets;
        if (images.has(key)) { this.image = images.get(key); return; }
        if (!key.endsWith('.mp4') || !files.has(key)) return;
        const video = this.video = document.createElement('video');
        video.muted = true;
        video.playsInline = true;
        video.preload = 'auto';
        video.onloadeddata = video.onseeked = redraw;
        video.onerror = () => this.owner.warn(key, tr('Alpha 视频无法解码'));
        video.src = URL.createObjectURL(files.get(key));
    }
    sync(key, ms) {
        if (this.key !== key) this.open(key);
        if (this.image) return this.image;
        const video = this.video, target = ms / 1000;
        if (!video || video.error || !video.readyState) return null;
        if (target >= video.duration) { video.pause(); return null; }
        const { running, rate } = this.owner.playback;
        if (!video.seeking && Math.abs(video.currentTime - target) > (running ? .095 : .002))
            video.currentTime = target;
        if (video.playbackRate !== rate) video.playbackRate = rate;
        if (!running) video.pause();
        else if (video.paused && !this.starting && !this.blocked) {
            this.starting = true;
            video.play().catch(error => {
                if (this.video !== video || error.name === 'AbortError') return;
                this.blocked = true;
                this.owner.warn(key, tr('无法播放 Alpha 视频，请检查浏览器支持的编码'));
            }).finally(() => { if (this.video === video) this.starting = false; });
        }
        return video.readyState >= 2 ? video : null;
    }
}

export class AlphaMedia {
    constructor(playback) {
        this.playback = playback;
        this.layers = [new Overlay(this), new Overlay(this)];
        this.warnings = new Set();
    }
    warn(key, reason) {
        if (this.warnings.has(key)) return;
        this.warnings.add(key);
        this.playback.notice(reason + '  ' + key);
    }
    install(assets) {
        this.stop();
        this.sound = null;
        this.warnings.clear();
        for (const layer of this.layers) layer.reset();
        scene.overlays = [null, null];
        if (this.assets) for (const face of this.assets.fonts.values()) document.fonts.delete(face);
        captionFonts.clear();
        this.assets = assets;
        const images = assets?.images || new Map();
        setAlphaImages([...images.values()]);
        studio.SetAlphaImages([...images.keys()], Int32Array.from(
            [...images.values()].flatMap(image => [image.naturalWidth, image.naturalHeight])));
        if (!assets) return;
        for (const [key, face] of assets.fonts) {
            document.fonts.add(face);
            captionFonts.set(key, face.family);
            if (key === 'allerta-regular.ttf') captionFonts.set('allerta', face.family);
            if (key === 'notosanssc-vf.ttf') captionFonts.set('notosanssc', face.family);
        }
        if (assets.failed.size) this.playback.notice(format('有 {0} 个 Alpha 素材无法解码或超过大小限制', assets.failed.size));
        redraw();
    }
    stop() {
        for (const layer of this.layers) {
            layer.video?.pause();
            layer.blocked = false;
        }
        this.stopSource();
    }
    stopSource() {
        if (!this.source) return;
        this.source.stop();
        this.source.disconnect();
        this.source = null;
    }
    async decode() {
        // 快速回拖经过多条音轨时，最多保留一个解码任务，完成后只跟进最后一次定位。
        if (this.decoding || !window.AudioContext) return;
        this.decoding = true;
        try {
            while (this.sound?.key && !this.sound.buffer) {
                const sound = this.sound, file = this.assets.files.get(sound.key);
                if (!file || !alphaTypes.audio.some(ext => sound.key.endsWith(ext))) break;
                try {
                    const data = await file.arrayBuffer();
                    if (sound !== this.sound) continue;
                    const buffer = await this.playback.init().decodeAudioData(data);
                    if (sound === this.sound) { sound.buffer = buffer; redraw(); }
                } catch {
                    if (sound !== this.sound) continue;
                    this.warn(sound.key, tr('Alpha 附加音轨无法解码'));
                    break;
                }
            }
        } finally { this.decoding = false; }
    }
    syncAudio(key, ms) {
        if (key !== this.sound?.key) {
            this.stopSource();
            this.sound = { key };
            if (key) this.decode();
        }
        const { running, context, rate, music } = this.playback;
        const { buffer } = this.sound;
        const target = ms / 1000;
        if (!running || !buffer || target >= buffer.duration) { this.stopSource(); return; }
        const now = context.currentTime;
        if (this.source && Math.abs((now - this.started) * rate - target) <= .065) return;
        this.stopSource();
        const source = this.source = context.createBufferSource();
        source.buffer = buffer;
        source.playbackRate.value = rate;
        source.connect(music);
        this.started = now - target / rate;
        source.start(now, target);
    }
    sync(audio, at, previous, before, overlay, after) {
        if (!this.assets) return 0;
        this.syncAudio(assetKey(audio), at);
        const a = assetKey(previous), b = assetKey(overlay);
        if (a !== b && (a && this.layers[1].key === a || b && this.layers[0].key === b))
            this.layers.reverse();
        const values = scene.overlays;
        values[0] = this.layers[0].sync(a, before);
        values[1] = this.layers[1].sync(b, after);
        return (values[0] ? 1 : 0) | (values[1] ? 2 : 0);
    }
}
