import { tr } from './locale.js';
// SPDX-License-Identifier: GPL-3.0-only
// 独立预览缓冲只含背景和圆盘。噪域先合成，字幕、统计、选框和面板留在最终画布上。
import { adaptShader, program } from './noise.js';

let renderer, shaders, mesh, scene, params, epoch, warmup;
export const filterBackend = () => renderer?.name ?? 'idle';
export function filters(values, revision, prepare) {
    params = new Float32Array(values.slice().buffer);
    epoch = revision;
    warmup = prepare;
}

export function prepareFilters(studio, glass) {
    if (glass && !mesh) mesh = new Float32Array(studio.GlassMesh().buffer);
    if (renderer) return;
    const canvas = document.createElement('canvas');
    const gl = canvas.getContext('webgl2', {alpha:false, antialias:false, depth:false, stencil:false});
    if (!gl) { renderer = fallback; return; }
    shaders = studio.FilterShaders();
    function init() {
        try { renderer = gpu(gl); }
        catch (error) {
            console.warn(tr('Alpha 滤镜降级到 Canvas'), error);
            renderer = fallback;
        }
    }
    init();
    canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); renderer = fallback; });
    canvas.addEventListener('webglcontextrestored', init);
}

export function beginFilters(target,x,y,w,h) {
    scene ??= document.createElement('canvas').getContext('2d', { alpha:false });
    // 平移或双指放大时依然采集完整预览，避免屏幕外的区域混入工具栏。
    const t = target.getTransform();
    const scale = Math.min(Math.abs(t.a), Math.abs(t.d), 3072/Math.max(w,h), Math.sqrt(4194304/(w*h)));
    const width = Math.max(1, Math.round(w*scale)), height = Math.max(1, Math.round(h*scale));
    if (scene.canvas.width !== width) scene.canvas.width = width;
    if (scene.canvas.height !== height) scene.canvas.height = height;
    scene.setTransform(width/w,0,0,height/h,-x*width/w,-y*height/h);
    scene.globalAlpha = 1;
    scene.fillStyle = '#000';
    scene.fillRect(x,y,w,h);
    return scene;
}

export function endFilters(target,x,y,w,h,capture) {
    target.save();
    try {
        target.globalAlpha = 1;
        if (renderer && renderer !== fallback) {
            try {
                const img = renderer.draw(scene.canvas,capture);
                target.drawImage(img,x,y,w,h);
                return;
            } catch (error) {
                console.warn(tr('无法绘制 Alpha 滤镜，使用 Canvas'), error);
                renderer = fallback;
            }
        }
        fallback.draw(target,x,y,w,h);
    } finally { target.restore(); }
}

