import { drawNoise } from './noise.js';
import { beginFilters, endFilters } from './filters.js';
import { firework, shadePixels } from './note-color.js';
import { drawCaption, drawLabel } from './fonts.js';

const canvas = document.querySelector('#studio');
const mainContext = canvas.getContext('2d', { alpha: false });
let capture;
export function previewSurface(render) {
    const target = surface(1,1);
    capture = target;
    try {
        render();
        if (target.width < 2) throw Error('无法生成预览');
        return target;
    } finally { capture = null; scene.redraw = true; }
}
const images = new Map(), shades = new Map();
const catalog = await fetch('./skins.json').then(r => r.json());
const tau = Math.PI * 2;
export const scene = { w: 1440, h: 980, zoom: 1, x: 0, y: 0, media: null, wave: null, duration: 1, redraw: true };
export const imageSize = name => catalog[name] ?? 0;

let localImages = [];
export function setAlphaImages(next) {
    localImages = next;
    for (const [key, item] of shades) if (key.startsWith('alpha:')) {
        cachedPixels -= item.width * item.height;
        shades.delete(key);
    }
    for (const key of images.keys()) if (key.startsWith('review-edge/alpha:')) images.delete(key);
}
function load(name) {
    if (name.startsWith('alpha:')) return localImages[Number(name.slice(6))];
    if (name.startsWith('review-edge/') && !images.has(name)) {
        const mask = load(name.slice(12));
        if (!mask) return null;
        const tile = surface(mask.width+10,mask.height+10);
        const g = tile.getContext('2d');
        for (let i = 0; i < 32; i++) {
            const a = i*tau/32;
            g.drawImage(mask,5+5*Math.cos(a),5+5*Math.sin(a));
        }
        g.globalCompositeOperation = 'destination-out';
        g.drawImage(mask,5,5);
        images.set(name, tile);
    }
    if (!images.has(name)) {
        const img = new Image();
        img.onload = () => { scene.redraw = true; };
        img.src = './' + name;
        images.set(name, img);
    }
    const img = images.get(name);
    return img instanceof HTMLImageElement && !img.naturalWidth ? null : img;
}
function surface(w, h) {
    const result = document.createElement('canvas');
    result.width = w;
    result.height = h;
    return result;
}
function glyph(g, kind) {
    g.fillStyle = g.strokeStyle = '#fff';
    g.lineWidth = 7;
    g.lineJoin = 'round';
    g.beginPath();
    if (kind === 'tap') g.arc(48, 48, 37, 0, tau);
    else {
        const n = kind === 'star' ? 10 : 6;
        for (let i = 0; i < n; ++i) {
            const a = tau * i / n, r = n === 10 && i % 2 ? 23 : 40;
            g.lineTo(48 + r * Math.sin(a), 48 - r * Math.cos(a));
        }
        g.closePath();
    }
    g.stroke();
    g.fill();
    g.globalCompositeOperation = 'destination-out';
    g.beginPath();
    if (kind === 'hold') g.rect(25, 42, 46, 12);
    else g.arc(48, 48, kind === 'star' ? 10 : 25, 0, tau);
    g.fill();
}
// 共用桌面端的两行逐像素投影。保留最近一份全曲标记，移动播放头无需重新采样。
export function summaryTexture(pixels) {
    const width = pixels.length / 2, tile = surface(width, 2);
    const ctx = tile.getContext('2d');
    for (let i = 0; i < pixels.length; i++) {
        if (!pixels[i]) continue;
        ctx.fillStyle = '#' + pixels[i];
        ctx.fillRect(i % width, i < width ? 0 : 1, 1, 1);
    }
    images.set('summary-ticks', tile);
}

