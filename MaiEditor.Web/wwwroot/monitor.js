import { tr } from './locale.js';
// 只测浏览器主线程上的实际绘制，空闲降频时保留 rAF 频率供对照。采样不驱动重绘。
export class FrameMonitor {
    mode = 0;
    constructor(root, memory) {
        this.root = root;
        this.memory = memory;
    }
    configure(mode) {
        if (mode === this.mode) {
            this.panel?.setAttribute('aria-label', tr('性能监视器'));
            return;
        }
        this.mode = mode;
        this.panel?.remove();
        this.panel = this.summary = this.detail = this.chart = this.history = null;
        if (!mode) return;

        const panel = this.panel = document.createElement('div');
        panel.id = 'frame-monitor';
        panel.setAttribute('aria-label', tr('性能监视器'));
        this.summary = document.createElement('strong');
        this.summary.textContent = tr('采样中…');
        panel.append(this.summary);
        if (mode === 2) {
            const plot = document.createElement('canvas');
            plot.width = 480;
            plot.height = 108;
            this.chart = plot.getContext('2d');
            this.chart.scale(2, 2);
            this.history = new Float32Array(240);
            this.cursor = 0;
            this.detail = document.createElement('div');
            panel.append(plot, this.detail);
        }
        this.root.append(panel);
        this.reset(performance.now());
    }
    reset(now) {
        this.since = this.last = now;
        this.frames = this.callbacks = this.total = this.paint = this.peak = this.gap = 0;
    }
    tick(now) {
        // 前台长停顿也要报告，只有页面从后台恢复时才重新计时。
        this.gap = Math.max(this.gap, now - this.last);
        this.last = now;
        this.callbacks++;
    }
    sample(ms, paint) {
        this.frames++;
        this.total += ms;
        this.paint += paint;
        this.peak = Math.max(this.peak, ms);
        if (this.history) {
            this.history[this.cursor] = ms - paint;
            this.history[this.cursor + 1] = paint;
            this.cursor = (this.cursor + 2) % this.history.length;
        }
        const elapsed = this.last - this.since;
        if (elapsed < 500) return;
        const rate = count => Math.round(1000 * count / elapsed);
        const mean = value => (value / this.frames).toFixed(1);
        this.summary.textContent = rate(this.frames) + ' FPS   ' + mean(this.total) + tr(' ms/帧');
        if (this.chart) {
            this.summary.textContent += '    rAF ' + rate(this.callbacks) + '/s';
            this.detail.textContent = tr('更新 ') + mean(this.total - this.paint) + tr(' ms    画布 ') + mean(this.paint) +
                tr(' ms\n峰值 ') + this.peak.toFixed(1) + tr(' ms    托管堆 ') + Math.round(this.memory()/1048576) + ' MiB' +
                tr('\n最长 rAF 间隔 ') + this.gap.toFixed(1) + ' ms';
            this.plot();
        }
        this.reset(this.last);
    }
    plot() {
        const ctx = this.chart;
        ctx.fillStyle = '#14181f';
        ctx.fillRect(0, 0, 240, 54);
        // 柱高按耗时而非帧率计算，虚线对应 60 FPS 可用的 16.67 ms。
        const scale = 1.5;
        for (let x = 0; x < 240; x += 2) {
            const i = (this.cursor + x) % 240;
            const update = this.history[i] * scale, draw = this.history[i+1] * scale;
            ctx.fillStyle = '#76ebc3';
            ctx.fillRect(x, 54, 1.6, -update);
            ctx.fillStyle = '#c2a3ff';
            ctx.fillRect(x, 54-update, 1.6, -draw);
            if (update + draw > 25) {
                ctx.fillStyle = '#ff945b';
                ctx.fillRect(x, Math.max(0, 53-update-draw), 1.6, 2);
            }
        }
        ctx.fillStyle = '#ffe1b19c';
        for (let x = 0; x < 240; x += 5) ctx.fillRect(x, 29, 3, .6);
        ctx.font = '10px monospace';
        ctx.fillStyle = '#ffddad';
        ctx.fillText('16.7 ms', 4, 25);
    }
}
