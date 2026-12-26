import { tr } from './locale.js';
import { assetPath } from './platform.js';

// 桌面端使用的原始 BMFont 3 字库。每个字只取实际使用的字页，画布缓存按像素预算回收。
const pages = new Map(), labels = new Map();
let pixels = 0;
async function font(name) {
    const response = await fetch(assetPath('./Fonts/' + name + '.bin'));
    if (!response.ok) throw Error(tr('无法加载字体 ') + name);
    const b = new DataView(await response.arrayBuffer());
    if (b.getUint32(0) !== 0x424d4603) throw Error(tr('不支持的位图字体 ') + name);
    const u16 = i => b.getUint16(i, true), u32 = i => b.getUint32(i, true), s16 = i => b.getInt16(i, true);
    const chars = new Map(), kern = new Map();
    let files = [], line = 100, base = 84;
    for (let i = 4; i + 5 <= b.byteLength;) {
        const t = b.getUint8(i), length = u32(i+1);
        i += 5;
        // 部分 Noto 的 info 块长度多计了一个结束字节，按字体名的 NUL 结束符定位。
        if (t === 1) {
            i += 14;
            while (b.getUint8(i++) !== 0) { }
            continue;
        }
        if (t === 2) { line = u16(i); base = u16(i+2); }
        if (t === 3) files = new TextDecoder().decode(new Uint8Array(b.buffer, i, length)).split('\0');
        if (t === 4) for (let j = i; j < i + length; j += 20) {
            const file = files[b.getUint8(j+18)];
            chars.set(u32(j), { file, x: u16(j+4), y: u16(j+6), w: u16(j+8), h: u16(j+10),
                dx: s16(j+12), dy: s16(j+14), advance: s16(j+16), line, base, kern });
        }
        if (t === 5) for (let j = i; j < i + length; j += 10)
            kern.set(u32(j) * 0x110000 + u32(j+4), s16(j+8));
        i += length;
    }
    return chars;
}
const [regular, bold, semi, light, icons, ...fallback] = await Promise.all([
    'Torus-Regular','Torus-Bold','Torus-SemiBold','Torus-Light','FontAwesome-Solid',
    'Noto-Basic','Noto-CJK-Basic','Noto-CJK-Compatibility','Noto-Bopomofo','Noto-Hangul','Noto-Thai'
].map(font));

function page(name) {
    if (!pages.has(name)) {
        const image = new Image();
        image.onload = () => { image.loaded = true; };
        image.src = './Fonts/' + name;
        pages.set(name, image);
    }
    return pages.get(name);
}
function layout(text, style, icon) {
    const primary = icon ? icons : [regular, bold, semi, light][style] ?? regular;
    let x = 0, last = 0, ready = true;
    const letters = [];
    for (const char of text) {
        const code = char.codePointAt(0);
        let ch = primary.get(code);
        if (!ch) for (const f of fallback) if ((ch = f.get(code))) break;
        if (!ch) return null;
        if (last) x += ch.kern.get(last * 0x110000 + code) || 0;
        last = code;
        if (char !== ' ') {
            const img = page(ch.file);
            if (!img.loaded) ready = false;
            letters.push({ ch, img, x: x + ch.dx });
        }
        x += ch.advance;
    }
    if (!ready || !x || !letters.length) return null;
    const ch = letters[0].ch;
    const scale = icon ? 1 / Math.max(ch.w, ch.h) : 1 / 100;
    return { letters, advance: scale * x, scale };
}
function raster(text, size, style, color, icon, density) {
    const row = layout(text, style, icon);
    if (!row) return;
    const { letters, advance, scale } = row;
    const pixelSize = Math.min(128, Math.max(12, Math.round(size * density)));
    const ratio = pixelSize * scale;
    const img = document.createElement('canvas');
    img.width = Math.ceil(pixelSize * advance) + 12;
    img.height = Math.ceil(pixelSize * 1.4) + 8;
    if (img.width > 8192) return;
    const g = img.getContext('2d');
    g.imageSmoothingQuality = 'high';
    for (const { ch, img: src, x } of letters) {
        const dx = icon ? (img.width - ch.w * ratio) / 2 : 6 + x * ratio;
        const dy = img.height / 2 + (icon ? -ch.h / 2 : ch.dy - ch.base + 28) * ratio;
        g.drawImage(src, ch.x, ch.y, ch.w, ch.h, dx, dy, ch.w * ratio, ch.h * ratio);
    }
    g.globalCompositeOperation = 'source-in';
    g.fillStyle = color;
    g.fillRect(0, 0, img.width, img.height);
    return { img, width: advance * size, unit: size / pixelSize };
}
export function drawLabel(ctx, text, style, icon, color, x, y, size, center, max, density) {
    if (icon) text = String.fromCodePoint(style);
    const key = [icon, style, size, density, color, text].join('/');
    let row = labels.get(key);
    if (!row) {
        row = raster(text, size, style, color, icon, density);
        if (!row) return false;
        labels.set(key, row);
        pixels += row.img.width * row.img.height;
        while (pixels > 4500000 || labels.size > 1500) {
            const oldest = labels.keys().next().value;
            const { img } = labels.get(oldest);
            pixels -= img.width * img.height;
            labels.delete(oldest);
        }
    }
    const { img, width, unit } = row;
    const factor = icon ? 1 : Math.min(1, max / width);
    const left = x - (center === 2 ? width * factor : center || icon ? width * factor / 2 : 0) - 6 * unit * factor;
    ctx.drawImage(img, left, y - img.height * unit / 2, img.width * unit * factor, img.height * unit);
    return true;
}

// 只允许显式映射的字体族或已加载的本机字库，谱面中的文本不会用作 CSS 或 URL。
const families = new Map(Object.entries({
    CascadiaMono: 'Cascadia Mono', CascadiaCode: 'Cascadia Code', MicrosoftYaHei: 'Microsoft YaHei',
    NotoSansSC: 'Noto Sans SC', NotoSerifSC: 'Noto Serif SC', GlobalMonospace: 'monospace',
    SimSun: 'SimSun', DengXian: 'DengXian', Aileron: 'Aileron', Allerta: 'Allerta'
}));
export const captionFonts = new Map();
const measure = document.createElement('canvas').getContext('2d');
function face(font) {
    const key = font?.replaceAll('\\','/').split('/').filter(part => part !== '.').join('/').toLowerCase();
    return captionFonts.get(key) ?? families.get(font);
}
function setFont(ctx, family, size) {
    const name = family === 'monospace' ? family : family ? '"' + family + '"' : '"Segoe UI"';
    ctx.font = (family ? '' : 'bold ') + size + 'px ' + name + ', "Microsoft YaHei", sans-serif';
}
export function captionWidth(font, text, size) {
    const family = face(font);
    if (!family) {
        const row = layout(text, 1, false);
        if (row) return row.advance * size;
    }
    setFont(measure, family, size);
    return measure.measureText(text).width;
}

export function drawCaption(ctx, font, text, x, y, w, h, color, alpha, unit, density) {
    const family = face(font);
    const opacity = ctx.globalAlpha;
    ctx.save();
    function line(offset, tint, weight) {
        ctx.globalAlpha = opacity * weight;
        if (!family && drawLabel(ctx, text, 1, false, tint, x+offset, y+h/2+offset, h, false, w, density)) return;
        setFont(ctx, family, h);
        ctx.textAlign = 'left';
        ctx.textBaseline = 'middle';
        ctx.fillStyle = tint;
        ctx.fillText(text, x+offset, y+h/2+offset);
    }
    line(unit * 2, '#000000', .85);
    line(0, color, alpha);
    ctx.restore();
}