export function makeTexture(name, w, h, json) {
    const img = surface(w, h);
    images.set(name, img);
    const g = img.getContext('2d');
    for (const [op, color, a, b, c, d] of JSON.parse(json)) {
        if (op === 'glyph') { glyph(g, color); continue; }
        if (op === 'translate') { g.translate(color, a); continue; }
        g.fillStyle = g.strokeStyle = color;
        if (op === 'text') {
            g.font = 'bold ' + b + 'px "Segoe UI",sans-serif';
            g.textAlign = 'center';
            g.textBaseline = 'middle';
            g.fillText(a, c, d);
        } else {
            g.beginPath();
            if (op === 'ellipse') g.ellipse(a + c/2, b + d/2, c/2, d/2, 0, 0, tau);
            else for (const { X, Y } of a) g.lineTo(X, Y);
            g.closePath();
            if (op === 'stroke') {
                g.lineWidth = b;
                g.setLineDash(c.map(n => b * n));
                g.stroke();
            } else g.fill();
        }
    }
}
let cachedPixels = 0;
function tinted(img, name, color, effect, weight) {
    const material = effect & 64;
    if (material ? !(effect & 1) && weight <= 0 : color === '#ffffff') return img;
    const key = [name, effect, color, weight].join('/');
    if (shades.has(key)) return shades.get(key);
    const s = surface(img.width, img.height);
    const g = s.getContext('2d');
    g.drawImage(img, 0, 0);
    const pixels = g.getImageData(0, 0, s.width, s.height);
    shadePixels(pixels.data, effect, parseInt(color.slice(1), 16), weight);
    g.putImageData(pixels, 0, 0);
    cachedPixels += img.width * img.height;
    while (shades.size && (shades.size >= 160 || cachedPixels > 8 * 1024 * 1024)) {
        const [oldKey, old] = shades.entries().next().value;
        cachedPixels -= old.width * old.height;
        shades.delete(oldKey);
    }
    shades.set(key, s);
    return s;
}
function drawCombo(ctx, text, x, y, width, size, color, caption) {
    ctx.save();
    ctx.font = size + 'px Minimoon';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'alphabetic';
    const metrics = ctx.measureText(text);
    const baseline = (metrics.actualBoundingBoxAscent - metrics.actualBoundingBoxDescent) / 2;
    const shade = size * (caption ? .074 : .052);
    ctx.translate(x, y);
    ctx.scale(Math.min(1, width / Math.max(1, metrics.width)), 1);
    ctx.fillStyle = '#000';
    ctx.fillText(text, shade, baseline + shade);
    ctx.strokeStyle = '#ddd';
    ctx.lineWidth = 2 * Math.max(.7, size * (caption ? .038 : .024));
    ctx.lineJoin = 'round';
    ctx.strokeText(text, 0, baseline);
    ctx.fillStyle = color;
    ctx.fillText(text, 0, baseline);
    ctx.restore();
}
// 对拍窗口直接从音频样本取两声道峰值，不把时间轴的 5 ms 采样拉伸成色块。
// 仅缓存相邻的 16 行。替换音轨时，旧缓存随 AudioBuffer 一起释放。
const comparisonRows = new WeakMap();
function comparisonWave(ctx, x, y, w, h, ms, span) {
    const { track, bands } = scene;
    if (!track || ms + span/2 <= 0 || ms - span/2 >= scene.duration) return;
    let rows = comparisonRows.get(track);
    if (!rows) comparisonRows.set(track, rows = new Map());
    const first = Math.round((ms - span/2) * track.sampleRate / 1000);
    let row = rows.get(first);
    if (!row) {
        row = surface(w * 2, Math.round(h * 2));
        const target = row.getContext('2d'), middle = row.height / 2;
        const left = track.getChannelData(0);
        const right = track.numberOfChannels > 1 ? track.getChannelData(1) : left;
        // 按毫秒取两声道的峰值并连接包络，避免逐像素柱在缩放后产生梳状空隙。
        const count = Math.ceil(span), step = span * track.sampleRate / (count * 1000);
        const bottom = new Float32Array(count);
        const colour = target.createLinearGradient(0, 0, row.width, 0);
        let at = first, priorBand = -1;
        target.beginPath();
        for (let col = 0; col < count; col++) {
            const end = first + Math.round((col + 1) * step);
            const band = Math.floor(200 * at / track.sampleRate) * 3;
            let l = 0, r = 0;
            for (; at < end; at++) {
                if (at < 0 || at >= left.length) continue;
                l = Math.max(l, Math.abs(left[at]));
                r = Math.max(r, Math.abs(right[at]));
            }
            const u = (col + .5) / count;
            if (band >= 0 && band !== priorBand && band < bands.length) {
                const peak = bands[band], low = bands[band+1], high = bands[band+2];
                colour.addColorStop(u, high > peak * .48 ? '#55b6a8' : low > peak * .48 ? '#62ffcc' : '#8ae9cf');
                priorBand = band;
            }
            target.lineTo(u * row.width, middle * (1 - Math.min(1, l)));
            bottom[col] = middle * (1 + Math.min(1, r));
        }
        for (let col = count - 1; col >= 0; col--)
            target.lineTo((col + .5) * row.width / count, bottom[col]);
        target.closePath();
        target.fillStyle = colour;
        target.fill();
        if (rows.size >= 16) rows.delete(rows.keys().next().value);
        rows.set(first, row);
    }
    ctx.drawImage(row, x, y, w, h);
}

