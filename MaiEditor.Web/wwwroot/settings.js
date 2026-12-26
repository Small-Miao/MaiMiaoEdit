import { tr } from './locale.js';
import { studio } from './core.js';
import { node, field, button, retireDialog } from './dialogs.js';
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
export function settings(audio, value, scroll = 0) {
    const p = JSON.parse(value);
    const dialog = node('dialog', '', 'sheet prefs');
    dialog.ariaLabel = tr('设置');
    const sidebar = node('nav'), search = field(tr('搜索设置'));
    const bar = node('header'), body = node('main'), groups = [];
    dialog.append(sidebar, bar, body);
    const close = () => dialog.close();
    const back = button(tr('返回'), close);
    back.prepend(glyph(0xf060));
    const title = node('strong', tr('设置'));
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
            preview.ariaLabel = tr('试听 ') + label;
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
            else {
                const language = p.Language;
                action();
                update();
                if (p.Language !== language) {
                    const y = body.scrollTop;
                    close();
                    settings(audio, JSON.stringify(p), y);
                }
            }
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
        const terms = key === 'PerformanceMonitor' ? tr(' 帧率 帧时间 FPS 调试') : '';
        row(label + ' ' + values.map(v => v[1]).join(' ') + terms, container,
            () => buttons.forEach((b,i) => {
                const active = p[key] === values[i][0];
                b.classList.toggle('active', active);
                b.setAttribute('aria-pressed', String(active));
            }));
    }
    section(tr('编辑器'), 0xf303);
    toggle(tr('时间轴刻度'),'Ticks');
    toggle(tr('时间控制点'),'Timing');
    toggle(tr('休息区间'),'Breaks');
    toggle(tr('放置时自动定位'),'AutoSeek');
    toggle(tr('时间轴跟随 Simai 文字'),'FollowSimai');
    toggle(tr('调整 BPM 时移动已有物件'),'Adjust');
    range(tr('波形透明度'),'Wave',0,100,1,'%',25);
    choices(tr('性能监视器'),'PerformanceMonitor',[[0,tr('关')],[1,tr('简洁')],[2,tr('详细')]]);
    command(tr('全局播放 Offset'),0xf017,'offset',() => p.GlobalOffset + ' ms');
    command(tr('拖动提示'),0xf017,() => p.DragTimecode = !p.DragTimecode,() => p.DragTimecode ? tr('时间码') : tr('拍数'));
    command(tr('语言'),0xf0ac,() => p.Language = (p.Language+1)%3,() => ['简体中文','English','日本語'][p.Language]);
    section(tr('圆盘与背景'),0xf03e);
    toggle(tr('显示背景图 BG'),'Background');
    toggle(tr('显示背景视频 PV'),'VideoBackground');
    toggle(tr('PV 铺满画面'),'FillVideo');
    range(tr('背景暗度'),'Dim',0,100,1,'%',25);
    toggle(tr('触摸区域'),'Sensors');
    toggle(tr('按键编号'),'Numbers');
    range(tr('圆盘大小'),'Scale',.6,1.05,.01,'×',1);
    command(tr('圆盘节奏线'),0xf111,() => {
        const enabled = p.RhythmLines;
        p.RhythmLines = !enabled || !p.FollowNoteSpeed;
        p.FollowNoteSpeed = enabled && !p.FollowNoteSpeed;
    },() => !p.RhythmLines ? tr('关') : p.FollowNoteSpeed ? tr('跟随流速') : tr('自适应'));
    range(tr('节拍线亮度'),'RingBrightness',0,100,1,'%',75);
    range(tr('节拍线粗细'),'RingThickness',.5,6,.25,' px',1.5);
    section(tr('物件与流速'),0xf005);
    choices(tr('物件皮肤'),'DxSkin',[[false,tr('经典')],[true,'maimai DX']]);
    range(tr('Tap / Slide 流速'),'Speed',1,20,.25,'',7.5);
    range(tr('Touch 流速'),'TouchSpeed',1,20,.25,'',7.5);
    toggle(tr('Hold 流速跟随 Tap'),null,() => !p.HoldSpeed,() => p.HoldSpeed = p.HoldSpeed ? 0 : p.Speed);
    range(tr('Hold 流速'),'HoldSpeed',1,20,.25,'',7.5);
    range(tr('仅画面提前'),'Offset',-1000,1000,1,' ms',0);
    range(tr('星星大小'),'StarScale',.5,2,.05,'×',1);
    command(tr('星星后置'),0xf005,'star');
    toggle(tr('星星旋转'),'Spin');
    toggle(tr('Slide 轨迹'),'Paths');
    toggle(tr('EACH 连线'),'Each');
    command(tr('恢复默认流速'),0xf0e2,() => { p.Speed = p.TouchSpeed = 7.5; p.HoldSpeed = 0; });
    section(tr('音频'),0xf028);
    toggle(tr('静音　') + (p.Shortcuts.Mute ?? 'F10'),'Muted');
    range(tr('总音量'),'Master');
    range(tr('音乐'),'Volume',0,100,1,'%',70);
    range(tr('音效总音量'),'Sfx',0,100,1,'%',65);
    section(tr('分轨音量'),0xf1de);
    command(tr('停止试听'),0xf04d,() => audio.stopVoices());
    command(tr('重置分轨'),0xf0e2,() => { for (const name of names) delete p.Volumes[name]; });
    for (const name of names) range(name,name,0,100,1,'%',100,p.Volumes);
    section(tr('操作与快捷键'),0xf11c);
    toggle(tr('使用 osu! 光标'),'OsuCursor');
    range(tr('光标大小'),'CursorSize',40,160,5,'%',80);
    toggle(tr('滚轮反向移轴'),'InvertWheel');
    range(tr('重叠物件悬停延迟'),'HoverDelay',0,2000,10,' ms',300);
    command(tr('编辑快捷键'),0xf11c,'keys',() => p.Shortcuts.Keys ?? 'Ctrl+K');
    section(tr('预览判定'),0xf04b);
    toggle(tr('编排中显示渲染特效（含 SV）'),'ComposeEffects');
    toggle(tr('演出页显示两侧统计'),'DesignStats');
    toggle(tr('判定信息'),'ShowJudgeInfo');
    toggle(tr('连击信息'),'ShowComboInfo');
    toggle(tr('判定文字'),'ShowJudgeText');
    choices(tr('圆心显示'),'ComboDisplay',[[0,tr('关')],[1,tr('连击数')],[2,tr('经典分数')],[3,tr('经典达成率')],[4,tr('经典达成率倒扣')],
        [11,tr('DX 达成率')],[12,tr('DX 达成率倒扣')],[13,tr('DX 分数')],[101,tr('绝赞分数')],[102,tr('绝赞分数倒扣')]]);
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
    body.scrollTop = scroll;
    highlight();
}
