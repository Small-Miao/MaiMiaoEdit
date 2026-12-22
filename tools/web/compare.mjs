// 对同一谱面、同一时刻和视口做逐像素检查。仅在 artifacts 内生成本地报告。
import { mkdir, readFile, writeFile, readdir, copyFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';
import { withBrowser } from './browser.mjs';

const [web='artifacts/noise-new', desktop='MaiEditor.VisualTests/noise-chart', before='artifacts/noise-old',
    label='comparison', region='disc'] = process.argv.slice(2);
if (!/^[\w-]+$/.test(label)) throw Error('无效的目录名');
const paths = before === '-' ? [desktop,web] : [desktop,before,web];
const names = region==='sprites' && paths.length===3 ? ['原始标准谱','Alpha+ 工程','合流标准谱'] :
    paths.length === 2 ? ['桌面版','网页版'] : ['桌面版','修复前','修复后'];
const out = resolve('artifacts',label);
const frames = (await readdir(web)).filter(s => /^[\w-]+\.png$/i.test(s)).sort((a,b) => a.localeCompare(b,'en',{numeric:true}));
if (!frames.length) throw Error('未找到网页截图');
const results = [];
await mkdir(out,{recursive:true});
for (const i in paths) await mkdir(join(out,i),{recursive:true});

async function compare(urls, names, stamp, disc) {
    const images = await Promise.all(urls.map(async src => {
        const img = new Image();
        img.src = src;
        await img.decode();
        return img;
    }));
    const {width:w, height:h} = images[0];
    if (images.some(img => img.width!==w || img.height!==h)) throw Error('视口不一致');
    const sw = disc ? Math.min(w,h) : w, sx = (w-sw)>>1;
    const create = (width,height) => {
        const el=document.createElement('canvas');
        el.width=width; el.height=height;
        return el.getContext('2d',{willReadFrequently:true});
    };
    const pixels = create(sw,h);
    const col = disc ? 464 : 640, row = Math.round(col*h/sw);
    const g = create(col*images.length+8*(images.length-1),row+64);
    g.fillStyle='#15201d';
    g.fillRect(0,0,g.canvas.width,g.canvas.height);
    let ref;
    const stats=[];
    for (let n=0; n<images.length; n++) {
        const x=(col+8)*n;
        g.imageSmoothingQuality='high';
        g.drawImage(images[n],sx,0,sw,h,x,64,col,row);
        g.fillStyle=n===images.length-1?'#66ffcc':'#f4faf8';
        g.font='bold 22px "Microsoft YaHei",sans-serif';
        g.fillText(names[n],x+18,40);
        g.fillStyle='#a8c5bb';
        g.textAlign='right';
        g.font='18px "Segoe UI",sans-serif';
        g.fillText(stamp,x+col-18,40);
        g.textAlign='left';
        pixels.drawImage(images[n],-sx,0);
        const data = pixels.getImageData(0,0,sw,h).data;
        if (!n) { ref=data; continue; }
        let sum=0, changed=0, different=0, maxDelta=0;
        for (let i=0;i<data.length;i+=4) {
            const r=Math.abs(data[i]-ref[i]), b=Math.abs(data[i+2]-ref[i+2]), c=Math.abs(data[i+1]-ref[i+1]);
            sum+=r+b+c;
            const delta=Math.max(r,b,c);
            if (delta) different++;
            if (delta>24) changed++;
            maxDelta=Math.max(maxDelta,delta);
        }
        stats.push({different,maxDelta,mae:+(sum/(sw*h*3)).toFixed(3), changed:+(100*changed/(sw*h)).toFixed(3)});
    }
    return {size:[w,h], crop:[sx,0,sw,h], stats, png:g.canvas.toDataURL()};
}

await withBrowser(web,'/',async ({evaluate}) => {
    for (const file of frames) {
        const urls = await Promise.all(paths.map(async (dir,i) => {
            await copyFile(join(dir,file),join(out,String(i),file));
            return 'data:image/png;base64,' + (await readFile(join(dir,file))).toString('base64');
        }));
        const stamp = /^\d+\.png$/i.test(file) ? (parseInt(file)/1000).toFixed(3)+' s' : file.slice(0,-4);
        const {png,...metrics}=await evaluate('('+compare+')(...'+JSON.stringify([urls,names,stamp,region==='disc'])+')');
        await writeFile(join(out,file),Buffer.from(png.split(',')[1],'base64'));
        results.push({file,stamp,...metrics});
        console.log(stamp,metrics.stats.map(s => s.mae+' / '+s.changed+'%').join(' → '));
    }
});
await writeFile(join(out,'metrics.json'),JSON.stringify(results,null,2));
const template = await readFile(new URL('compare.html',import.meta.url),'utf8');
await writeFile(join(out,'index.html'),template.replace('/*DATA*/', JSON.stringify({results,names})));
