import { tr } from '../locale.js';
import { studio } from '../core.js';
import { snapshot } from '../projects.js';
import { previewSurface } from '../canvas.js';
import { button, node, panel } from '../dialogs.js';
import { Cloud } from './cloud.js';
import { toyError, CloudError } from './vault.js';

const names = ['getUserProfile','getCloudStorage','setCloudStorage','removeCloudStorage','getQrCode',
    'share','sharePicture','onContainerChange','getContainerState','setContainerMode','onPageClose','closeBrowser'];
const entry = { path:'index.html' };

function picture(surface) {
    let image = surface;
    while (Math.min(image.width,image.height) >= 96) {
        const base64Data = image.toDataURL('image/png');
        if (base64Data.startsWith('data:image/png;base64,') && base64Data.length <= 2000000) return base64Data;
        const next = node('canvas');
        next.width = Math.floor(image.width * .8);
        next.height = Math.floor(image.height * .8);
        next.getContext('2d').drawImage(image,0,0,next.width,next.height);
        image = next;
    }
    throw new CloudError('size',tr('预览图片仍超过 2 MB，请更换背景后重试'));
}

export class Toy {
    abilities = new Set();
    #off = [];
    #requested = false;
    #pending;
    #state;
    constructor(sdk, projects, notice) {
        this.sdk = sdk;
        this.projects = projects;
        this.notice = notice;
    }
    async start() {
        const sdk = this.sdk;
        if (!sdk?.isSupport) { this.notice(tr('Toy SDK 未加载，当前使用本机编辑')); return; }
        await Promise.all(names.map(async name => {
            try {
                if (typeof sdk[name] === 'function' && await sdk.isSupport(name)) this.abilities.add(name);
            } catch { /* 单项能力失败不影响其他功能。 */ }
        }));
        studio.ToyCapabilities(this.abilities.has('getUserProfile'),
            ['share','sharePicture','getQrCode'].some(name => this.abilities.has(name)));
        if (this.abilities.has('getCloudStorage')) {
            this.cloud = new Cloud(sdk,this.abilities,this.projects,this.notice);
            // 登录只影响云存档。首次打开不读取资料，也不阻塞本机工作区。
            this.cloud.refresh().catch(e => {
                if (e.kind !== 'not_logged_in') this.notice(e.message);
            });
        }
        if (this.abilities.has('onPageClose')) {
            try { this.#off.push(sdk.onPageClose(() => this.projects.recover(snapshot(),true))); } catch { }
        }
        window.addEventListener('pagehide',e => {
            if (!e.persisted) for (const off of this.#off.splice(0)) { try { off?.(); } catch { } }
        });
        if (this.abilities.has('onContainerChange')) {
            try { this.#off.push(sdk.onContainerChange(state => this.#layout(state))); } catch { }
        }
        if (!this.#state && this.abilities.has('getContainerState')) {
            try {
                const state = await sdk.getContainerState();
                if (!this.#state) this.#layout(state);
            } catch { }
        }
    }
    #layout(state) {
        if (!state) return;
        this.#state = state;
        const app = document.querySelector('#app');
        const bounds = ['top','right','bottom','left'].map(side => {
            const n = state.safeArea?.[side];
            return 'max(env(safe-area-inset-' + side + ',0px),' + (Number.isFinite(n) && n > 0 ? n : 0) + 'px)';
        });
        app.style.inset = bounds.join(' ');
        app.dataset.orientation = state.orientation;
        app.dataset.immersive = String(state.immersive === true);
        const pending = this.#pending;
        if (pending && pending.immersive === state.immersive &&
            (pending.orientation === state.orientation || pending.orientation === 'auto')) {
            this.#pending = null;
            if (pending.manual) this.notice(state.immersive ? tr('已进入横屏沉浸模式') : tr('已退出沉浸模式'));
        }
        if (!this.#requested && state.deviceType === 'phone' && this.abilities.has('setContainerMode')) {
            this.#requested = true;
            if (state.orientation !== 'landscape' || !state.immersive) this.mode(true,false);
        }
    }
    async mode(enabled = !this.#state?.immersive, manual = true) {
        const mode = {orientation:enabled ? 'landscape' : 'auto', immersive:enabled};
        const pending = this.#pending = {...mode,manual};
        try {
            await this.sdk.setContainerMode(mode);
            if (manual && pending === this.#pending) this.notice(tr('已请求切换，等待容器确认'));
        } catch {
            if (pending === this.#pending) this.#pending = null;
            this.notice(tr('无法切换容器方向，可手动旋转设备'));
        }
    }
    changed(value) {
        try { this.cloud?.prefs.changed(value); }
        catch { this.notice(tr('部分设置不适用于云同步，已保留本机设置')); }
    }
    async profile() {
        try {
            if (!this.abilities.has('getUserProfile')) throw new CloudError('unsupported',tr('当前环境无法获取 B 站昵称，请手动填写'));
            const {nickname} = await this.sdk.getUserProfile();
            if (typeof nickname !== 'string' || !nickname.trim() || nickname.length > 128 || /[\u0000-\u001f\u007f\u2028\u2029]/.test(nickname))
                throw new CloudError('invalid',tr('昵称格式无效，请手动填写'));
            return nickname.trim();
        } catch (e) { this.notice(toyError(e).message); }
    }
    async showCloud() {
        if (this.cloud) return this.cloud.show();
        this.notice(tr('当前环境无法使用 Toy 云存档。仍可保存本机副本或导出文件'));
    }
    share() {
        const {sdk, abilities} = this;
        const {dialog,body,foot,status} = panel(tr('分享编辑器或预览'),'share');
        const actions = node('nav'), media = node('figure'), note = node('p');
        const show = (view,text) => { media.replaceChildren(view); note.textContent = text; };
        const offer = (title,run,style) => {
            const action = button(title, async () => {
                action.disabled = true;
                status.textContent = '';
                try { await run(); }
                catch (e) { status.textContent = toyError(e).message; }
                finally { action.disabled = false; }
            },style);
            actions.append(action);
            return action;
        };
        if (abilities.has('getQrCode')) offer(tr('入口二维码'),async () => {
            const {base64} = await sdk.getQrCode({...entry,size:320});
            if (typeof base64 !== 'string' || !base64.startsWith('data:image/png;base64,'))
                throw new CloudError('invalid',tr('未收到有效二维码'));
            const image = node('img');
            image.alt = tr('MaiEditor 入口二维码');
            image.src = base64;
            show(image,tr('扫码打开此 Toy 的首页。二维码不包含草稿或本机文件。'));
        });
        if (abilities.has('share')) offer(tr('分享编辑器'),() => sdk.share({...entry}));
        if (abilities.has('sharePicture') && this.projects.id) offer(tr('生成预览'),() => {
            const source = previewSurface(() => studio.RenderPreview());
            const base64Data = picture(source);
            const view = node('img');
            view.alt = tr('即将分享的谱面预览');
            view.src = base64Data;
            show(view,tr('图片会包含画面中的背景与字幕。确认内容后再分享。'));
            const send = button(tr('分享这张预览'),async () => {
                send.disabled = true;
                try { await sdk.sharePicture({base64Data}); }
                catch (e) { status.textContent = toyError(e).message; }
                finally { send.disabled = false; }
            },'primary');
            media.append(send);
        });
        note.textContent = actions.childElementCount ? tr('分享入口只会打开编辑器。要发送作品文件，请从文件菜单导出谱面包。') :
            tr('当前 B 站环境不支持分享。可从文件菜单导出谱面包。');
        body.append(actions,media,note);
        foot.append(button(tr('返回'),() => dialog.close()));
    }
}
