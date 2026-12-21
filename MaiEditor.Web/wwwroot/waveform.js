// 与项目内 osu!framework 的 Waveform 和 WaveformGraph 对齐。分析只读 PCM，不接入音频输出。
const fftSize = 1024, half = fftSize / 2;
const reverse = new Uint16Array(fftSize), windowing = new Float32Array(fftSize);
const cosine = new Float32Array(half), sine = new Float32Array(half);
for (let i = 0; i < fftSize; i++) {
    reverse[i] = (reverse[i >> 1] >> 1) | ((i & 1) * half);
    const angle = 2 * Math.PI * i / fftSize;
    windowing[i] = .5 - .5 * Math.cos(angle);
    if (i < half) { cosine[i] = Math.cos(angle); sine[i] = -Math.sin(angle); }
}

// 和桌面一样用 1024 个采样的频谱，分别累加 20–100、100–2000、2000–12000 Hz。
function spectrum(left, right, offset, real, imag, bins, energy) {
    imag.fill(0);
    const count = Math.min(fftSize, left.length - offset);
    for (let i = 0; i < fftSize; i++)
        real[reverse[i]] = i < count ? (left[offset+i] + right[offset+i]) * windowing[i] : 0;
    for (let length = 2; length <= fftSize; length *= 2) {
        const step = fftSize / length, size = length / 2;
        for (let i = 0; i < fftSize; i += length) {
            for (let a = i, k = 0; a < i + size; a++, k += step) {
                const b = a + size;
                const x = real[b] * cosine[k] - imag[b] * sine[k];
                const y = real[b] * sine[k] + imag[b] * cosine[k];
                real[b] = real[a] - x;
                imag[b] = imag[a] - y;
                real[a] += x;
                imag[a] += y;
            }
        }
    }
    for (let band = 0; band < 3; band++) {
        let sum = 0;
        for (let k = bins[band]; k < bins[band+1]; k++)
            sum += Math.sqrt(real[k] * real[k] + imag[k] * imag[k]);
        energy[band] = sum;
    }
}

export async function analyseWaveform(buffer) {
    const { sampleRate, length } = buffer;
    const left = buffer.getChannelData(0), right = buffer.numberOfChannels > 1 ? buffer.getChannelData(1) : left;
    const stride = Math.max(1, Math.floor(sampleRate / 1000)), count = Math.ceil(length / stride);
    const points = new Float32Array(count * 5), energy = new Float32Array(3);
    const maxima = new Float32Array(3), real = new Float32Array(fftSize), imag = new Float32Array(fftSize);
    const bins = [20,100,2000,12000].map(hz => Math.min(half, Math.floor(hz * fftSize / sampleRate)));
    let next = 0, start = performance.now();
    for (let i = 0, at = 0; i < count; i++, at += stride) {
        if (at >= next) {
            spectrum(left, right, next, real, imag, bins, energy);
            for (let k = 0; k < 3; k++) maxima[k] = Math.max(maxima[k], energy[k]);
            next += fftSize;
            // 长曲分批分析，让加载提示和输入在低功耗设备上也能刷新。
            if (performance.now() - start >= 12) {
                if (globalThis.scheduler?.yield) await globalThis.scheduler.yield();
                else await new Promise(resolve => setTimeout(resolve, 0));
                start = performance.now();
            }
        }
        let l = 0, r = 0;
        for (let j = at, end = Math.min(at+stride, length); j < end; ++j) {
            l = Math.max(l, Math.abs(left[j]));
            r = Math.max(r, Math.abs(right[j]));
        }
        const p = i * 5;
        points[p] = Math.min(1, l);
        points[p+1] = Math.min(1, r);
        points[p+2] = energy[0];
        points[p+3] = energy[1];
        points[p+4] = energy[2];
    }
    return { length:count, duration:buffer.duration * 1000, points, maxima, rows:new Map() };
}

