import { studio } from './core.js';
import { panel, field, button, node, confirmAction } from './dialogs.js';

const palette = ['ffffff','94b5a9','83d7ff','66ffcc','ffd966','8ce8d6','ff9ac8','83d7ff','ff847b','c4a1ff',
    'c4a1ff','ffd966','66ffcc','c4a1ff','ff9ac8','ffd966','83ceff','caeedc','ffce96','ff6888'];

export function openText({ id, data }, hooks) {
    const docked = !!hooks.pane;
    const { body, dialog, info, status, foot } = hooks.pane ?? panel('Simai    /    ' + data.difficulty, 'code');
    const input = node('textarea'), lines = node('pre'), ink = node('pre'), bar = node('div', '', 'find');
    const search = field('查找　Ctrl + F'), replace = field('替换为'), content = node('div', '', 'source');
    const suggestions = node('div', '', 'suggestions');
    const preview = docked && data.preview;
    if (docked && data.plus) {
        const tabs = node('div', '', 'source-tabs');
        for (const [label, standard] of [['Alpha+ 编辑',false],['标准 Simai 预览',true]]) {
            const tab = button(label, () => {
                flushDraft();
                if (standard === preview) { input.focus(); return; }
                if (report?.errors.length) { locateError(); return; }
                studio.ScriptView(id, input.selectionStart, standard);
            }, standard === preview ? 'primary' : '');
            tab.setAttribute('aria-pressed', String(standard === preview));
            tabs.append(tab);
        }
        dialog.querySelector('header').prepend(tabs);
        dialog.classList.add('project-code');
        info.textContent = data.summary;
        info.title = data.difficulty;
    } else info.textContent = 'Alpha 补全　Ctrl + 空格　　·　　定位错误　F8';
    const initial = data.body.replaceAll('\r\n','\n');
    input.value = hooks.restore ?? initial;
    input.readOnly = !!preview;
    input.spellcheck = false;
    input.autocapitalize = 'off';
    input.setAttribute('autocorrect', 'off');
    input.wrap = 'off';
    input.ariaLabel = 'Simai 谱面文本';
    let current = input.value, offsets, rows, report, timer, options, choice, resolved, busy;
    const batchProject = docked && data.plus && !preview;
    const lifetime = new AbortController();
    let pending = false, committed = current, highlighted;
    let undo = [], redo = [];
    let playing, visibleFrom, markedRow, markedNumber, followTimer, composing = false;
    let knownTop = 0, knownLeft = 0;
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
    const saveButton = docked ? button('保存', () => finish(true)) : null;
    function parse() {
        clearTimeout(timer);
        try { report = JSON.parse(data.plus ? studio.ScriptReport(id) : studio.CheckBody(data.source, data.level, input.value)); }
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
        const [line, col] = location();
        if (data.plus && report?.summary) info.textContent = report.summary;
        const dirty = docked && (pending || studio.HasChanges());
        saveButton?.classList.toggle('primary', dirty);
        status.textContent = '行 ' + (line+1) + '　列 ' + (col+1) + '　　 /　　 ' +
            (!report ? '检查中…' : report.errors.length ? report.errors[0].message : report.count + ' 物件') +
            (docked ? (dirty ? '　　 ·　 未保存' : '　　 ·　 已保存') : input.value !== initial ? '　　 ·　 已修改' : '');
        status.classList.toggle('error', !!report?.errors.length);
        const step = parseFloat(getComputedStyle(input).lineHeight);
        const from = Math.max(0, Math.floor(input.scrollTop/step)-1);
        visibleFrom = from;
        const to = Math.min(rows.length, from + Math.ceil(input.clientHeight/step) + 4);
        const start = offsets[from] ?? 0, end = offsets[to] ?? input.value.length;
        // 同一视区只需按文本变化重新着色，保留跨行注释和引号的完整语境。
        if (highlighted?.start !== start || highlighted.end !== end)
            highlighted = { start, end, kinds: studio.Highlight(current, start, end-start) };
        const kinds = highlighted.kinds;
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
    function flushDraft() {
        if (!pending) return;
        clearTimeout(timer);
        const result = JSON.parse(studio.ScriptChanged(id, current));
        pending = false;
        if (!result) {
            const at = Math.max(0, input.selectionStart + committed.length - current.length);
            input.value = committed;
            changed(false);
            report = { errors: [{ message: '这里只能编辑当前难度正文，完整谱面请使用「打开项目」', offset: at }] };
            move(at);
            return;
        }
        committed = current;
        report = result;
        hooks.refresh();
        update();
    }
    function changed(record = true) {
        if (preview && record) { input.value = current; return; }
        if (!docked && record && input.value !== current) {
            undo.push({ text: current, at: input.selectionStart + current.length - input.value.length });
            if (undo.length > 150) undo.shift();
            redo = [];
        }
        current = input.value;
        highlighted = null;
        rememberScroll();
        rows = current.split('\n');
        let offset = 0;
        offsets = rows.map(line => { const at = offset; offset += line.length+1; return at; });
        if (record) hooks.recover?.(current === initial ? null : current, data);
        report = null;
        clearTimeout(timer);
        if (docked) {
            pending = record;
            if (!record) committed = current;
            else if (batchProject && Math.max(current.length,committed.length) >= 32768) {
                // 大谱只在连续输入停顿后展开一次。切页、定位、保存与撤销会先同步最后一笔。
                if (!composing) timer = setTimeout(flushDraft, 240);
            } else { flushDraft(); return; }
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
        if (preview) return;
        if (docked) {
            flushDraft();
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
        else status.textContent = '未找到匹配的内容';
    }
    function replaceAll() {
        if (!search.value) return;
        const at = input.selectionStart;
        input.value = input.value.split(search.value).join(replace.value);
        changed();
        move(at);
    }
    function locateError(previous = false) {
        flushDraft();
        parse();
        const err = previous === true
            ? report.errors.findLast(e => e.offset < input.selectionStart) || report.errors.at(-1)
            : report.errors.find(e => e.offset > input.selectionStart) || report.errors[0];
        if (err) move(err.offset, err.offset+1);
    }
    function suggest(manual) {
        if (preview) return;
        options = JSON.parse(studio.Complete(manual ? input.value : null, input.selectionStart, input.selectionEnd, manual));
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
    function command(code, flags = 0) {
        flushDraft();
        studio.Keyboard(code, flags, true, false);
        studio.Keyboard(code, flags, false, false);
        hooks.refresh?.();
    }
    function locate(play) {
        flushDraft();
        if (play) hooks.unlock();
        studio.ScriptLocate(id, input.selectionStart, play);
        if (play && report?.errors.length) locateError();
        hooks.refresh();
    }
    async function finish(save) {
        if (docked) {
            flushDraft();
            if (data.plus && report?.errors.length) { locateError(); return; }
            command('S', 1); return;
        }
        if (busy) return;
        parse();
        if (report.errors.length) {
            if (!save || await confirmAction('谱面有语法错误', report.errors[0].message, '跳转并修复')) {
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
    if (docked) {
        input.onclick = e => {
            if (e.offsetX < input.clientWidth && e.offsetY < input.clientHeight) locate(false);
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
        input.addEventListener('compositionend', () => {
            composing = false;
            if (pending) { clearTimeout(timer); timer = setTimeout(flushDraft, 240); }
        });
        if (batchProject) {
            const capture = { capture:true, signal:lifetime.signal };
            input.addEventListener('blur', flushDraft);
            input.addEventListener('paste', flushDraft);
            window.addEventListener('pointerdown', e => { if (!dialog.contains(e.target)) flushDraft(); }, capture);
            for (const name of ['drop','beforeunload','pagehide']) window.addEventListener(name, flushDraft, capture);
            document.addEventListener('visibilitychange', () => { if (document.hidden) flushDraft(); }, capture);
        }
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
        else if (ctrl && e.code === 'KeyF') search.focus();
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
    if (preview) {
        bar.classList.add('read-only');
        bar.append(search, button('查找下一个',find), node('span','只读　·　点击反查图层'));
    } else bar.append(search, replace, button('查找下一个', find), button('全部替换', replaceAll),
        button('撤销', () => history()), button('重做', () => history(true)));
    content.append(ink, lines, input, suggestions);
    body.append(bar, content);
    if (docked) foot.append(...(preview ? [] : [button('定位错误', locateError)]), button('从光标试听', () => locate(true)),
        saveButton);
    else {
        foot.append(button('保存　Ctrl S', () => finish(true)));
        foot.append(button('完成', () => finish(false), 'primary'));
    }
    changed(false);
    const start = data.body.slice(0,data.offset).replaceAll('\r\n','\n').length;
    move(start, data.selectError ? start + (input.value.codePointAt(start) > 0xffff ? 2 : 1) : start);
    parse();
    const observer = new ResizeObserver(() => { if (docked || dialog.open) update(); });
    observer.observe(content);
    dialog.addEventListener('close', () => observer.disconnect(), { once: true });
    return () => { lifetime.abort(); observer.disconnect(); clearTimeout(timer); clearTimeout(followTimer); dialog.remove(); };
}
