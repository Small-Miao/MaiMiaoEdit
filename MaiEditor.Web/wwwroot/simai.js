import { studio } from './core.js';
import { panel, field, button, node, confirmAction } from './dialogs.js';

const palette = ['ffffff','739c91','83d7ff','66ffcc','ffd966','8ce8d6','ff9ac8','83d7ff','ff847b','c4a1ff',
    'c4a1ff','ffd966','66ffcc','c4a1ff','ff9ac8','ffd966','83ceff','caeedc','ffce96','ff6888'];

export function openText({ id, data }, hooks) {
    const { body, dialog, info, status, foot } = panel('Simai    /    ' + data.difficulty, 'code');
    const input = node('textarea'), lines = node('pre'), ink = node('pre'), bar = node('div', '', 'find');
    const search = field('查找　Ctrl + F'), replace = field('替换为'), content = node('div', '', 'source');
    const suggestions = node('div', '', 'suggestions');
    info.textContent = 'Alpha 补全　Ctrl + 空格　　·　　定位错误　F8';
    const initial = data.body.replaceAll('\r\n','\n');
    input.value = hooks.restore ?? initial;
    input.spellcheck = false;
    input.autocapitalize = 'off';
    input.setAttribute('autocorrect', 'off');
    input.wrap = 'off';
    input.ariaLabel = 'Simai 谱面文本';
    let current = input.value, offsets, rows, report, timer, options, choice, resolved, busy;
    let undo = [], redo = [];
    function parse() {
        clearTimeout(timer);
        try { report = JSON.parse(studio.CheckBody(data.source, data.level, input.value)); }
        catch (e) { report = { errors: [{ message: e.message, offset: 0 }] }; }
        update();
    }
    function location() {
        let lo = 0, hi = offsets.length;
        while (lo + 1 < hi) {
            const mid = (lo + hi) >> 1;
            if (offsets[mid] > input.selectionStart) hi = mid;
            else lo = mid;
        }
        return [lo, input.selectionStart - offsets[lo]];
    }
    function update() {
        if (!offsets) return;
        const [line, col] = location();
        status.textContent = '行 ' + (line+1) + '　列 ' + (col+1) + '　　 /　　 ' +
            (!report ? '检查中…' : report.errors.length ? report.errors[0].message : report.count + ' 物件') +
            (input.value !== initial ? '　　 ·　 已修改' : '');
        status.classList.toggle('error', !!report?.errors.length);
        const step = parseFloat(getComputedStyle(input).lineHeight);
        const from = Math.max(0, Math.floor(input.scrollTop/step)-1);
        const to = Math.min(rows.length, from + Math.ceil(input.clientHeight/step) + 4);
        const start = offsets[from] ?? 0, end = offsets[to] ?? input.value.length;
        const kinds = studio.Highlight(input.value, start, end-start);
        const fragment = document.createDocumentFragment(), numbers = document.createDocumentFragment();
        for (let i = from; i < to; ++i) {
            const lineNode = node('div'), num = node('div', i + 1);
            if (i === line) lineNode.className = num.className = 'active';
            const local = offsets[i] - start;
            let p = 0;
            while (p < rows[i].length) {
                const kind = kinds[local + p];
                let q = p + 1;
                while (q < rows[i].length && kinds[local+q] === kind) q++;
                const span = node('span', rows[i].slice(p,q));
                span.style.color = '#' + palette[kind];
                lineNode.append(span);
                p = q;
            }
            numbers.append(num);
            fragment.append(lineNode);
        }
        ink.replaceChildren(fragment);
        lines.replaceChildren(numbers);
        const top = from*step-input.scrollTop;
        ink.style.transform = 'translate(' + -input.scrollLeft + 'px,' + top + 'px)';
        lines.style.transform = 'translateY(' + top + 'px)';
    }
    function changed(record = true) {
        if (record && input.value !== current) {
            undo.push({ text: current, at: input.selectionStart + current.length - input.value.length });
            if (undo.length > 150) undo.shift();
            redo = [];
        }
        current = input.value;
        rows = current.split('\n');
        let offset = 0;
        offsets = rows.map(line => { const at = offset; offset += line.length+1; return at; });
        if (record) hooks.recover?.(current === initial ? null : current, data);
        report = null;
        clearTimeout(timer);
        timer = setTimeout(parse, 180);
        update();
    }
    function move(start, end = start) {
        input.focus();
        input.setSelectionRange(Math.max(0,start), Math.max(0,end));
        input.scrollTop = Math.max(0, location()[0]*parseFloat(getComputedStyle(input).lineHeight)-input.clientHeight/2);
        update();
    }
    function history(forward = false) {
        const entry = (forward ? redo : undo).pop();
        if (!entry) return;
        (forward ? undo : redo).push({ text: input.value, at: input.selectionStart });
        input.value = entry.text;
        changed(false);
        hooks.recover?.(input.value === initial ? null : input.value, data);
        move(entry.at);
    }
    function find() {
        if (!search.value) { search.focus(); return; }
        let pos = input.value.indexOf(search.value, input.selectionEnd);
        if (pos < 0) pos = input.value.indexOf(search.value);
        if (pos >= 0) move(pos, pos+search.value.length);
        else status.textContent = '未找到匹配的内容';
    }
    function replaceAll() {
        if (!search.value) return;
        const at = input.selectionStart;
        input.value = input.value.split(search.value).join(replace.value);
        changed();
        move(at);
    }
    function locateError() {
        parse();
        const err = report.errors.find(e => e.offset > input.selectionStart) || report.errors[0];
        if (err) move(err.offset, err.offset+1);
    }
    function suggest(manual) {
        options = JSON.parse(studio.Complete(input.value, input.selectionStart, input.selectionEnd, manual));
        choice = 0;
        showChoices();
    }
    function showChoices() {
        suggestions.replaceChildren();
        if (!options) return;
        const [row,col] = location();
        const line = parseFloat(getComputedStyle(input).lineHeight);
        const left = Math.max(0, Math.min(input.clientWidth-480, col*line*.35-input.scrollLeft));
        const top = (row+1)*line-input.scrollTop;
        suggestions.style.left = 58 + left + 'px';
        suggestions.style.top = (top+226 > input.clientHeight ? Math.max(0, top-226) : top+8) + 'px';
        const from = Math.max(0, Math.min(choice - 4, options.Choices.length - 6));
        for (const [i,c] of options.Choices.slice(from,from+6).entries())
            suggestions.append(button(c.Label + '　　 ' + c.Example, () => applyChoice(i+from), choice === i+from ? 'primary' : ''));
    }
    function applyChoice(i) {
        input.setRangeText(options.Choices[i].Example, options.Start, options.End, 'end');
        options = null;
        showChoices();
        changed();
        input.focus();
    }
    async function finish(save) {
        if (busy) return;
        parse();
        if (report.errors.length) { locateError(); return; }
        busy = resolved = true;
        studio.Reply(id, input.value);
        hooks.recover?.(null, data);
        dialog.close();
        if (save) await hooks.save();
    }
    dialog.oncancel = async e => {
        if (options) { e.preventDefault(); options = null; showChoices(); return; }
        if (input.value === initial) return;
        e.preventDefault();
        if (await confirmAction('放弃文本修改？', '尚未应用的谱面文本将被丢弃。', '放弃更改')) {
            hooks.recover?.(null, data);
            dialog.close();
        }
    };
    dialog.onclose = () => {
        clearTimeout(timer);
        if (!resolved) studio.Reply(id, null);
    };
    input.oninput = e => {
        changed();
        if (!e.isComposing) suggest(false);
    };
    input.onscroll = input.onselect = input.onkeyup = update;
    input.onpointerdown = () => { options = null; showChoices(); };
    search.onkeydown = e => { if (e.key === 'Enter') find(); };
    dialog.addEventListener('keydown', e => {
        if (e.isComposing) return;
        const ctrl = e.ctrlKey || e.metaKey;
        if (ctrl && e.code === 'KeyS') finish(true);
        else if (ctrl && e.code === 'KeyF') search.focus();
        else if (e.code === 'F8') locateError();
        else if (e.target !== input) return;
        else if (ctrl && e.code === 'Space') suggest(true);
        else if (ctrl && ['KeyZ','KeyY'].includes(e.code)) history(e.shiftKey || e.code === 'KeyY');
        else if (options && ['ArrowDown','ArrowUp'].includes(e.key)) {
            choice = (choice + (e.key === 'ArrowDown' ? 1 : -1) + options.Choices.length) % options.Choices.length;
            showChoices();
        } else if (options && ['Tab','Enter'].includes(e.key)) applyChoice(choice);
        else return;
        e.preventDefault();
    });
    bar.append(search, replace, button('查找下一个', find), button('全部替换', replaceAll),
        button('撤销', () => history()), button('重做', () => history(true)));
    content.append(ink, lines, input, suggestions);
    body.append(bar, content);
    foot.append(button('保存　Ctrl S', () => finish(true)), button('完成', () => finish(false), 'primary'));
    changed(false);
    move(data.body.slice(0,data.offset).replaceAll('\r\n','\n').length);
    parse();
    const observer = new ResizeObserver(() => { if (dialog.open) update(); });
    observer.observe(content);
    dialog.addEventListener('close', () => observer.disconnect(), { once: true });
}