// 桌面在直线色彩空间中依次混入中频、高频和低频，低频鼓点优先。
function palette(...colours) {
    return colours.map(([r,g,b,a=1]) => [...[r,g,b].map(c => Math.pow((c / 255 + .055) / 1.055, 2.4)), a]);
}
const timeline = palette([102,204,255,.2], [221,255,255], [68,170,221], [34,153,187]);
const timing = palette([153,255,221], [102,255,204], [71,235,180], [46,107,87]);
const srgb = Float32Array.from({length:1025}, (_, i) => Math.round(255 * (1.055 * (i / 1024) ** (1/2.4) - .055)));
function colour(palette, l, m, h) {
    const [base, low, mid, high] = palette;
    const a = (1 - l) * (1 - h), b = (1 - l) * h;
    const channel = k => srgb[Math.round(1024 * (a * (base[k] + m * (mid[k]-base[k])) + b * high[k] + l * low[k]))];
    return 'rgba(' + channel(0) + ',' + channel(1) + ',' + channel(2) + ',' + (1 - (1 - base[3]) * a * (1 - m)) + ')';
}

// 按整首歌的像素网格取样，平移时同一位置的峰值不随视口改变。只生成当前窗口和少量余量。
function render(wave, x, width, height, scale, colours) {
    const image = document.createElement('canvas');
    image.width = Math.round(width * 2);
    image.height = Math.round(height * 2);
    const ctx = image.getContext('2d'), halfHeight = image.height / 2;
    const count = Math.max(2, Math.ceil(wave.duration * scale));
    const step = Math.fround(wave.length / count), gap = wave.duration * scale / (count - 1);
    const radius = Math.floor(step * 3) + 1;
    const weights = Float32Array.from({length:radius+1}, (_, i) => Math.exp(-.5 * (i/step) ** 2));
    const first = Math.max(0, Math.floor(x / gap)), last = Math.min(count-1, Math.ceil((x + width) / gap));
    const { points, maxima } = wave;
    const lower = new Float32Array(last-first+1);
    const gradient = ctx.createLinearGradient(0,0,image.width,0);
    ctx.beginPath();
    for (let i = first; i <= last; i++) {
        const centre = Math.floor(Math.fround(i * step));
        let total = 0, l = 0, r = 0, low = 0, mid = 0, high = 0;
        for (let j = Math.max(0,centre-radius), end = Math.min(wave.length,centre+radius); j < end; j++) {
            const weight = weights[Math.abs(j-centre)], p = j * 5;
            total += weight;
            l += points[p] * weight;
            r += points[p+1] * weight;
            low += points[p+2] * weight;
            mid += points[p+3] * weight;
            high += points[p+4] * weight;
        }
        const u = (i * gap - x) / width;
        ctx.lineTo(u * image.width, halfHeight * (1 - l / total));
        lower[i-first] = halfHeight * (1 + r / total);
        gradient.addColorStop(Math.max(0,Math.min(1,u)), colour(colours,
            low / (maxima[0] * total || 1), mid / (maxima[1] * total || 1), high / (maxima[2] * total || 1)));
    }
    for (let i = last; i >= first; i--) ctx.lineTo((i * gap - x) * image.width / width, lower[i-first]);
    ctx.closePath();
    ctx.fillStyle = gradient;
    ctx.fill();
    return image;
}

export function drawWaveform(ctx, wave, x, y, w, h, ms, span, comparison) {
    if (!wave?.length || span <= 0 || w <= 0 || ms + span/2 <= 0 || ms - span/2 >= wave.duration) return;
    const scale = w / span, start = (ms - span/2) * scale;
    if (comparison) {
        // Timing 滚动一拍时可复用其余七行。换歌后行缓存随波形一起释放。
        const key = Math.round(start * 1000);
        let row = wave.rows.get(key);
        if (!row) {
            row = render(wave, start, w, h, scale, timing);
            if (wave.rows.size >= 16) wave.rows.delete(wave.rows.keys().next().value);
            wave.rows.set(key, row);
        }
        ctx.drawImage(row, x, y, w, h);
        return;
    }
    let strip = wave.strip;
    if (!strip || strip.w !== w || strip.h !== h || strip.span !== span || start < strip.x || start + w > strip.x + strip.width) {
        const margin = Math.min(768, Math.ceil(w/2)), width = w + margin*2;
        const origin = Math.floor(start) - margin;
        const image = render(wave, origin, width, h, scale, timeline);
        strip = wave.strip = { image, x:origin, width, w, h, span };
    }
    ctx.drawImage(strip.image, (start - strip.x)*2, 0, w*2, strip.image.height, x, y, w, h);
}
