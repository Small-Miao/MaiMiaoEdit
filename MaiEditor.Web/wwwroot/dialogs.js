import { tr, format } from './locale.js';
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
    close.ariaLabel = tr('关闭');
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
export function confirmAction(title, message, yes = tr('确定')) {
    const danger = [tr('放弃更改'), tr('删除'), tr('恢复默认')].includes(yes);
    return choose(title, message, [[tr('取消'), null], [yes, true, danger ? 'primary danger' : 'primary']]);
}

export async function credits() {
    const { body, foot, dialog } = panel(tr('第三方致谢'), 'detail');
    const pages = ['THIRD-PARTY-NOTICES', 'OSU-LICENCE', 'OSU-FRAMEWORK-LICENCE', 'MajdataView-LICENSE', 'LICENSE'];
    const list = node('nav'), doc = node('pre');
    const show = async name => {
        doc.textContent = tr('正在加载…');
        const res = await fetch(assetPath('./' + name + '.txt'));
        if (!res.ok) throw Error(tr('未找到许可文件'));
        doc.textContent = await res.text();
        doc.scrollTop = 0;
    };
    body.append(list, doc);
    for (const [i, name] of pages.entries())
        list.append(button([tr('来源与许可'), 'osu!', 'osu!framework', 'MajdataView', 'MaiEditor'][i], () => show(name)));
    foot.append(button(tr('返回'), () => dialog.close()));
    await show(pages[0]);
}
export function changelog(releases) {
    const { body, dialog, foot } = panel(tr('更新日志'), 'detail');
    const list = node('nav'), entries = node('article');
    function show(release) {
        entries.replaceChildren(node('h2', 'MaiEditor  ' + release.Version), node('time', release.Date));
        let category;
        for (const item of release.Entries) {
            if (item.Category !== category) {
                category = item.Category;
                entries.append(node('h3', tr(category)));
            }
            entries.append(node('p', tr(item.Text)));
        }
        entries.scrollTop = 0;
        if (!matchMedia('(prefers-reduced-motion: reduce)').matches)
            entries.animate([{transform:'translateX(26px)'}, {transform:'none'}], {duration:235, easing:'cubic-bezier(.23,1,.32,1)'});
    }
    for (const release of releases) list.append(button('v' + release.Version, () => show(release)));
    body.append(list, entries);
    foot.append(button(tr('返回'), () => dialog.close()));
    if (releases.length) show(releases[0]);
}

export function shortcuts(commands) {
    const { body, info, status, dialog, foot } = panel(tr('快捷键'), 'keymap');
    const find = field(tr('搜索命令或组合键，如 Alt+B'));
    const prefs = JSON.parse(studio.GetPreferences());
    const key = c => prefs.Shortcuts[c.id] ?? c.key;
    const tally = node('span', '', 'tally');
    info.append(tally, find);
    const nav = node('nav');
    nav.ariaLabel = tr('快捷键分类');
    body.before(nav);
    let target, group = '';
    for (const name of new Set(['', ...commands.map(c => c.group)])) {
        const tab = button(name || tr('全部  ') + commands.length, () => {
            group = name;
            target = null;
            status.textContent = '';
            body.scrollTop = 0;
            render();
        });
        tab.dataset.group = name;
        nav.append(tab);
    }
    function render() {
        const query = find.value.replace(/\s/g, '').toLowerCase();
        const top = body.scrollTop;
        body.replaceChildren();
        for (const tab of nav.children) tab.setAttribute('aria-pressed', String(tab.dataset.group === group));
        for (const c of commands) {
            if (group && c.group !== group) continue;
            const label = key(c).replace('Number', '').replace('Delete', 'Del');
            if (!(c.label + ' ' + label + ' ' + key(c)).replace(/\s/g, '').toLowerCase().includes(query)) continue;
            const row = node('div', '', c === target || key(c) !== c.key ? 'changed' : '');
            const unbind = button('×', () => set(c, ''), 'minor');
            const reset = button('↶', () => set(c, c.key), 'minor');
            unbind.title = unbind.ariaLabel = format('解除「{0}」', c.label);
            reset.title = reset.ariaLabel = format('恢复默认「{0}」', c.label);
            row.append(node('span', c.label), button(c === target ? tr('请按下按键…') : label || tr('未绑定'),
                () => { target = c; render(); }, c === target ? 'primary' : ''), unbind, reset);
            body.append(row);
        }
        tally.textContent = format('显示 {0} 项', body.childElementCount);
        if (!body.childElementCount) body.append(node('p', tr('没有匹配的命令')));
        body.scrollTop = top;
    }
    function set(c, value) {
        const other = value && commands.find(x => x !== c && key(x) === value);
        if (other) { status.textContent = format('该按键已用于「{0}」', other.label); return; }
        if (value === c.key) delete prefs.Shortcuts[c.id];
        else prefs.Shortcuts[c.id] = value;
        status.textContent = '';
        target = null;
        render();
    }
    dialog.addEventListener('keydown', e => {
        if (e.isComposing) return;
        if (!target) {
            if (e.key === 'Escape') { e.preventDefault(); dialog.close(); }
            return;
        }
        e.preventDefault();
        if (e.key === 'Escape') { target = null; render(); return; }
        if (['Control','Shift','Alt','Meta'].includes(e.key)) return;
        if (['Backspace', 'Enter', 'NumpadEnter'].includes(e.code) || (e.altKey && e.code === 'F4')) {
            status.textContent = tr('此键保留给绘制、确认或系统操作');
            return;
        }
        set(target, (e.ctrlKey || e.metaKey ? 'Ctrl+' : '') + (e.altKey ? 'Alt+' : '') +
            (e.shiftKey ? 'Shift+' : '') + keyName(e));
    });
    find.onfocus = () => { if (target) { target = null; render(); } };
    find.oninput = () => { body.scrollTop = 0; render(); };
    render();
    foot.prepend(button(tr('全部恢复默认'), async () => {
        target = null;
        render();
        if (!await confirmAction(tr('恢复全部快捷键？'), tr('点击应用后才会替换现有按键。'), tr('恢复默认'))) return;
        prefs.Shortcuts = {};
        status.textContent = tr('已恢复默认，点击应用后生效');
        render();
    }, 'reset-bindings'));
    foot.append(
        button(tr('取消'), () => dialog.close()), button(tr('应用'), () => {
            if (target) { status.textContent = tr('请完成按键录入，或按 Esc 取消录入'); return; }
            studio.Preferences(JSON.stringify({ ...JSON.parse(studio.GetPreferences()), Shortcuts: prefs.Shortcuts }));
            dialog.close();
        }, 'primary'));
    find.focus();
}
