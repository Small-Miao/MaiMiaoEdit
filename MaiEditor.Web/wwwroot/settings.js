import { studio } from './core.js';
import { node, field, button, retireDialog } from './dialogs.js';
import { scene } from './canvas.js';
import { names } from './audio.js';
import { drawLabel } from './fonts.js';

function glyph(code) {
    const canvas = node('canvas');
    canvas.width = canvas.height = 48;
    const ctx = canvas.getContext('2d');
    let retries = 0;
    function render() {
        if (!drawLabel(ctx, '', code, true, '#b4a6dd', 24, 24, 40, true, 48, 2) && ++retries < 60)
            requestAnimationFrame(render);
    }
    render();
    return canvas;
}
export function settings(audio, value) {
    const p = JSON.parse(value);
    const dialog = node('dialog', '', 'sheet prefs');
    dialog.ariaLabel = '设置';
    const sidebar = node('nav'), search = field('搜索设置');
    const bar = node('header'), body = node('main'), groups = [];
    dialog.append(sidebar, bar, body);
    const close = () => dialog.close();
    const back = button('返回', close);
    back.prepend(glyph(0xf060));
    const title = node('strong', '设置');
    title.prepend(glyph(0xf013));
    sidebar.append(title);
    const stripe = node('span', '', 'stripe');
    sidebar.append(stripe);
    bar.append(glyph(0xf002), search, button('×', close));
    let group;
    function update() {
        studio.Preferences(JSON.stringify(p));
        for (const { items } of groups) for (const item of items) item.draw?.();
    }
    function section(title, code) {
        const list = node('section'), heading = node('h3', title);
        const link = button(title, () => {
            search.value = '';
            filter();
            body.scrollTop = list.offsetTop;
        });
        heading.prepend(glyph(code));
        list.append(heading);
        link.prepend(glyph(code));
        sidebar.append(link);
        body.append(list);
        groups.push(group = { list, title, link, items: [] });
    }
    function row(label, item, draw) {
        group.list.append(item);
        group.items.push({ label, item, draw });
        draw?.();
    }
    function toggle(label, key, get = () => p[key], change = () => { p[key] = !p[key]; }) {
        const box = button(label, () => { change(); update(); }, 'switch');
        box.role = 'switch';
        row(label, box, () => { box.ariaChecked = String(get()); });
    }
    function range(label, key, min = 0, max = 100, step = 1, suffix = '%', initial = 100, object = p) {
        const container = node('label', '', 'range');
        const slider = node('input'), readout = field(label);
        const factor = suffix === '%' ? 100 : 1;
        slider.type = 'range';
        slider.ariaLabel = label;
        slider.min = min; slider.max = max; slider.step = step;
        const apply = value => {
            if (Number.isFinite(value)) {
                slider.value = value;
                object[key] = Number(slider.value) / factor;
            }
            update();
        };
        slider.oninput = () => apply(Number(slider.value));
        slider.ondblclick = () => apply(initial);
        readout.onchange = () => apply(parseFloat(readout.value));
        readout.onfocus = () => readout.select();
        readout.onkeydown = e => { if (e.key === 'Enter') readout.blur(); };
        container.append(node('span', label), readout, slider);
        if (object === p.Volumes) {
            const preview = button('▶', e => {
                e.preventDefault();
                audio.stopVoices();
                audio.sound(key, 0, 0, true);
            });
            preview.ariaLabel = '试听 ' + label;
            container.append(preview);
        }
        row(label, container, () => {
            const follow = key === 'HoldSpeed' && !object[key];
            slider.disabled = readout.disabled = follow || key === 'CursorSize' && !p.OsuCursor;
            slider.value = ((follow ? p.Speed : object[key] ?? 1) * factor).toFixed(2);
            if (document.activeElement !== readout) readout.value = slider.value + suffix;
            slider.style.setProperty('--fill', (Number(slider.value)-min)*100/(max-min) + '%');
        });
    }
    function command(label, code, action, state = () => '›') {
        const item = button(label, () => {
            if (typeof action === 'string') { close(); studio.PreferenceCommand(action); }
            else { action(); update(); }
        });
        const result = node('span');
        item.prepend(glyph(code));
        item.append(result);
        row(label, item, () => { result.textContent = state(); });
    }
    function choices(label, key, values) {
        const container = node('div', '', 'modes');
        if (key === 'PerformanceMonitor') container.classList.add('monitor-modes');
        container.append(node('span', label));
        const buttons = values.map(([id,text]) => button(text, () => { p[key] = id; update(); }));
        container.append(...buttons);
        const terms = key === 'PerformanceMonitor' ? ' 帧率 帧时间 FPS 调试' : '';
        row(label + ' ' + values.map(v => v[1]).join(' ') + terms, container,
            () => buttons.forEach((b,i) => {
                const active = p[key] === values[i][0];
                b.classList.toggle('active', active);
                b.setAttribute('aria-pressed', String(active));
            }));
    }
    section('编辑器', 0xf303);
    toggle('时间轴刻度','Ticks');
    toggle('时间控制点','Timing');
    toggle('休息区间','Breaks');
    toggle('放置时自动定位','AutoSeek');
    toggle('调整 BPM 时移动已有物件','Adjust');
    range('波形透明度','Wave',0,100,1,'%',25);
    choices('性能监视器','PerformanceMonitor',[[0,'关闭'],[1,'简洁'],[2,'详细']]);
    command('全局播放 Offset',0xf017,'offset',() => p.GlobalOffset + ' ms');
    command('拖动提示',0xf017,() => p.DragTimecode = !p.DragTimecode,() => p.DragTimecode ? '时间码' : '拍数');
    command('语言',0xf0ac,() => p.Language = (p.Language+1)%3,() => ['简体中文','English','日本語'][p.Language]);
    section('圆盘与背景',0xf03e);
    toggle('显示背景',scene.media instanceof HTMLVideoElement ? 'VideoBackground' : 'Background');
    toggle('PV 铺满画面','FillVideo');
    range('背景暗度','Dim',0,100,1,'%',25);
    toggle('触摸区域','Sensors');
    toggle('按键编号','Numbers');
    range('圆盘大小','Scale',.6,1.05,.01,'×',1);
    command('圆盘节奏线',0xf111,() => {
        const enabled = p.RhythmLines;
        p.RhythmLines = !enabled || !p.FollowNoteSpeed;
        p.FollowNoteSpeed = enabled && !p.FollowNoteSpeed;
    },() => !p.RhythmLines ? '关闭' : p.FollowNoteSpeed ? '跟随流速' : '自适应');
    range('节拍线亮度','RingBrightness',0,100,1,'%',75);
    range('节拍线粗细','RingThickness',.5,6,.25,' px',1.5);
    section('物件与流速',0xf005);
    choices('物件皮肤','DxSkin',[[false,'经典'],[true,'maimai DX']]);
    range('Tap / Slide 流速','Speed',1,20,.25,'',7.5);
    range('Touch 流速','TouchSpeed',1,20,.25,'',7.5);
    toggle('Hold 流速跟随 Tap',null,() => !p.HoldSpeed,() => p.HoldSpeed = p.HoldSpeed ? 0 : p.Speed);
    range('Hold 流速','HoldSpeed',1,20,.25,'',7.5);
    range('仅画面提前','Offset',-1000,1000,1,' ms',0);
    range('星星大小','StarScale',.5,2,.05,'×',1);
    command('星星后置',0xf005,'star');
    toggle('星星旋转','Spin');
    toggle('Slide 轨迹','Paths');
    toggle('EACH 连线','Each');
    command('恢复默认流速',0xf0e2,() => { p.Speed = p.TouchSpeed = 7.5; p.HoldSpeed = 0; });
    section('音频',0xf028);
    toggle('静音　' + (p.Shortcuts.Mute ?? 'F10'),'Muted');
    range('总音量','Master');
    range('音乐','Volume',0,100,1,'%',70);
    range('音效总音量','Sfx',0,100,1,'%',65);
    section('分轨音量',0xf1de);
    command('停止试听',0xf04d,() => audio.stopVoices());
    command('重置分轨',0xf0e2,() => { for (const name of names) delete p.Volumes[name]; });
    for (const name of names) range(name,name,0,100,1,'%',100,p.Volumes);
    section('操作与快捷键',0xf11c);
    toggle('使用 osu! 光标','OsuCursor');
    range('光标大小','CursorSize',40,160,5,'%',80);
    toggle('滚轮反向移轴','InvertWheel');
    range('重叠物件悬停延迟','HoverDelay',0,2000,10,' ms',300);
    command('编辑快捷键',0xf11c,'keys',() => p.Shortcuts.Keys ?? 'Ctrl+K');
    section('预览判定',0xf04b);
    toggle('演出页显示两侧统计','DesignStats');
    toggle('判定信息','ShowJudgeInfo');
    toggle('连击信息','ShowComboInfo');
    toggle('判定文字','ShowJudgeText');
    choices('圆心显示','ComboDisplay',[[0,'关闭'],[1,'连击数'],[2,'经典分数'],[3,'经典达成率'],[4,'经典达成率倒扣'],
        [11,'DX 达成率'],[12,'DX 达成率倒扣'],[13,'DX 分数'],[101,'绝赞分数'],[102,'绝赞分数倒扣']]);
    function highlight() {
        const current = groups.filter(g => !g.list.hidden && g.list.offsetTop <= body.scrollTop+4).at(-1);
        for (const g of groups) g.link.classList.toggle('active', g === current);
        stripe.style.opacity = current ? '1' : '0';
        if (current) {
            stripe.style.height = current.link.offsetHeight + 'px';
            stripe.style.transform = 'translateY(' + current.link.offsetTop + 'px)';
        }
    }
    function filter() {
        const q = search.value.trim().toLowerCase();
        for (const g of groups) {
            for (const entry of g.items) entry.item.hidden = !(entry.label + ' ' + g.title).toLowerCase().includes(q);
            g.list.hidden = g.items.every(i => i.item.hidden);
        }
        body.scrollTop = 0;
        highlight();
    }
    search.oninput = filter;
    body.onscroll = highlight;
    dialog.onclick = e => { if (e.target === dialog && e.clientX > dialog.getBoundingClientRect().right) close(); };
    dialog.onclose = () => { audio.stopVoices(); retireDialog(dialog); };
    sidebar.append(back);
    document.querySelector('#app').append(dialog);
    dialog.showModal();
    filter();
}