function metronome(ctx, x, y, w, h, angle, bpm, flash) {
    ctx.save();
    ctx.translate(x + w/2, y + h);
    const trapezoid = (top, bottom, height, color) => {
        ctx.beginPath();
        ctx.moveTo(-top, -height); ctx.lineTo(top, -height);
        ctx.lineTo(bottom, 0); ctx.lineTo(-bottom, 0);
        ctx.closePath();
        ctx.fillStyle = color;
        ctx.fill();
    };
    const taper = w/2 / (h+25);
    trapezoid(25*taper, w/2, h, '#394742');
    ctx.fillStyle = '#232d29';
    ctx.fillRect(-1,-h+7,2,h*.65);
    ctx.save();
    ctx.translate(0, -23);
    ctx.rotate(angle);
    ctx.fillStyle = '#45dba8';
    ctx.fillRect(-2, -h*.8, 4, h*.8);
    if (flash > 0) {
        ctx.fillStyle = 'rgba(255,255,255,' + flash + ')';
        ctx.fillRect(-2, -h*.8, 4, h*.8);
    }
    const ratio = 1 - (1 - Math.min(1, Math.max(0, (bpm-30)/480)))**2;
    ctx.translate(0, -h*.8*(.9-.73*ratio) + 5);
    trapezoid(7.5, 5, 11, '#62ffcc');
    ctx.fillStyle = '#b2ffe6';
    ctx.fillRect(-.5,-10,1,9);
    ctx.restore();
    ctx.fillStyle = '#66ffce';
    ctx.beginPath(); ctx.arc(0, -23, 4, 0, tau); ctx.fill();
    trapezoid((h+25-32)*taper, w/2, 32, 'rgba(69,83,78,.85)');
    ctx.fillStyle = '#566a62';
    ctx.beginPath(); ctx.arc(0,-h,4,0,Math.PI); ctx.fill();
    ctx.restore();
}

