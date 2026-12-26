import { tr } from './locale.js';
import { studio } from './core.js';
import { panel, field, button, node, confirmAction } from './dialogs.js';

const palette = ['ffffff','94b5a9','83d7ff','66ffcc','ffd966','8ce8d6','ff9ac8','83d7ff','ff847b','c4a1ff',
    'c4a1ff','ffd966','66ffcc','c4a1ff','ff9ac8','ffd966','83ceff','caeedc','ffce96','ff6888'];

export function openText({ id, data }, hooks) {
    const docked = !!hooks.pane;
    const { body, dialog, info, status, foot } = hooks.pane ?? panel('Simai    /    ' + data.difficulty, 'code');
    const input = node('textarea'), lines = node('pre'), ink = node('pre'), bar = node('div', '', 'find');
    const search = field(tr('查找　Ctrl + F')), replace = field(tr('替换为')), content = node('div', '', 'source');
    const suggestions = node('div', '', 'suggestions');
    info.textContent = tr('Alpha 补全　Ctrl + 空格　　·　　定位错误　F8');
    const initial = data.body.replaceAll('\r\n','\n');
    input.value = hooks.restore ?? initial;
    input.spellcheck = false;
    input.autocapitalize = 'off';
    input.setAttribute('autocorrect', 'off');
    input.wrap = 'off';
    input.ariaLabel = tr('Simai 谱面文本');
    let current = input.value, offsets, rows, report, timer, options, choice, resolved, busy;
    let undo = [], redo = [];
    let playing, visibleFrom, markedRow, markedNumber, followTimer, composing = false;
    let knownTop = 0, knownLeft = 0, knownCaret = -1;
    function rememberScroll() {
        knownTop = input.scrollTop;
        knownLeft = input.scrollLeft;
    }
    // 原生滚动条不一定给 textarea 发送指针事件。区分用户滚动与播放跟随自身的异步 scroll。
    function manualScroll() {
        clearTimeout(followTimer);
        // 同一长音符不会重复派发位置变化。计时结束后主动恢复当前高亮的可见性。
        followTimer = setTimeout(() => {
            followTimer = undefined;
            if (input.matches(':active')) { manualScroll(); return; }
            if (playing && !composing && !options) markPosition(true);
        }, 1500);
    }
    function detectScroll() {
        if (input.scrollTop === knownTop && input.scrollLeft === knownLeft) return;
        rememberScroll();
        if (playing) manualScroll();
    }
    const marker = node('span', '', 'playing-cell');
    marker.ariaHidden = 'true';
    const saveButton = docked ? button(tr('保存'), () => finish(true)) : null;
    function parse() {
        clearTimeout(timer);
        try { report = JSON.parse(studio.CheckBody(data.source, data.level, input.value)); }
        catch (e) { report = { errors: [{ message: e.message, offset: 0 }] }; }
        update();
    }
    // 选区的活动端跟随 Shift 和反向拖选。行列由 .NET 映射回含 CRLF 的谱面原文。
    function caret() {
        return input.selectionDirection === 'backward' ? input.selectionStart : input.selectionEnd;
    }
    function location() {
        const pos = caret();
        let lo = 0, hi = offsets.length;
        while (lo + 1 < hi) {
            const mid = (lo + hi) >> 1;
            if (offsets[mid] > pos) hi = mid;
            else lo = mid;
        }
        return [lo, pos - offsets[lo]];
    }
    function reportCaret() {
        if (!docked || !offsets || knownCaret === caret()) return;
        knownCaret = caret();
        studio.ScriptCaret(id, ...location());
        hooks.refresh();
    }
    // 复用已着色的文本节点测量字形，制表符、中文注释和缩放不依赖假定的字符宽度。
    function markPosition(follow = false) {
        markedRow?.classList.remove('playing-row');
        markedNumber?.classList.remove('playing-row');
        marker.remove();
        if (!playing || report?.errors.length || !input.clientWidth) return;
        const { row, column, length } = playing;
        if (!rows[row] || column + length > rows[row].length) return;
        if (follow) {
            const step = parseFloat(getComputedStyle(input).lineHeight);
            const y = 6 + row * step;
            if (y < input.scrollTop || y + step > input.scrollTop + input.clientHeight) {
                input.scrollTop = Math.max(0, y - input.clientHeight / 3);
                rememberScroll();
                update(false);
            }
        }
        markedRow = ink.children[row - visibleFrom];
        markedNumber = lines.children[row - visibleFrom];
        if (!markedRow || !markedNumber) return;
        markedRow.classList.add('playing-row');
        markedNumber.classList.add('playing-row');
        const range = document.createRange();
        function endpoint(at, start) {
            const spans = markedRow.children;
            let lo = 0, hi = spans.length;
            while (lo + 1 < hi) {
                const mid = (lo + hi) >> 1;
                if (spans[mid].column <= at) lo = mid;
                else hi = mid;
            }
            const span = spans[lo];
            if (start) range.setStart(span.firstChild, at - span.column);
            else range.setEnd(span.firstChild, at - span.column);
        }
        endpoint(column, true);
        endpoint(column + length, false);
        const bounds = markedRow.getBoundingClientRect(), glyphs = range.getBoundingClientRect();
        const scale = bounds.width / markedRow.offsetWidth;
        const x = (glyphs.left - bounds.left) / scale, width = glyphs.width / scale;
        marker.style.left = x + 'px';
        marker.style.width = width + 'px';
        markedRow.append(marker);
        if (follow && (x < input.scrollLeft || x + width + 24 > input.scrollLeft + input.clientWidth)) {
            input.scrollLeft = Math.max(0, x - Math.max(0, (input.clientWidth - width - 24) / 3));
            rememberScroll();
            positionInk();
        }
    }
    function positionInk() {
        const top = visibleFrom * parseFloat(getComputedStyle(input).lineHeight) - input.scrollTop;
        ink.style.setProperty('--scroll-x', input.scrollLeft + 'px');
        ink.style.transform = 'translate(' + -input.scrollLeft + 'px,' + top + 'px)';
        lines.style.transform = 'translateY(' + top + 'px)';
    }
    function update(drawMarker = true) {
        if (!offsets) return;
        reportCaret();
        const [line, col] = location();
        const dirty = docked && studio.HasChanges();
        saveButton?.classList.toggle('primary', dirty);
        status.textContent = tr('行 ') + (line+1) + tr('　列 ') + (col+1) + '　　 /　　 ' +
            (!report ? tr('检查中…') : report.errors.length ? report.errors[0].message : report.count + tr(' 物件')) +
            (docked ? (dirty ? tr('　　 ·　 未保存') : tr('　　 ·　 已保存')) : input.value !== initial ? tr('　　 ·　 已修改') : '');
        status.classList.toggle('error', !!report?.errors.length);
        const step = parseFloat(getComputedStyle(input).lineHeight);
        const from = Math.max(0, Math.floor(input.scrollTop/step)-1);
        visibleFrom = from;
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
                span.column = p;
                span.style.color = '#' + palette[kind];
                lineNode.append(span);
                p = q;
            }
            numbers.append(num);
            fragment.append(lineNode);
        }
        ink.replaceChildren(fragment);
        lines.replaceChildren(numbers);
        ink.style.width = input.scrollWidth + 'px';
        positionInk();
        if (docked && drawMarker) markPosition();
    }
    function changed(record = true) {
        let result = null;
        if (docked && record) {
            result = JSON.parse(studio.ScriptChanged(id, input.value));
            if (!result) {
                const at = Math.max(0, input.selectionStart + current.length - input.value.length);
                input.value = current;
                report = { errors: [{ message: tr('这里只能编辑当前难度正文，完整谱面请使用「打开项目」'), offset: at }] };
                move(at);
                return;
            }
        }
        if (!docked && record && input.value !== current) {
            undo.push({ text: current, at: input.selectionStart + current.length - input.value.length });
            if (undo.length > 150) undo.shift();
            redo = [];
        }
        current = input.value;
        knownCaret = -1;
        rememberScroll();
        rows = current.split('\n');
        let offset = 0;
        offsets = rows.map(line => { const at = offset; offset += line.length+1; return at; });
        if (record) hooks.recover?.(current === initial ? null : current, data);
        report = null;
        clearTimeout(timer);
        if (docked) {
            report = result;
            hooks.refresh();
        } else timer = setTimeout(parse, 180);
        update();
    }
    function move(start, end = start) {
        input.focus();
        input.setSelectionRange(Math.max(0,start), Math.max(0,end));
        input.scrollTop = Math.max(0, location()[0]*parseFloat(getComputedStyle(input).lineHeight)-input.clientHeight/2);
        rememberScroll();
        update();
    }
    function history(forward = false) {
        if (docked) {
            const next = studio.ScriptHistory(id, forward).replaceAll('\r\n', '\n');
            if (next === current) return;
            // 使用整份文档的撤销栈，光标跟随发生变化的正文。
            let first = 0, suffix = 0;
            while (first < next.length && current[first] === next[first]) first++;
            while (suffix < Math.min(current.length, next.length) - first && current.at(-1-suffix) === next.at(-1-suffix)) suffix++;
            input.value = next;
            options = null;
            showChoices();
            changed(false);
            parse();
            move(next.length - suffix);
            return;
        }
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
        else status.textContent = tr('未找到匹配的内容');
    }
    function formatMeasures() {
        if (composing) return;
        parse();
        if (report?.errors.length) { locateError(); return; }
        const direction = input.selectionDirection;
        const result = JSON.parse(studio.FormatMeasures(input.value, input.selectionStart, input.selectionEnd));
        if (result.text !== input.value) {
            options = null;
            showChoices();
            input.value = result.text;
            changed();
        }
        move(result.start, result.end);
        input.setSelectionRange(result.start, result.end, direction);
    }
    function replaceAll() {
        if (!search.value) return;
        const at = input.selectionStart;
        input.value = input.value.split(search.value).join(replace.value);
        changed();
        move(at);
    }
    function locateError(previous = false) {
        parse();
        const err = previous === true
            ? report.errors.findLast(e => e.offset < input.selectionStart) || report.errors.at(-1)
            : report.errors.find(e => e.offset > input.selectionStart) || report.errors[0];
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
            suggestions.append(button(tr(c.Label) + '　　 ' + c.Example, () => applyChoice(i+from), choice === i+from ? 'primary' : ''));
    }
    function applyChoice(i) {
        input.setRangeText(options.Choices[i].Example, options.Start, options.End, 'end');
        options = null;
        showChoices();
        changed();
        input.focus();
    }
    function command(code, flags = 0) {
        studio.Keyboard(code, flags, true, false);
        studio.Keyboard(code, flags, false, false);
        hooks.refresh?.();
    }
    function locate(play) {
        if (play) hooks.unlock();
        studio.ScriptLocate(id, ...location(), play);
        if (play && report?.errors.length) locateError();
        hooks.refresh();
    }
    async function finish(save) {
        if (docked) { command('S', 1); return; }
        if (busy) return;
        parse();
        if (report.errors.length) {
            if (!save || await confirmAction(tr('谱面有语法错误'), report.errors[0].message, tr('跳转并修复'))) {
                const start = report.errors[0].offset;
                move(start, start + 1);
            }
            return;
        }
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
        if (await confirmAction(tr('放弃文本修改？'), tr('尚未应用的谱面文本将被丢弃。'), tr('放弃更改'))) {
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
    if (docked) {
        input.addEventListener('selectionchange', reportCaret);
        input.onclick = e => {
            if (input.selectionStart === input.selectionEnd && e.offsetX < input.clientWidth && e.offsetY < input.clientHeight) locate(false);
        };
        input.addEventListener('scroll', detectScroll);
        dialog.addEventListener('saved', update);
        dialog.addEventListener('playhead', event => {
            const [owner, row, column, length] = event.detail.split(',').map(Number);
            if (owner !== id) return;
            detectScroll();
            playing = length ? { row, column, length } : null;
            markPosition(!composing && !options && followTimer === undefined);
        });
        input.addEventListener('wheel', manualScroll, { passive: true });
        input.addEventListener('pointermove', event => { if (event.buttons) manualScroll(); });
        input.addEventListener('compositionstart', () => { composing = true; });
        input.addEventListener('compositionend', () => { composing = false; });
    }
    input.onpointerdown = () => { options = null; showChoices(); };
    search.onkeydown = e => { if (e.key === 'Enter') find(); };
    dialog.addEventListener('keydown', e => {
        if (e.isComposing) return;
        const ctrl = e.ctrlKey || e.metaKey;
        if (docked && /^F([1-6]|10|11)$/.test(e.code)) {
            if (e.code === 'F5') hooks.unlock();
            if (!e.repeat) command(e.code);
        }
        else if (docked && ctrl && e.code === 'Enter') { if (!e.repeat) locate(true); }
        else if (docked && ctrl && e.code === 'KeyT') command(e.code.slice(3), 1);
        else if (docked && e.code === 'Escape') {
            if (options) { options = null; showChoices(); }
            else e.target.blur();
        }
        else if (ctrl && e.code === 'KeyS') finish(true);
        else if (ctrl && e.code === 'KeyF') e.shiftKey ? formatMeasures() : search.focus();
        else if (e.code === 'F8') locateError(e.shiftKey);
        else if (e.target !== input) return;
        else if (ctrl && e.code === 'Space') suggest(true);
        else if (ctrl && ['KeyZ','KeyY'].includes(e.code)) history(e.shiftKey || e.code === 'KeyY');
        else if (options && ['ArrowDown','ArrowUp'].includes(e.key)) {
            choice = (choice + (e.key === 'ArrowDown' ? 1 : -1) + options.Choices.length) % options.Choices.length;
            showChoices();
        } else if (options && ['Tab','Enter'].includes(e.key)) applyChoice(choice);
        else return;
        e.preventDefault();
        if (docked) e.stopPropagation();
    });
    bar.append(search, replace, button(tr('查找下一个'), find), button(tr('全部替换'), replaceAll),
        button(tr('撤销'), () => history()), button(tr('重做'), () => history(true)));
    content.append(ink, lines, input, suggestions);
    body.append(bar, content);
    const format = button(tr('格式化'), formatMeasures);
    format.title = tr('按小节换行    Ctrl + Shift + F');
    foot.append(format);
    if (docked) foot.append(button(tr('定位错误'), locateError), button(tr('从光标试听'), () => locate(true)),
        saveButton);
    else {
        foot.append(button(tr('保存　Ctrl S'), () => finish(true)));
        foot.append(button(tr('完成'), () => finish(false), 'primary'));
    }
    if (docked) dialog.addEventListener('languagechange', () => {
        // 保留文本、滚动位置、光标及撤销栈，只更新控件标题。
        search.placeholder = search.ariaLabel = tr('查找　Ctrl + F');
        replace.placeholder = replace.ariaLabel = tr('替换为');
        input.ariaLabel = tr('Simai 谱面文本');
        info.textContent = tr('Alpha 补全　Ctrl + 空格　　·　　定位错误　F8');
        format.title = tr('按小节换行    Ctrl + Shift + F');
        const keys = ['查找下一个','全部替换','撤销','重做','格式化','定位错误','从光标试听','保存'];
        const actions = [...bar.querySelectorAll('button'), ...foot.querySelectorAll('button')];
        actions.forEach((b,i) => { b.textContent = tr(keys[i]); });
        parse();
    });
    changed(false);
    const start = data.body.slice(0,data.offset).replaceAll('\r\n','\n').length;
    move(start, data.selectError ? start + (input.value.codePointAt(start) > 0xffff ? 2 : 1) : start);
    parse();
    const observer = new ResizeObserver(() => { if (docked || dialog.open) update(); });
    observer.observe(content);
    dialog.addEventListener('close', () => observer.disconnect(), { once: true });
    return () => { observer.disconnect(); clearTimeout(timer); clearTimeout(followTimer); dialog.remove(); };
}
