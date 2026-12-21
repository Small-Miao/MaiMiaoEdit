import { studio } from './core.js';
import { assetPath } from './platform.js';
import { keyName } from './controls.js';

export function node(tag, text = '', style = '') {
    const result = document.createElement(tag);
    result.className = style;
    if (text !== '') result.textContent = text;
    return result;
}
export function button(text, action, style = '') {
    const b = node('button', text, style);
    b.type = 'button';
    b.onclick = action;
    return b;
}
export function field(label, value = '') {
    const input = node('input');
    input.value = value;
    input.placeholder = label;
    input.setAttribute('aria-label', label);
    input.autocomplete = 'off';
    return input;
}
export function retireDialog(dialog) {
    dialog.inert = true;
    const animations = dialog.getAnimations();
    if (!animations.length) dialog.remove();
    else Promise.allSettled(animations.map(animation => animation.finished)).then(() => dialog.remove());
}

export function panel(title, style = '') {
    const dialog = node('dialog', '', 'sheet ' + style);
    dialog.setAttribute('aria-label', title);
    const head = node('header');
    const info = node('span'), close = button('×', () => dialog.requestClose());
    close.ariaLabel = '关闭';
    head.append(node('strong', title), info, close);
    const body = node('section'), foot = node('footer'), status = node('span');
    status.role = 'status';
    foot.append(status);
    dialog.append(head, body, foot);
    document.querySelector('#app').append(dialog);
    dialog.addEventListener('close', () => retireDialog(dialog), { once: true });
    dialog.addEventListener('keydown', e => {
        if ((e.ctrlKey || e.metaKey) && ['KeyS','KeyO','KeyR'].includes(e.code)) e.preventDefault();
    });
    dialog.showModal();
    return { dialog, head, info, close, body, foot, status };
}

export function choose(title, message, items, style = '') {
    return new Promise(resolve => {
        const { dialog, body, foot } = panel(title, style);
        body.append(node('p', message));
        dialog.addEventListener('close', () => resolve(null), { once: true });
        for (const [text, result, style] of items) foot.append(button(text, () => {
            resolve(result);
            dialog.close();
        }, style));
    });
}
export function confirmAction(title, message, yes = '确定') {
    return choose(title, message, [['取消', null], [yes, true, 'primary']]);
}

export async function credits() {
    const { body, foot, dialog } = panel('第三方致谢', 'detail');
    const pages = ['THIRD-PARTY-NOTICES', 'OSU-LICENCE', 'OSU-FRAMEWORK-LICENCE', 'MajdataView-LICENSE', 'LICENSE'];
    const list = node('nav'), doc = node('pre');
    const show = async name => {
        doc.textContent = '正在加载…';
        const res = await fetch(assetPath('./' + name + '.txt'));
        if (!res.ok) throw Error('未找到许可文件');
        doc.textContent = await res.text();
        doc.scrollTop = 0;
    };
    body.append(list, doc);
    for (const [i, name] of pages.entries())
        list.append(button(['来源与许可', 'osu!', 'osu!framework', 'MajdataView', 'MaiEditor'][i], () => show(name)));
    foot.append(button('返回', () => dialog.close()));
    await show(pages[0]);
}
export function changelog(releases) {
    const { body, dialog, foot } = panel('更新日志', 'detail');
    const list = node('nav'), entries = node('article');
    function show(release) {
        entries.replaceChildren(node('h2', 'MaiEditor  ' + release.Version), node('time', release.Date));
        let category;
        for (const item of release.Entries) {
            if (item.Category !== category) entries.append(node('h3', category = item.Category));
            entries.append(node('p', item.Text));
        }
        entries.scrollTop = 0;
        if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
            entries.animate([{transform:'translateX(26px)'}, {transform:'none'}], {duration:235, easing:'cubic-bezier(.23,1,.32,1)'});
    }
    for (const release of releases) list.append(button('v' + release.Version, () => show(release)));
    body.append(list, entries);
    foot.append(button('返回', () => dialog.close()));
    if (releases.length) show(releases[0]);
}

export function shortcuts(commands) {
    const { body, info, status, dialog, foot } = panel('快捷键', 'keymap');
    const find = field('搜索快捷键');
    const prefs = JSON.parse(studio.GetPreferences());
    const key = c => prefs.Shortcuts[c.id] ?? c.key;
    info.append(find);
    let target;
    function render() {
        body.replaceChildren();
        for (const c of commands) {
            if (!(c.label + key(c)).toLowerCase().includes(find.value.toLowerCase())) continue;
            const row = node('div');
            row.append(node('span', c.label), button(c === target ? '请按下按键…' : key(c).replace('Number','') || '未绑定',
                () => { target = c; render(); }, c === target ? 'primary' : ''),
                button('清除', () => set(c, '')), button('重置', () => set(c, c.key)));
            body.append(row);
        }
    }
    function set(c, value) {
        const other = value && commands.find(x => x !== c && key(x) === value);
        if (other) { status.textContent = '该按键已用于「' + other.label + '」'; return; }
        if (value === c.key) delete prefs.Shortcuts[c.id];
        else prefs.Shortcuts[c.id] = value;
        status.textContent = '';
        target = null;
        render();
    }
    dialog.addEventListener('keydown', e => {
        if (!target || e.isComposing) return;
        e.preventDefault();
        if (e.key === 'Escape') { target = null; render(); return; }
        if (['Control','Shift','Alt','Meta'].includes(e.key)) return;
        set(target, (e.ctrlKey || e.metaKey ? 'Ctrl+' : '') + (e.altKey ? 'Alt+' : '') +
            (e.shiftKey ? 'Shift+' : '') + keyName(e));
    });
    find.oninput = render;
    render();
    foot.append(button('恢复默认', () => { prefs.Shortcuts = {}; render(); }),
        button('取消', () => dialog.close()), button('应用', () => {
            studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), Shortcuts: prefs.Shortcuts }));
            dialog.close();
        }, 'primary'));
    find.focus();
}
