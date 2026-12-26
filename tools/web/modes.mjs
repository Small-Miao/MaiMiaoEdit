import { withBrowser, openExample, waitWorkspace } from './browser.mjs';
import { mkdir } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import assert from 'node:assert/strict';

const dir = process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot';
await mkdir('artifacts/web', { recursive:true });
await withBrowser(dir, '/', async ({ call, evaluate, waitFor, url, screenshot, reload }) => {
    const snapshot = () => evaluate("import('./core.js').then(({studio}) => JSON.parse(studio.Snapshot(false)))");
    const pref = () => evaluate("JSON.parse(localStorage.getItem('maieditor.preferences')).EditorMode");
    const textPane = 'document.querySelector(".simai-pane textarea")';
    const capture = async name => { await delay(400); await screenshot('artifacts/web/mode-' + name + '.png'); };
    async function click(x, y) {
        for (const type of ['mousePressed','mouseReleased'])
            await call('Input.dispatchMouseEvent', { type, x, y, button:'left', clickCount:1 });
        await delay(420);
    }
    async function key(code, modifiers = 0) {
        for (const type of ['rawKeyDown','keyUp']) await call('Input.dispatchKeyEvent', { type, code,
            key: code.replace(/^Key/, ''), modifiers });
        await delay(220);
    }
    await call('Emulation.setDeviceMetricsOverride', { width:1280, height:800, deviceScaleFactor:1, mobile:false });
    await call('Page.addScriptToEvaluateOnNewDocument', { source:`
        const raf = requestAnimationFrame;
        window.requestAnimationFrame = fn => raf(t => { if (!window.manual) fn(t); });
    ` });
    await call('Page.navigate',{ url });
    const ready = 'document.documentElement.dataset.ready === "true"';
    await waitFor(ready);
    assert.equal(await evaluate('document.title'), 'MaiEditor', '网页标题只显示 MaiEditor');
    await capture('wizard');
    assert.equal(await pref(), 0);
    await key('Escape');
    assert.equal(await pref(), 0, '初次引导不能误跳过');
    await click(826,523);
    await capture('welcome');
    await click(911,605);
    assert.equal(await pref(), 2);
    await openExample(evaluate);
    await waitFor('!!' + textPane);
    const original = await snapshot();
    assert.equal(original.page, 5);
    await call('Input.dispatchMouseEvent', { type:'mouseMoved', x:981, y:194 });
    await capture('split');
    const saveActive = () => evaluate("document.querySelector('.simai-pane footer button:last-child').classList.contains('primary')");
    assert.equal(await saveActive(),false,'未编辑的示例保存按钮保持次级状态');
    assert.ok(await evaluate(`(() => {
        const text = ${textPane}, parent = text.closest('.simai-pane');
        const box = parent.getBoundingClientRect(), area = text.getBoundingClientRect();
        return getComputedStyle(parent).opacity === '1' && area.height > 280 &&
            document.elementFromPoint(area.left + 80, area.top + 35) === text &&
            Math.abs(box.width - innerWidth / 2) < 2 && box.left === 0 &&
            box.top > 140 && box.bottom < innerHeight - 30;
    })()`), '左侧文本必须可见、可点击，且不覆盖右侧预览或播放栏');
    const edit = value => evaluate(`(() => {
        const t = ${textPane};
        t.value = ${JSON.stringify(value)};
        t.dispatchEvent(new InputEvent('input',{bubbles:true}));
    })()`);
    await evaluate(textPane + '.focus()');
    await edit('(150){8}1z9[4:1],E');
    await waitFor('!!document.querySelector(".simai-pane .error")');
    await key('KeyS', 2);
    await waitFor('document.querySelector(".simai-pane").hidden');
    await key('Enter');
    await waitFor('document.activeElement === ' + textPane);
    assert.equal(await evaluate(textPane + '.selectionEnd - ' + textPane + '.selectionStart'), 1, '跳转修复选中语法错误');
    assert.match((await snapshot()).text, /1z9/);
    await edit('(150){8}1z5[4:1],2,3,E');
    assert.match((await snapshot()).text, /1z5/);
    async function toggleFollow() {
        await click(254,16);
        await waitFor('!!document.querySelector(".prefs[open]")');
        const enabled = await evaluate(`(() => {
            const box = [...document.querySelectorAll('.prefs [role="switch"]')].find(b => b.textContent.includes('Simai'));
            box.click();
            document.querySelector('.prefs').close();
            return box.ariaChecked;
        })()`);
        await delay(300);
        return enabled;
    }
    async function clickText(at) {
        await evaluate(`(() => {
            const t = ${textPane};
            t.focus();
            t.setSelectionRange(${at},${at});
            t.dispatchEvent(new MouseEvent('click',{bubbles:true, clientX:t.getBoundingClientRect().left+30,
                clientY:t.getBoundingClientRect().top+12}));
        })()`);
        await delay(120);
    }
    const second = '(150){8}1z5[4:1],'.length;
    assert.equal(await toggleFollow(), 'false', 'Simai 默认点击定位，可在设置中关闭');
    const heldTime = (await snapshot()).position;
    await clickText(second);
    assert.equal((await snapshot()).position,heldTime,'关闭跟随后点击不跳转');
    await evaluate(textPane + '.setSelectionRange(8,8)');
    await key('Enter',2);
    const before = (await snapshot()).position;
    assert.ok(await evaluate('!!document.querySelector(".simai-pane .playing-cell")'), '真实试听显示当前格');
    await delay(290);
    await key('Enter',2);
    const paused = (await snapshot()).position;
    assert.ok(paused > before + 160, '从光标开始播放');
    await delay(130);
    assert.equal((await snapshot()).position, paused, '再次按 Ctrl+Enter 暂停');
    assert.equal(await evaluate('!!document.querySelector(".simai-pane .playing-cell")'), false, '暂停清除当前格');
    assert.equal(await toggleFollow(), 'true');
    await clickText(second);
    assert.equal(Math.round((await snapshot()).position),200,'重新开启后点击移动播放时间');
    await capture('valid');
    assert.equal(await saveActive(),true,'修改正文后保存按钮高亮');
    await key('F5');
    assert.ok((await snapshot()).full && await evaluate('document.querySelector(".simai-pane").hidden'));
    await key('Escape');
    await waitFor('document.activeElement === ' + textPane);
    await key('Enter',2);
    const resumed = await snapshot();
    await delay(180);
    assert.equal((await snapshot()).position, resumed.position, '退出预览后可以从文本区暂停');
    const valid = await snapshot();
    await edit('(150){8}1,E\n&inote_2=unexpected');
    assert.equal((await snapshot()).text, valid.text);
    assert.equal(await evaluate(textPane + '.value'), '(150){8}1z5[4:1],2,3,E');
    await key('KeyZ',2);
    assert.match((await snapshot()).text,/1z9/);
    await key('KeyY',2);
    assert.equal((await snapshot()).text, valid.text);
    await key('KeyZ',2);
    await key('F6');
    await waitWorkspace(waitFor, 1);
    assert.equal((await snapshot()).page, 1);
    assert.equal(await pref(), 1);
    await key('KeyY',2);
    assert.equal((await snapshot()).text, valid.text, '从 VM 重做刚在 Simai 撤销的修改');
    await key('KeyZ',2);
    assert.match((await snapshot()).text,/1z9/);
    await key('KeyZ',2);
    assert.equal((await snapshot()).text, original.text);
    // 第一条是普通零等待提示，筛选无理后应跳到第一个重叠物件，保留原本的保存和打包路径。
    await click(1150, 17);
    await waitFor('!!' + textPane);
    const beforeOverlap = '(120){8}3-7[0##8:1],,,1h[4:2],';
    await edit(beforeOverlap + '1,2,3,1h[4:2],1,E');
    await click(928,16);
    assert.equal((await snapshot()).page,4);
    await click(1220,266);
    assert.ok(await evaluate("import('./core.js').then(({studio}) => studio.CanSave() && JSON.parse(studio.Snapshot(true)).text.includes('1h[4:2]'))"),
        '无理警告不阻止保存和导出');
    await click(1217,609);
    await capture('verify');
    await click(1222,317);
    await waitFor('!!' + textPane);
    assert.equal((await snapshot()).page,5);
    assert.equal(await evaluate(textPane + '.selectionStart'), beforeOverlap.length, '无理筛选排除普通警告，定位原文');
    await key('KeyZ',2);
    assert.equal((await snapshot()).text,original.text);
    await key('F6');
    await click(1150, 17);
    await waitFor('!!' + textPane);
    assert.equal(await pref(), 2);
    await click(727,16);
    assert.equal((await snapshot()).page, 2);
    await click(794,16);
    await waitFor('!!' + textPane);
    await click(557,16);
    await waitFor('document.querySelector(".simai-pane").hidden');
    await key('Escape');
    await waitFor('!document.querySelector(".simai-pane").hidden');
    assert.equal((await snapshot()).text,original.text);
    // 点击两端的光标标签显式定位，关闭文字跟随时也保留反向选区和正文焦点。
    assert.equal(await toggleFollow(), 'false');
    await edit('(120){4}1,2,3,4,5,6,7,8,1,2,3,4,E');
    const jumpEdge = async (right, at, expected) => {
        const point = await evaluate(`(async () => {
            const {scene} = await import('./canvas.js'), t = ${textPane};
            t.focus();
            t.setSelectionRange(${at},${at+1},'backward');
            t.dispatchEvent(new Event('selectionchange'));
            const c = document.querySelector('#studio').getBoundingClientRect();
            return {x:c.left + (${right} ? scene.w-155-25 : 28+25)*c.width/scene.w, y:c.top+48*c.height/scene.h};
        })()`);
        await delay(160);
        await call('Input.dispatchMouseEvent',{ type:'mouseMoved', ...point });
        await capture('edge-' + (right?'right':'left'));
        await click(point.x,point.y);
        assert.equal(Math.round((await snapshot()).position),expected,'边缘标签定位到文本选区活动端');
        assert.ok(await evaluate(`document.activeElement === ${textPane} && ${textPane}.selectionStart === ${at} && ${textPane}.selectionEnd === ${at+1}`),
            '边缘跳转保留文本焦点与选区');
    };
    await jumpEdge(true,30,5500);
    await jumpEdge(false,8,0);
    assert.equal(await toggleFollow(), 'true');
    // 真实试听之外，逐帧检查同押、空拍、变速和滚动，不依赖浏览器调度速度。
    await evaluate('window.manual=true');
    await edit('(120){8}1/5,，\n(240)3h[4:1],4,E');
    await evaluate(textPane + '.focus()');
    await evaluate(textPane + '.setSelectionRange(8,11)');
    const frame = async (ms, running=true) => evaluate(`(async () => {
        const {studio} = await import('./core.js');
        const c = document.querySelector('#studio'), text = ${textPane};
        studio.Frame(performance.now(),c.clientWidth,c.clientHeight,${ms},${running});
        await Promise.resolve();
        const mark = document.querySelector('.simai-pane .playing-cell');
        if (!mark) return null;
        const r = mark.getBoundingClientRect(), view = text.getBoundingClientRect();
        const row = document.querySelector('.simai-pane pre:nth-child(2) .playing-row').textContent;
        return { row:Number(row), width:r.width, x:r.x,
            inView:r.left >= view.left && r.right <= view.right && r.top >= view.top && r.bottom <= view.bottom,
            start:text.selectionStart, end:text.selectionEnd, focus:document.activeElement === text,
            underline:getComputedStyle(mark).boxShadow !== 'none' };
    })()`);
    // 在固定播放位置移动文字选区。按紫色标记底色读取实际画布，不依赖测试专用接口。
    async function cursor(start, end, direction) {
        await evaluate(`(() => {
            const t = ${textPane};
            t.setSelectionRange(${start},${end},'${direction}');
            t.dispatchEvent(new Event('selectionchange'));
        })()`);
        await frame(0,false);
        return evaluate(`(async () => {
            const { scene } = await import('./canvas.js');
            const c = document.querySelector('#studio'), g = c.getContext('2d');
            const y = Math.round(42 * c.height / scene.h), row = g.getImageData(0,y,c.width,1).data;
            const hits = [];
            for (let i=0; i<row.length; i+=4)
                if (row[i] === 203 && row[i+1] === 183 && row[i+2] === 255) hits.push(i/4);
            return hits.length < 10 ? -1 : hits[Math.floor(hits.length/2)];
        })()`);
    }
    const head = await cursor(8,12,'backward'), next = await cursor(8,12,'forward'), same = await cursor(8,11,'forward');
    assert.ok(head > 0 && next > head && Math.abs(head-same) <= 1,
        '文字选择活动端跨过分隔符才移动编辑标记 ' + JSON.stringify({head,next,same}));
    await capture('caret');
    const first = await frame(10), comma = await frame(250), hold = await frame(500), tap = await frame(625);
    assert.deepEqual([first?.row,comma?.row,hold?.row,tap?.row],[1,1,2,2], '播放行跟随变速和换行');
    assert.ok(first.width > tap.width * 2.9 && comma.x > first.x && hold.width > first.width * 2,
        '标记覆盖完整同押、全角空拍和 Hold');
    for (const hit of [first, comma, hold, tap])
        assert.ok(hit.inView && hit.start === 8 && hit.end === 11 && hit.focus && hit.underline, '保留输入焦点和选区 ' + JSON.stringify(hit));
    assert.equal(await frame(750), null, '末格结束隐藏');
    await frame(550);
    await capture('playhead');
    await edit('(120){8}1,\n' + '\n'.repeat(40) + ' '.repeat(140) + '2/6,E');
    await evaluate(textPane + '.setSelectionRange(0,0)');
    const far = await frame(260);
    assert.ok(far?.inView && far.row === 42 && far.start === 0 && far.end === 0, '跨屏和长行跟随播放，光标保留 ' + JSON.stringify(far));
    assert.ok((await frame(0))?.inView, '回跳后可见');
    // 原生滚动条交由浏览器处理。使用真实指针拖离轨道并点击空白区，检查播放跟随不会抢回位置。
    await edit('(120){8}1,\n' + '2,\n'.repeat(220) + 'E');
    await evaluate(`${textPane}.setSelectionRange(8,10);${textPane}.scrollTop=0;`);
    await frame(0);
    const rail = await evaluate(`(() => {
        const t = ${textPane}, b = t.getBoundingClientRect(), scale = b.width/t.offsetWidth;
        return { x:b.right - Math.max(4, (t.offsetWidth-t.clientWidth)*scale/2), y:b.top,
            height:b.height, scale, width:t.offsetWidth-t.clientWidth, last:t.scrollHeight-t.clientHeight };
    })()`);
    assert.ok(rail.last > 3000, '长谱应按实际行数滚动');
    const thumb = rail.y + 24*rail.scale;
    const drag = (type,x,y) => call('Input.dispatchMouseEvent', { type,x,y,button:'left',
        buttons:type === 'mouseReleased'?0:1,clickCount:1 });
    await drag('mousePressed',rail.x,thumb);
    for (let i=1;i<=8;i++)
        await drag('mouseMoved',rail.x-3*i,thumb+rail.height*i/8);
    await drag('mouseReleased',rail.x-24,thumb+rail.height);
    await delay(160);
    await frame(10);
    const bottom = await evaluate(textPane+'.scrollTop');
    assert.ok(bottom > rail.last*.9, '拖动后停在末尾 ' + JSON.stringify({rail,bottom}));
    await click(rail.x, rail.y+rail.height*.35);
    const afterClick = await evaluate(textPane+'.scrollTop');
    assert.ok(afterClick > 0 && afterClick < bottom, '点击滚动条轨道上翻');
    assert.equal(await evaluate(textPane+'.selectionStart+":"+ '+textPane+'.selectionEnd'), '8:10', '滚动不改动正文选区');
    await waitFor(textPane+'.scrollTop < 10');
    assert.ok((await frame(20))?.inView && (await evaluate(textPane+'.scrollTop')) < 10, '手动滚动结束后恢复播放跟随');
    await edit('(120){8}1,' + '2,'.repeat(400) + 'E');
    await frame(0, false);
    const horizontal = await evaluate(`(() => {
        const t = ${textPane}, b = t.getBoundingClientRect(), scale = b.width/t.offsetWidth;
        t.setSelectionRange(8,10);
        t.scrollLeft=0;
        return { x:b.left + 22*scale, y:b.bottom - (t.offsetHeight-t.clientHeight)*scale/2,
            right:b.right, height:t.offsetHeight-t.clientHeight, last:t.scrollWidth-t.clientWidth };
    })()`);
    assert.ok(horizontal.last > 1000 && horizontal.height > 0, '长行显示横向滚动条');
    await drag('mousePressed',horizontal.x,horizontal.y);
    for (let i=1;i<=8;i++)
        await drag('mouseMoved',horizontal.x+(horizontal.right-horizontal.x)*i/8,horizontal.y-2*i);
    await drag('mouseReleased',horizontal.right,horizontal.y-16);
    await delay(200);
    assert.ok(await evaluate(textPane+'.scrollLeft') > horizontal.last*.9, '横向拖动到达最右端');
    assert.equal(await evaluate(textPane+'.selectionStart+":"+ '+textPane+'.selectionEnd'), '8:10', '横向滚动不改选区');
    await capture('horizontal');
    await edit('(120){8}1z9[4:1],E');
    assert.equal(await frame(0),null,'语法错误不沿用旧播放位置');
    await frame(0,false);
    await reload();
    await waitFor(ready);
    await delay(450);
    await openExample(evaluate);
    await waitFor('!!' + textPane);
    await click(1070, 16);
    assert.equal((await snapshot()).page, 1);
    await evaluate("localStorage.setItem('maieditor.preferences', JSON.stringify({Volume:0.42}))");
    await reload();
    await waitFor(ready);
    await key('Enter');
    await key('Enter');
    assert.equal(await pref(), 1, '旧配置完成 VM 引导');
    const volume = await evaluate("JSON.parse(localStorage.getItem('maieditor.preferences')).Volume");
    assert.ok(Math.abs(volume - .42) < .001, '向导保留已有设置');
    await openExample(evaluate);
    assert.equal((await snapshot()).page, 1, '已选择 VM 的用户直接进入可视化');
    console.log('Web 两种首次引导、旧配置、分屏输入、试听与全屏、语法与无理警告、跨模式撤销重做和偏好重载通过');
}, undefined, { firstRun:true });
