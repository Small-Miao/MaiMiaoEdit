import { tr, setLanguage } from './locale.js';
import { preferencesKey } from './platform.js';
const boot = document.querySelector('#boot');
const status = boot.querySelector('span');
try { setLanguage(JSON.parse(localStorage.getItem(preferencesKey()))?.Language); }
catch { setLanguage(0); }
status.textContent = tr('正在打开谱面编辑器…');
// 标志动画与运行时加载并行。跳过时只消费这次输入，不把它传给下方的编辑器。
function opening() {
    if (matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    return new Promise(resolve => {
        const events = new AbortController();
        const finish = event => {
            if (event) {
                event.preventDefault();
                boot.classList.add('skipped');
            }
            events.abort();
            clearTimeout(timer);
            if (status.textContent === tr('按任意键跳过')) status.textContent = tr('正在打开谱面编辑器…');
            resolve();
        };
        const timer = setTimeout(finish, Math.max(0, 1550 - performance.now()));
        document.addEventListener('keydown', finish, { signal:events.signal });
        boot.addEventListener('pointerdown', finish, { signal:events.signal });
        status.textContent = tr('按任意键跳过');
    });
}
try {
    const intro = opening();
    const { editor } = await import('./core.js');
    const error = editor.Validate(editor.Example(), 5);
    if (error) throw new Error(error);
    const { start } = await import('./studio.js');
    await intro;
    await start();
    boot.classList.add('finished');
    boot.setAttribute('aria-hidden', 'true');
    document.documentElement.dataset.ready = 'true';
} catch (error) {
    status.textContent = tr('编辑器启动失败　') + error.message;
    console.error(error);
}