function gpu(gl) {
    const { canvas } = gl;
    const [screen] = shaders;
    const shader = program(gl, [
        'out highp vec2 v_TexCoord;',
        'void main() {',
        '    vec2 p = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);',
        '    v_TexCoord = p;',
        '    gl_Position = vec4(p * vec2(2., -2.) + vec2(-1., 1.), 0., 1.);',
        '}'
    ].join('\n'), adaptShader(screen).replace('#include "sh_Masking.h"', 'vec4 getRoundedColor(vec4 color, vec2 p) {return color;}'));
    const uniforms = ['clockInfo','optics','tone','shiftInfo','extra','glass','tint','palette','viewInfo'];
    const samplers = ['currentFrame','historyA','historyB','historyC','glassPositions','glassMaterial'];
    samplers.forEach((name,unit) => gl.uniform1i(shader[name],unit));
    const target = gl.TEXTURE_2D;
    function bind(unit,tex) {
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(target, tex);
    }
    function texture(filter=gl.LINEAR) {
        const tex = gl.createTexture();
        bind(0,tex);
        gl.texParameteri(target,gl.TEXTURE_MIN_FILTER,filter);
        gl.texParameteri(target,gl.TEXTURE_MAG_FILTER,filter);
        gl.texParameteri(target,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
        gl.texParameteri(target,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
        return tex;
    }
    gl.disable(gl.DITHER);
    // 保留三个历史帧。每五帧在合成之后交换纹理，不回读像素，也不在反复绘制暂停帧时推进。
    let current = texture(), glass, last, revision, frames = 0, count = 0, historyWidth, historyHeight;
    const history = [];
    function draw(source,capture) {
        const { width, height } = source;
        const resized = canvas.width !== width || canvas.height !== height;
        if (resized) { canvas.width = width; canvas.height = height; }
        const trail = params[6] > .001, now = params[0];
        // 分享图可能采用另一种尺寸。独立绘制，不能清空或推进编辑器的残影。
        const same = historyWidth === width && historyHeight === height && revision === epoch &&
            now >= last && now-last <= .15;
        if (!capture && (!same || !(trail || warmup))) {
            count = frames = 0;
            historyWidth = width;
            historyHeight = height;
            revision = epoch;
        }
        gl.viewport(0,0,width,height);
        if (params[20] > .0001 && mesh) {
            glass ??= glassMaps(gl, texture);
            glass.draw(width,height,params[20],Math.max(0,params[3]));
        }
        gl.useProgram(shader.program);
        uniforms.forEach((name,i) => gl.uniform4fv(shader[name],params,i*4,4));
        bind(0,current);
        gl.texImage2D(target,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,source);
        for (let i=0; i<3; i++) bind(i+1, trail && same && i<count ? history[i] : current);
        for (let i=0; i<2; i++) bind(i+4, params[20] > .0001 && glass ? glass.maps[i] : current);
        gl.drawArrays(gl.TRIANGLES,0,3);
        if (!capture && (warmup || trail) && (!count || last !== now)) {
            last = now;
            if (!trail) frames = 0;
            if (!trail && count < 3) {
                const saved = history[count] ?? texture();
                history[count++] = current;
                current = saved;
            } else if (trail) {
                while (count < 3) {
                    history[count] ??= texture();
                    bind(0,history[count++]);
                    gl.texImage2D(target,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,source);
                }
                if (++frames >= 5) {
                    [current,history[0],history[1],history[2]] = [history[2],current,history[0],history[1]];
                    frames = 0;
                }
            }
        }
        return canvas;
    }
    return { name:'webgl2', draw };
}

// 复用桌面 16 位 UV 和反射/透射两张贴图。第 0 行存储画面顶端，和上传的 Canvas 一致。
function glassMaps(gl,texture) {
    const [, vertex, fragment] = shaders;
    const shader = program(gl, adaptShader(vertex).replace('g_ProjMatrix * vec4(screen, 1.0, w)',
        'vec4(screen / frame.xy * 2.0 - w, 1.0, w)'), adaptShader(fragment));
    const vao = gl.createVertexArray();
    gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER,gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER,mesh,gl.STATIC_DRAW);
    for (const [i,name] of ['point','shard','surface'].entries()) {
        const a = gl.getAttribLocation(shader.program,name);
        gl.enableVertexAttribArray(a);
        gl.vertexAttribPointer(a,4,gl.FLOAT,false,48,i*16);
    }
    gl.bindVertexArray(null);
    const maps = [texture(gl.NEAREST),texture(gl.NEAREST)];
    const fbo = gl.createFramebuffer(), depth = gl.createRenderbuffer();
    let w,h,amount,at;
    function draw(width,height,strength,elapsed) {
        const resized = w !== width || h !== height;
        if (!resized && amount === strength && at === elapsed) return;
        gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);
        gl.bindVertexArray(vao);
        gl.useProgram(shader.program);
        gl.enable(gl.DEPTH_TEST);
        gl.depthFunc(gl.LEQUAL);
        try {
            if (resized) {
                gl.bindRenderbuffer(gl.RENDERBUFFER,depth);
                gl.renderbufferStorage(gl.RENDERBUFFER,gl.DEPTH_COMPONENT24,width,height);
                gl.framebufferRenderbuffer(gl.FRAMEBUFFER,gl.DEPTH_ATTACHMENT,gl.RENDERBUFFER,depth);
                gl.activeTexture(gl.TEXTURE0);
                for (const tex of maps) {
                    gl.bindTexture(gl.TEXTURE_2D,tex);
                    gl.texImage2D(gl.TEXTURE_2D,0,gl.RGBA,width,height,0,gl.RGBA,gl.UNSIGNED_BYTE,null);
                }
            }
            gl.uniform4f(shader.effect,strength,elapsed,0,0);
            for (let i=0; i<2; i++) {
                gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,gl.TEXTURE_2D,maps[i],0);
                if (resized && gl.checkFramebufferStatus(gl.FRAMEBUFFER) !== gl.FRAMEBUFFER_COMPLETE)
                    throw Error(tr('碎裂贴图尺寸超过浏览器限制'));
                gl.uniform4f(shader.frame,width,height,width/height,i);
                gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
                gl.drawArrays(gl.TRIANGLES,0,mesh.length/12);
            }
            w = width; h = height; amount = strength; at = elapsed;
        } finally {
            gl.disable(gl.DEPTH_TEST);
            gl.bindVertexArray(null);
            gl.bindFramebuffer(gl.FRAMEBUFFER,null);
        }
    }
    return { maps, draw };
}

// 无 WebGL 时保留几何镜像、抖动、基础调色、闪光、染色和暗角。
const fallback = {
    name:'canvas2d',
    draw(ctx,x,y,w,h) {
        const p = params, ax = p[34], ay = -p[35];
        ctx.fillStyle = '#000';
        ctx.fillRect(x,y,w,h);
        ctx.save();
        ctx.translate(x+w/2,y+h/2);
        if (ax || ay) ctx.transform(2*ax*ax-1,2*ax*ay,2*ax*ay,2*ay*ay-1,0,0);
        ctx.translate(p[12]*w,-p[13]*h);
        if ('filter' in ctx) ctx.filter = 'blur(' + Math.max(0,p[4]) + 'px) brightness(' + (1+Math.max(0,p[8])) +
            ') grayscale(' + p[9] + ') contrast(' + (1+Math.max(0,p[10])) + ') invert(' + p[29] + ') hue-rotate(' + p[31] + 'rad)';
        ctx.drawImage(scene.canvas,-w/2,-h/2,w,h);
        ctx.restore();
        if (p[32] > 0) {
            const r = .72*(1-p[32])*h;
            const g = ctx.createRadialGradient(x+w/2,y+h/2,Math.max(0,r-.025*h),x+w/2,y+h/2,r+(p[33] ? .18*h : 1));
            g.addColorStop(0,'transparent'); g.addColorStop(1,'black');
            ctx.fillStyle = g; ctx.fillRect(x,y,w,h);
        }
        if (p[7]) {
            ctx.fillStyle = p[7] < 0 ? 'black' : 'white';
            ctx.globalAlpha = Math.abs(p[7]); ctx.fillRect(x,y,w,h);
        }
        if (p[27]) {
            ctx.fillStyle = 'rgb(' + [24,25,26].map(i=>Math.round(255*p[i])).join(',') + ')';
            ctx.globalAlpha = p[27]; ctx.fillRect(x,y,w,h);
        }
    }
};
