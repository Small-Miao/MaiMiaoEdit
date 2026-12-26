// 只服务本次发布目录。测试使用临时浏览器资料和专用管道，不连接日常浏览器。
import { createServer } from 'node:http';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { createReadStream, existsSync } from 'node:fs';
import { mkdtemp, rm, stat, writeFile } from 'node:fs/promises';
import { resolve, sep, extname, join } from 'node:path';
import { tmpdir } from 'node:os';
import { setTimeout as delay } from 'node:timers/promises';

const types = { '.wasm': 'application/wasm', '.html': 'text/html; charset=utf-8', '.js': 'text/javascript',
    '.css': 'text/css', '.json': 'application/json', '.png': 'image/png', '.wav': 'audio/wav', '.ttf': 'font/ttf' };

// 等待旧页离场及新面板完成 320 ms 入场后，再对静态控件发起点击。
export async function waitWorkspace(waitFor, page) {
    await waitFor(`import('./core.js').then(({studio}) => JSON.parse(studio.Snapshot(false)).page === ${page})`);
    await delay(350);
}

// 起始页只用于真实项目。测试先装入内存谱面，再从编辑器「文件」菜单用键盘选中内置示例。
export async function openExample(evaluate, alpha = false) {
    await evaluate(`(async () => {
        const { studio, editor } = await import('./core.js');
        const canvas = document.querySelector('#studio');
        const frame = () => window.manual && window.frame ? window.frame(0) :
            studio.Frame(performance.now(), canvas.clientWidth, canvas.clientHeight, 1120, false);
        const key = name => {
            studio.Keyboard(name, 0, true, false);
            studio.Keyboard(name, 0, false, false);
        };
        const state = JSON.parse(studio.Snapshot(false));
        if (!state.hasProject) studio.OpenProject(editor.Example(), 5, 1120, '', null);
        else if (state.home) key('Escape');
        frame();
        for (const kind of ['down','up']) studio.Pointer(kind, 134, 20, 0, 0, 0);
        frame();
        key('Up');
        if (!${alpha}) key('Up');
        key('Enter');
        studio.Pointer('move', 420, 12, 0, 0, 0);
        frame();
        if (JSON.parse(studio.Snapshot(false)).project === state.project + (state.hasProject ? 0 : 1))
            throw Error('文件菜单没有打开内置示例');
    })()`);
}

