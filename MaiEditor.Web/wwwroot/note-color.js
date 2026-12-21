// SPDX-License-Identifier: GPL-3.0-only
// 对应 sh_AlphaNote.fs 的灰度与染色分支。只在皮肤或材质参数变化时变换图片。
function smooth(a, b, x) {
    const t = Math.min(1, Math.max(0, (x - a) / (b - a)));
    return t * t * (3 - 2 * t);
}

export function shadePixels(data, effect, rgb, weight) {
    const tr = (rgb >>> 16) / 255, tg = (rgb >>> 8 & 255) / 255, tb = (rgb & 255) / 255;
    const dst = Math.max(tr, tg, tb), divisor = Math.max(.00001, dst);
    const mix = smooth(.05, .20, (dst - Math.min(tr, tg, tb)) / divisor);
    const detail = .35 * (1 - dst);
    for (let i = 0; i < data.length; i += 4) {
        if (!data[i + 3]) continue;
        if (!(effect & 64)) {
            // 普通精灵颜色与纹理相乘，保留判定线和命中特效内部的明暗。
            data[i] *= tr;
            data[i+1] *= tg;
            data[i+2] *= tb;
            continue;
        }
        const r = data[i] / 255, g = data[i + 1] / 255, b = data[i + 2] / 255;
        const lum = .299 * r + .587 * g + .114 * b;
        if (effect & 1) {
            data[i] = data[i + 1] = data[i + 2] = lum * (effect & 4 ? .95 : 1) * 255;
            continue;
        }
        if (weight <= 0) continue;
        const src = Math.max(r, g, b);
        const sat = (src - Math.min(r, g, b)) / Math.max(.00001, src);
        const v = effect & 2 ? Math.min(1, src * (.55 + .5 * lum)) : src;
        const value = Math.min(1, Math.max(0, v * dst + detail * (v - .5)));
        const guard = smooth(.04, .16, src) * weight;
        const gray = Math.min(1, Math.max(0, lum * dst * 2 + detail * (lum - .5)));
        const chroma = mix * guard * smooth(.05, .25, sat);
        const base = (1 - mix) * guard;
        const keep = 1 - base - chroma;
        const common = (base * gray + chroma * value * (1 - sat)) * 255;
        const scale = chroma * value * sat * 255 / divisor;
        data[i] = keep * data[i] + common + scale * tr;
        data[i + 1] = keep * data[i + 1] + common + scale * tg;
        data[i + 2] = keep * data[i + 2] + common + scale * tb;
    }
}

// sh_AlphaNote.fs 的 Hanabi 分支。条纹随谱面时钟切色，半径按强度平方根变化。
let burst;
export function firework(img, intensity, phase) {
    if (!burst || burst.canvas.width !== img.width || burst.canvas.height !== img.height) {
        const canvas = document.createElement('canvas');
        canvas.width = img.width;
        canvas.height = img.height;
        burst = canvas.getContext('2d');
    }
    const g = burst, w = img.width, h = img.height;
    if (!g.createConicGradient || !(intensity > 0)) return img;
    g.globalCompositeOperation = 'copy';
    g.drawImage(img,0,0);
    const sectors = g.createConicGradient(0,w/2,h/2);
    for (let i=0;i<15;i++) {
        const hue = ((phase-i+15)%5)/5;
        const rgb = [0,4,2].map(bias => Math.round(255*(.455+.545*smooth(1,2,Math.abs((hue*6+bias)%6-3)))));
        const color = 'rgb('+rgb.join(',')+')';
        sectors.addColorStop(i/15,color);
        sectors.addColorStop((i+1)/15,color);
    }
    g.globalCompositeOperation = 'source-atop';
    g.fillStyle = sectors;
    g.fillRect(0,0,w,h);
    const mask = g.createRadialGradient(w/2,h/2,0,w/2,h/2,w/2);
    for (const r of [0,.018,.054,.36,.429,intensity]) {
        if (r > intensity) continue;
        const opacity = Math.max(0,Math.min(1,(r-.018)/.036,(.429-r)/.069));
        mask.addColorStop(Math.sqrt(r/intensity),'rgba(0,0,0,'+opacity+')');
    }
    g.globalCompositeOperation = 'destination-in';
    g.fillStyle = mask;
    g.fillRect(0,0,w,h);
    return g.canvas;
}
