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