export async function withBrowser(directory, prefix, run, testEntry, { firstRun = false } = {}) {
    const base = resolve(directory);
    const misses = [];
    const server = createServer(async (req, res) => {
        try {
            const path = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
            if (!path.startsWith(prefix)) throw new Error();
            const file = resolve(base, path.substring(prefix.length) || 'index.html');
            if (!file.startsWith(base + sep) || !(await stat(file)).isFile()) throw new Error();
            res.setHeader('Content-Type', types[extname(file)] || 'application/octet-stream');
            if (testEntry && file === join(base, 'index.html')) res.end(testEntry);
            else createReadStream(file).pipe(res);
        } catch {
            misses.push(req.url);
            res.writeHead(404).end();
        }
    });
    const browser = [process.env.CHROME_PATH, 'C:/Program Files/Google/Chrome/Application/chrome.exe',
        'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome',
        '/usr/bin/chromium', '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'].find(p => p && existsSync(p));
    if (!browser) throw Error('请设置 CHROME_PATH 指向本机 Chromium 浏览器');
    const profile = await mkdtemp(join(tmpdir(), 'maieditor-web-'));
    const child = spawn(browser, ['--headless=new', '--mute-audio', '--remote-debugging-pipe', '--disable-extensions',
        '--disable-background-networking', '--no-first-run', '--no-default-browser-check', '--user-data-dir=' + profile],
        { stdio: ['ignore', 'ignore', 'pipe', 'pipe', 'pipe'], windowsHide: true });
    const pending = new Map();
    let seq = 0, data = '', sessionId, trace = '';
    const errors = [];
    let confirmReload = false, pageLoads = 0;
    child.stderr.on('data', buf => { trace = (trace + buf).slice(-1200); });
    child.stdio[4].setEncoding('utf8').on('data', part => {
        const packets = (data + part).split('\0');
        data = packets.pop();
        for (const packet of packets) {
            const { id, method, params, result, error } = JSON.parse(packet);
            if (method === 'Page.loadEventFired') pageLoads++;
            if (method === 'Page.javascriptDialogOpening' && params.type === 'beforeunload' && confirmReload) {
                confirmReload = false;
                call('Page.handleJavaScriptDialog', { accept: true }).catch(error => errors.push(error.message));
            }
            if (method === 'Runtime.exceptionThrown') errors.push(params.exceptionDetails.exception?.description || params.exceptionDetails.text);
            if (method === 'Runtime.consoleAPICalled' && params.type === 'error')
                errors.push(params.args.map(x => x.description ?? x.value).join(' '));
            const req = pending.get(id);
            if (!req) continue;
            pending.delete(id);
            clearTimeout(req.timer);
            if (error) req.reject(Error(error.message));
            else req.resolve(result);
        }
    });
    function call(method, params = {}) {
        return new Promise((resolve, reject) => {
            const id = ++seq;
            const timer = setTimeout(() => reject(Error(method + ' 超时 ' + trace)), 30000);
            pending.set(id, { resolve, reject, timer });
            child.stdio[3].write(JSON.stringify({ id, method, params, sessionId }) + '\0');
        });
    }
    async function evaluate(expression) {
        const result = await call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true, userGesture: true });
        if (result.exceptionDetails) throw Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
        return result.result.value;
    }
    async function waitFor(expression) {
        for (let i = 0; i < 250; i++) {
            // Page.navigate 可能先于根节点创建返回，等到新文档有根节点再执行页面断言。
            if (await evaluate('!!document.documentElement && (' + expression + ')')) return;
            if (errors.length) break;
            await delay(80);
        }
        throw Error('等待失败 ' + expression + ': ' + errors.join('\n') + misses.join(', ') + await evaluate('document.body.innerText'));
    }
    async function screenshot(path) {
        const result = await call('Page.captureScreenshot', { format: 'png' });
        await writeFile(path, Buffer.from(result.data, 'base64'));
    }
    try {
        // 部分系统会分配 Chromium 限制访问的临时端口，遇到时让系统重新分配。
        for (let attempt = 0; ; attempt++) {
            server.listen(0, '127.0.0.1');
            await once(server, 'listening');
            const { port } = server.address();
            if (![5060, 5061, 6000, 6566, 6665, 6666, 6667, 6668, 6669, 6697, 10080].includes(port)) break;
            if (attempt === 7) throw Error('无法分配可供浏览器使用的本地端口');
            server.close();
            await once(server, 'close');
        }
        const target = await call('Target.createTarget', { url: 'about:blank' });
        ({ sessionId } = await call('Target.attachToTarget', { ...target, flatten: true }));
        await call('Page.enable');
        await call('Runtime.enable');
        // 既有流程从已选择 VM 的本机配置开始。首次引导由 modes.mjs 用全新资料验证。
        if (!firstRun) await call('Page.addScriptToEvaluateOnNewDocument', { source: `{
            const keys = ['maieditor.preferences', 'maieditor.preferences:' + new URL('.',location.href).pathname];
            for (const key of keys) if (localStorage.getItem(key) == null)
                localStorage.setItem(key, JSON.stringify({ EditorMode: 1 }));
        }` });
        await call('Emulation.setDeviceMetricsOverride', { width: 1440, height: 900, deviceScaleFactor: 1, mobile: false });
        const url = 'http://127.0.0.1:' + server.address().port + prefix;
        const reload = async () => {
            const previous = pageLoads;
            confirmReload = true;
            await call('Page.reload', { ignoreCache: true });
            // Page.reload 会先于旧文档销毁返回，不能把上一页的 ready 当作新页已加载。
            for (let i = 0; i < 250 && pageLoads === previous; i++) await delay(80);
            confirmReload = false;
            if (pageLoads === previous) throw Error('页面重新加载超时');
        };
        await run({ call, evaluate, waitFor, screenshot, url, errors, misses, reload });
        if (errors.length || misses.length) throw Error([...errors, ...misses].join('\n'));
    } finally {
        server.close();
        if (child.exitCode === null) {
            const exited = once(child, 'exit');
            sessionId = undefined;
            await call('Browser.close').catch(() => child.kill());
            await exited;
        }
        for (const request of pending.values()) clearTimeout(request.timer);
        await rm(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 150 });
    }
}
