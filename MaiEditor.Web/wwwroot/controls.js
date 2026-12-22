import { scene } from './canvas.js';
import { studio } from './core.js';

function flags(e) { return (e.ctrlKey || e.metaKey ? 1 : 0) | (e.shiftKey ? 2 : 0) | (e.altKey ? 4 : 0); }
export function keyName(e) {
    return e.code.replace(/^Key/, '').replace(/^Digit/, 'Number').replace(/^Arrow/, '')
        .replace('Backspace', 'BackSpace').replace(/^Numpad/, 'Keypad');
}
const distance = (a, b) => Math.hypot(b.clientX-a.clientX, b.clientY-a.clientY);
function clamp(v, from, to) { return Math.max(from, Math.min(to, v)); }

export function controls(canvas, audio, refresh, reposition) {
    const touches = new Map();
    let start, timer, drag, pinch, lastTap;
    const cursor = document.createElement('div');
    cursor.id = 'cursor';
    cursor.hidden = true;
    canvas.after(cursor);
    function pointer(kind, e, button = e.button) {
        const b = canvas.getBoundingClientRect();
        const handled = studio.Pointer(kind, (e.clientX-b.left-scene.x)*scene.w/(b.width*scene.zoom),
            (e.clientY-b.top-scene.y)*scene.h/(b.height*scene.zoom), button, flags(e), e.deltaY || 0);
        refresh();
        return handled;
    }
    function locate(e) {
        const show = e.pointerType !== 'touch' && audio.settings.OsuCursor;
        cursor.hidden = !show;
        canvas.style.cursor = show ? 'none' : '';
        if (!show) return;
        const b = canvas.getBoundingClientRect();
        const scale = .15 * audio.settings.CursorSize * b.width / scene.w;
        cursor.style.transform = 'translate(' + (e.clientX-b.left) + 'px,' + (e.clientY-b.top) +
            'px) scale(' + scale + ') translate(-23px,-11px)';
        cursor.classList.toggle('pressed', e.buttons !== 0);
    }
    function zoom(factor, x, y) {
        const b = canvas.getBoundingClientRect();
        scene.zoom = clamp(factor, 1, 6);
        scene.x = clamp(x, (1-scene.zoom)*b.width, 0);
        scene.y = clamp(y, (1-scene.zoom)*b.height, 0);
        reposition();
        refresh();
    }
    function center() {
        const [a,b] = touches.values();
        const rect = canvas.getBoundingClientRect();
        return { x: (a.clientX+b.clientX)/2-rect.left, y: (a.clientY+b.clientY)/2-rect.top,
            distance: Math.max(1, distance(a,b)) };
    }
    function cancel(e) {
        clearTimeout(timer);
        if (drag) pointer('cancel', e, 0);
        drag = start = undefined;
    }
    // pointerdown 已明确指定焦点，拦住兼容鼠标事件再次把焦点从新建输入框抢回画布。
    canvas.onmousedown = e => e.preventDefault();
    canvas.onpointerdown = e => {
        audio.unlock();
        studio.Touch(e.pointerType === 'touch');
        canvas.focus({ preventScroll: true });
        canvas.setPointerCapture(e.pointerId);
        locate(e);
        if (e.pointerType !== 'touch') { pointer('down', e); return; }
        touches.set(e.pointerId, e);
        if (touches.size > 1) {
            cancel(e);
            if (touches.size === 2) pinch = { ...center(), left: scene.x, top: scene.y, zoom: scene.zoom };
            return;
        }
        // 轻点在抬手时确认。第二根手指到达时不会先放下一个物件。
        start = e;
        timer = setTimeout(() => {
            if (!start || pinch) return;
            start = undefined;
            pointer('down', e, 2);
            pointer('up', e, 2);
        }, 530);
    };
    canvas.onpointermove = e => {
        locate(e);
        if (e.pointerType !== 'touch') { pointer('move', e); return; }
        if (!touches.has(e.pointerId)) return;
        touches.set(e.pointerId, e);
        if (pinch) {
            if (touches.size !== 2) return;
            const c = center();
            const factor = clamp(pinch.zoom*c.distance/pinch.distance, 1, 6);
            zoom(factor, c.x-(pinch.x-pinch.left)*factor/pinch.zoom, c.y-(pinch.y-pinch.top)*factor/pinch.zoom);
        } else if (start) {
            if (!drag && distance(e, start) >= 6) {
                clearTimeout(timer);
                drag = true;
                const vertical = Math.abs(e.clientY-start.clientY) > Math.abs(e.clientX-start.clientX);
                if (!vertical || !pointer('pan',start,0)) pointer('down', start, 0);
            }
            if (drag) pointer('move', e, 0);
        }
    };
    canvas.onpointerup = e => {
        locate(e);
        if (e.pointerType !== 'touch') { pointer('up', e); return; }
        clearTimeout(timer);
        touches.delete(e.pointerId);
        if (!pinch && start) {
            if (!drag) pointer('down', start, 0);
            pointer('up', e, 0);
            if (!drag && lastTap && e.timeStamp - lastTap.timeStamp < 360 && distance(e,lastTap) < 12) {
                pointer('double', e, 0);
                lastTap = undefined;
            } else lastTap = drag ? undefined : e;
        }
        if (!touches.size) pinch = start = drag = undefined;
    };
    canvas.onpointercancel = e => {
        touches.delete(e.pointerId);
        if (!touches.size) pinch = undefined;
        cancel(e);
        pointer('cancel', e);
    };
    canvas.onpointerleave = e => {
        cursor.hidden = true;
        if (!e.buttons && e.pointerType !== 'touch') pointer('move', e);
    };
    canvas.ondblclick = e => {
        if (!e.sourceCapabilities?.firesTouchEvents) pointer('double', e);
    };
    canvas.onwheel = e => { e.preventDefault(); pointer('wheel', e); };
    canvas.oncontextmenu = e => e.preventDefault();
    for (const event of ['keydown','keyup']) window.addEventListener(event, e => {
        if (e.target.closest('input, textarea, dialog, select') || e.isComposing || document.querySelector('dialog[open]')) return;
        if (event === 'keydown') audio.unlock();
        if (studio.Keyboard(keyName(e), flags(e), event === 'keydown', e.repeat)) { e.preventDefault(); refresh(); }
    });
    window.addEventListener('resize', () => { zoom(1,0,0); cursor.hidden = true; });
    window.addEventListener('blur', () => {
        clearTimeout(timer);
        touches.clear();
        pinch = drag = start = undefined;
        cursor.hidden = true;
        studio.Pointer('cancel', -1, -1, 0, 0, 0);
    });
    document.addEventListener('visibilitychange', () => {
        if (document.hidden && audio.running) audio.update(false);
        refresh();
    });
}