function waveform(ctx, x, y, w, h, ms, zoom) {
    const { wave, duration } = scene;
    if (!wave?.length) return;
    const step = zoom * wave.length / (w * duration);
    let at = (ms - zoom / 2) * wave.length / duration;
    ctx.beginPath();
    for (let i = 0; i < w; ++i, at += step) {
        const peak = (wave[Math.floor(at)] ?? 0) * h * .47;
        ctx.rect(x + i, y + h / 2 - peak, 1.1, 2 * peak);
    }
    ctx.fill();
}
export function paint(data, names, w, h) {
    const q = new Float32Array(data.slice().buffer);
    const target = capture || canvas;
    const output = capture ? capture.getContext('2d',{alpha:false}) : mainContext;
    let ctx = output;
    if (!capture) { scene.w = w; scene.h = h; }
    const density = Math.min(2, window.devicePixelRatio || 1);
    const size = capture ? Math.min(1,1920/Math.max(w,h)) : 1;
    const width = Math.round(capture ? w*size : canvas.clientWidth * density);
    const height = Math.round(capture ? h*size : canvas.clientHeight * density);
    if (target.width !== width) target.width = width;
    if (target.height !== height) target.height = height;
    const zoom = capture ? 1 : scene.zoom;
    const factor = width / w * zoom;
    ctx.setTransform(factor, 0, 0, height / h * zoom, capture ? 0 : scene.x * density, capture ? 0 : scene.y * density);
    const icons = { 0xf001: '♫', 0xf1da: '◴', 0xf067: '+', 0xf07c: '▱', 0xf013: '⚙', 0xf11c: '⌨',
        0xf245: '➤', 0xf144: '▶', 0xf28b: 'Ⅱ', 0xf004: '♥', 0xf086: '◌', 0xf028: '◖', 0xf6a9: '×',
        0xf00e: '⊕', 0xf010: '⊖', 0xf0c2: '☁' };
    let layer;
    for (let i = 0; i < q.length; i += 20) {
        const x = q[i+1], y = q[i+2], w = q[i+3], h = q[i+4];
        const color = '#' + q[i+5].toString(16).padStart(6, '0');
        const a = q[i+7] * Math.PI / 180, v = q[i+10], detail = q[i+11], name = names[q[i+12]], effect = q[i+13];
        ctx.fillStyle = ctx.strokeStyle = color;
        ctx.globalAlpha = q[i+6];
        switch (q[i]) {
            case 0: {
                let image = name === 'pixel' ? null : load(name);
                if (name !== 'pixel' && !image) break;
                ctx.save();
                ctx.translate(x, y);
                ctx.rotate(a);
                ctx.scale(q[i+8], q[i+9]);
                if (name === 'summary-ticks') ctx.imageSmoothingEnabled = false;
                if (!image) ctx.fillRect(-w/2, -h/2, w, h);
                else {
                    if (effect === 16) {
                        ctx.beginPath();
                        ctx.moveTo(0, 0);
                        ctx.arc(0, 0, w + h, -tau/4, tau * (v - .25)); ctx.clip();
                    }
                    image = effect === 8 ? firework(image,ctx.globalAlpha,v) : tinted(image, name, color, effect, q[i+14]);
                    if (detail > 1) ctx.globalAlpha = 1 - Math.pow(1 - ctx.globalAlpha, detail);
                    ctx.drawImage(image, q[i+15], q[i+16], q[i+17], q[i+18], -w/2, -h/2, w, h);
                }
                ctx.restore();
                break;
            }
            case 1:
                if (v) { ctx.beginPath(); ctx.roundRect(x, y, w, h, v); ctx.fill(); }
                else ctx.fillRect(x, y, w, h);
                break;
            case 2:
                ctx.beginPath(); ctx.moveTo(x, y); ctx.lineTo(w, h); ctx.lineWidth = v; ctx.stroke(); break;
            case 3:
                ctx.beginPath(); ctx.arc(x, y, w, 0, tau); ctx.fill(); break;
            case 4:
                ctx.beginPath(); ctx.arc(x, y, w, a - tau/4, a - tau/4 + tau*v); ctx.lineWidth = h; ctx.stroke(); break;
            case 5:
            case 9: {
                const icon = q[i] === 9;
                if (effect === 32) {
                    ctx.save();
                    if (layer) ctx.setTransform(layer);
                    drawCombo(ctx, name, x, y, w, h, color, v);
                    ctx.restore();
                    break;
                }
                if (drawLabel(ctx, name, v, icon, color, x, y, h, detail, w,
                    Math.min(3, Math.max(1.5, Math.ceil(factor * 1.5))))) break;
                const font = '"Segoe UI", "Microsoft YaHei", sans-serif';
                ctx.font = (v ? 'bold ' : '') + (icon ? h : h * .84) + 'px ' + font;
                ctx.textAlign = detail === 2 ? 'right' : icon || detail === 1 ? 'center' : 'left';
                ctx.textBaseline = 'middle';
                ctx.fillText(icon ? icons[v] ?? '•' : name, x, y, w);
                break;
            }
            case 6:
                if (effect === 1) comparisonWave(ctx, x, y, w, h, v, detail);
                else waveform(ctx, x, y, w, h, v, detail);
                break;
            case 7: {
                const media = effect ? scene.overlays[effect-1] : scene.media;
                if (!media) break;
                const sw = media.videoWidth || media.naturalWidth, sh = media.videoHeight || media.naturalHeight;
                if (!sw || !sh) break;
                const ratio = v ? Math.max(w/sw,h/sh) : detail ? detail/sh : Math.min(w/sw,h/sh);
                ctx.drawImage(media, x+(w-sw*ratio)/2, y+(h-sh*ratio)/2, sw*ratio, sh*ratio);
                break;
            }
            case 8: {
                const gradient = ctx.createLinearGradient(0, 0, w, 0);
                gradient.addColorStop(0, color);
                gradient.addColorStop(1, '#101b19');
                ctx.fillStyle = gradient; ctx.fillRect(x, y, w, h); break;
            }
            case 10: ctx.save(); ctx.beginPath(); ctx.rect(x, y, w, h); ctx.clip(); break;
            case 11: ctx.restore(); layer = null; break;
            case 12: {
                // 预警网格已经在 C# 中投影，避免再次套用物件镜头。
                ctx.save();
                if (layer) ctx.setTransform(layer);
                drawNoise(ctx, true, x, y, w, h);
                ctx.restore();
                break;
            }
            case 13: drawNoise(ctx, false, x, y, w, h); break;
            case 14:
                layer = ctx.getTransform();
                ctx.save();
                ctx.transform(x, y, w, h, v, detail);
                break;
            case 15: {
                const cx = q[i+8], cy = q[i+9], outer = q[i+14];
                const edge = 1 / Math.max(.01, factor);
                if (outer === detail) ctx.fillStyle = 'rgba(0,0,0,' + detail + ')';
                else {
                    const shade = ctx.createRadialGradient(cx,cy,Math.max(0,v-edge),cx,cy,v+edge);
                    shade.addColorStop(0, 'rgba(0,0,0,' + detail + ')');
                    shade.addColorStop(1, 'rgba(0,0,0,' + outer + ')');
                    ctx.fillStyle = shade;
                }
                ctx.fillRect(x, y, w, h);
                break;
            }
            case 16:
                drawCaption(ctx, names[q[i+19]], name, x, y, w, h, color, v, detail, Math.min(3,Math.max(1,factor)));
                break;
            case 17: ctx = beginFilters(output, x,y,w,h); break;
            case 18:
                ctx = output;
                endFilters(output, x,y,w,h, !!capture);
                break;
            case 19: metronome(ctx, x, y, w, h, a, v, detail); break;
        }
    }
}
