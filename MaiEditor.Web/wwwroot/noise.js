import { tr } from './locale.js';
// SPDX-License-Identifier: GPL-3.0-only
// 与桌面端共用 sh_AlphaNoiseComposite.fs、sh_AlphaNoiseZone.fs 和程序化双通道纹理。
// 预警在物件之前相加，生效区在物件之后采样整个预览，时间轴和统计面板不参与合成。
let backend, source;
let width, height, seconds, raster, mesh, revision = 0;
export const noiseBackend = () => backend?.name ?? 'idle';

export function noise(w, h, time, fields, triangles) {
    width = w;
    height = h;
    seconds = time;
    // MemoryView 仅在调用内有效。稳定的遮罩沿用上次数据，动画仍逐帧重算。
    if (fields.length) { raster = fields.slice(); revision++; }
    mesh = new Float32Array(triangles.slice().buffer);
}

export function prepareNoise(studio) {
    if (backend) return;
    if (!source) {
        const [active, warning, weights] = studio.NoiseShaders();
        source = { active, warning, weights: weights.split(',').map(Number), pixels: studio.NoisePixels() };
    }
    const canvas = document.createElement('canvas');
    const gl = canvas.getContext('webgl2', { alpha: true, antialias: false, depth: false, stencil: false });
    if (gl) {
        try {
            backend = gpu(gl);
            canvas.addEventListener('webglcontextlost', event => {
                event.preventDefault();
                backend = software();
            });
            canvas.addEventListener('webglcontextrestored', () => {
                try { backend = gpu(gl); } catch { backend = software(); }
            });
            return;
        } catch (error) {
            console.warn(tr('噪域切换到 Canvas 绘制'), error);
        }
    }
    backend = software();
}

export function drawNoise(ctx, warning, x, y, w, h) {
    if (!backend) return;
    ctx.save();
    if (warning) ctx.globalCompositeOperation = 'lighter';
    try {
        backend.draw(ctx, warning, x, y, w, h);
    } finally {
        ctx.restore();
    }
}

// Vulkan 的分离采样器、统一缓冲区改为 WebGL 2 的纹理单元和 uniform，保留原着色算法。
export function adaptShader(text) {
    return text.replace(/#include "sh_Utils.h"/g, '')
        .replace(/layout\(location = \d+\) /g,'')
        .replace(/layout\(std140,[^{}]+\{([^}]+)\};/g, (_, body) => body.replace(/vec4 /g,'uniform vec4 '))
        .replace(/layout\(set = \d+, binding = \d+\) uniform texture2D /g,'uniform sampler2D ')
        .replace(/layout\(set = \d+, binding = \d+\) uniform sampler \w+;/g,'')
        .replace(/sampler2D\((\w+), \w+\)/g,'$1');
}
export function program(gl, vertex, frag) {
    const program = gl.createProgram();
    for (const [kind, code] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, frag]]) {
        const shader = gl.createShader(kind);
        gl.shaderSource(shader, '#version 300 es\nprecision highp float;\nprecision highp int;\n' + code);
        gl.compileShader(shader);
        gl.attachShader(program, shader);
        gl.deleteShader(shader);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
        const errors = gl.getAttachedShaders(program).map(s => gl.getShaderInfoLog(s));
        throw Error(gl.getProgramInfoLog(program) + errors.join('\n'));
    }
    gl.useProgram(program);
    const uniforms = {};
    for (let i=0; i<gl.getProgramParameter(program, gl.ACTIVE_UNIFORMS); ++i) {
        const { name } = gl.getActiveUniform(program, i);
        uniforms[name] = gl.getUniformLocation(program, name);
    }
    return { program, ...uniforms };
}
function gpu(gl) {
    const canvas = gl.canvas, target = gl.TEXTURE_2D;
    gl.disable(gl.DITHER);
    const warning = program(gl, [
        'layout(location=0) in vec2 point;',
        'layout(location=1) in vec4 color;',
        'layout(location=2) in float flash;',
        'uniform vec4 visibleRect;',
        'out highp vec2 v_MaskingPosition;',
        'out highp vec2 v_TexCoord;',
        'out lowp vec4 v_Colour;',
        'void main(){',
        '  v_MaskingPosition = point; v_Colour = color;',
        '  v_TexCoord = flash < 0.0 ? vec2(0.0) : vec2(.75,flash);',
        '  vec2 local = (point - visibleRect.xy) / visibleRect.zw;',
        '  gl_Position = vec4(local * vec2(2.,-2.) + vec2(-1.,1.),0.,1.);',
        '}'
    ].join('\n'), adaptShader(source.warning));
    gl.uniform1i(warning.pattern, 3);
    gl.uniform4f(warning.viewport,0,0,1,1);
    const vao = gl.createVertexArray(), vertices = gl.createBuffer();
    gl.bindVertexArray(vao);
    gl.bindBuffer(gl.ARRAY_BUFFER, vertices);
    for (const [index, size, offset] of [[0,2,0],[1,4,8],[2,1,24]]) {
        gl.enableVertexAttribArray(index);
        gl.vertexAttribPointer(index,size,gl.FLOAT,false,28,offset);
    }
    gl.bindVertexArray(null);
    const composite = program(gl, [
        'out highp vec2 v_TexCoord;',
        'uniform vec4 stageInfo;',
        'uniform vec4 visibleRect;',
        'void main(){',
        '  vec2 pos = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);',
        '  v_TexCoord = pos;',
        '  gl_Position = vec4(pos * 2.0 - 1.0, 0., 1.);',
        '  if (stageInfo.y > 2.5) {',
        '    gl_Position.y *= -1.0;',
        '    v_TexCoord = visibleRect.xy + pos * visibleRect.zw;',
        '  }',
        '}'
    ].join('\n'), 'uniform vec4 sourceRect;\n' + adaptShader(source.active)
        .replace('texture(sourceFrame, clamp(p, 0.0, 1.0))',
            'texture(sourceFrame, sourceRect.xy + sourceRect.zw * clamp(p, 0.0, 1.0))')
        // 桌面端替换整帧，Web 在原图上叠加。没有填充、描边和光晕的像素直接透出原图。
        .replace('return scene;', 'return vec4(0.0);'));
    gl.uniform1i(composite.sourceFrame, 0);
    gl.uniform1i(composite.fields, 1);
    gl.uniform1i(composite.masks, 2);
    gl.uniform1i(composite.pattern, 3);
    function bind(unit, texture) {
        gl.activeTexture(gl.TEXTURE0 + unit);
        gl.bindTexture(target, texture);
    }
    function texture(unit, filter) {
        const tex = gl.createTexture();
        bind(unit, tex);
        gl.texParameteri(target,gl.TEXTURE_MIN_FILTER,filter);
        gl.texParameteri(target,gl.TEXTURE_MAG_FILTER,filter);
        gl.texParameteri(target,gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE);
        gl.texParameteri(target,gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE);
        return tex;
    }
    function set(w,h,pixels) {
        gl.texImage2D(target,0,gl.RGBA,w,h,0,gl.RGBA,gl.UNSIGNED_BYTE,pixels);
    }
    function layer(filter) {
        const tex = texture(0,filter), fbo = gl.createFramebuffer();
        gl.bindFramebuffer(gl.FRAMEBUFFER,fbo);
        gl.framebufferTexture2D(gl.FRAMEBUFFER,gl.COLOR_ATTACHMENT0,target,tex,0);
        return { tex, fbo };
    }
    const frame = texture(0,gl.LINEAR);
    const grid = layer(gl.NEAREST);
    let ping = layer(gl.LINEAR), pong = layer(gl.LINEAR);
    const fields = texture(1,gl.NEAREST);
    const pattern = texture(3,gl.NEAREST);
    set(256,256,source.pixels);
    let lastRevision = -1, mw=0, mh=0;
    function draw(ctx, border, x,y,w,h) {
        // 遮罩沿用谱面网格。合成按当前目标的实际像素对齐，兼容高分屏、滤镜缓冲和分享图。
        const t = ctx.getTransform(), cw = ctx.canvas.width, ch = ctx.canvas.height;
        const left = Math.round(t.a*x+t.e), top = Math.round(t.d*y+t.f);
        const right = Math.round(t.a*(x+w)+t.e), bottom = Math.round(t.d*(y+h)+t.f);
        const fullW = right-left, fullH = bottom-top;
        const dx = Math.max(0,left), dy = Math.max(0,top);
        const outW = Math.min(cw,right)-dx, outH = Math.min(ch,bottom)-dy;
        if (outW <= 0 || outH <= 0) return;
        // 双指放大时只分配可见区域，纹理和噪声坐标仍以完整预览为基准。
        const u = (dx-left)/fullW, v = (dy-top)/fullH;
        if (canvas.width !== outW) canvas.width = outW;
        if (canvas.height !== outH) canvas.height = outH;
        gl.bindFramebuffer(gl.FRAMEBUFFER,null);
        gl.viewport(0,0,outW,outH);
        if (border) {
            // 预警使用加法混合，着色器只写 RGB。保留不透明黑底供 Canvas lighter 叠加。
            gl.clearColor(0,0,0,1);
            gl.clear(gl.COLOR_BUFFER_BIT);
            gl.enable(gl.BLEND);
            gl.blendFunc(gl.ONE,gl.ONE);
            gl.useProgram(warning.program);
            gl.uniform4f(warning.visibleRect,u,v,outW/fullW,outH/fullH);
            gl.uniform4f(warning.clockInfo,seconds,0,0,0);
            gl.bindVertexArray(vao);
            gl.bufferData(gl.ARRAY_BUFFER,mesh,gl.STREAM_DRAW);
            gl.drawArrays(gl.TRIANGLES,0,mesh.length/7);
            gl.bindVertexArray(null);
            gl.disable(gl.BLEND);
        } else {
            const cols = Math.max(1,width>>3), rows = Math.max(1,height>>3);
            if (cols !== mw || rows !== mh) {
                mw = cols; mh = rows;
                bind(0,grid.tex); set(mw,mh,null);
                bind(0,ping.tex); set(mw*2,mh*2,null);
                bind(0,pong.tex); set(mw*2,mh*2,null);
            }
            if (lastRevision !== revision) {
                bind(1,fields); set(mw*2,mh,raster);
                lastRevision = revision;
            }
            gl.useProgram(composite.program);
            gl.uniform4f(composite.visibleRect,u,v,outW/fullW,outH/fullH);
            gl.uniform4f(composite.dimensions,width,height,mw,mh);
            function pass(n, input, output, sx, sy, first=0, weight=0) {
                bind(0,input);
                gl.bindFramebuffer(gl.FRAMEBUFFER,output);
                gl.viewport(0,0,sx,sy);
                gl.uniform4f(composite.stageInfo,seconds,n,first,weight);
                gl.drawArrays(gl.TRIANGLES,0,3);
            }
            bind(2,pattern);
            pass(0,pattern,grid.fbo,mw,mh);
            pass(1,grid.tex,ping.fbo,mw*2,mh*2);
            for (let i=0; i<source.weights.length; ++i) {
                pass(2,ping.tex,pong.fbo,mw*2,mh*2,i===0?1:0,source.weights[i]);
                [ping,pong] = [pong,ping];
            }
            gl.uniform4f(composite.sourceRect,left/cw,top/ch,fullW/cw,fullH/ch);
            bind(0,frame);
            gl.texImage2D(target,0,gl.RGBA,gl.RGBA,gl.UNSIGNED_BYTE,ctx.canvas);
            bind(2,ping.tex);
            pass(3,frame,null,outW,outH);
        }
        ctx.resetTransform();
        ctx.drawImage(canvas,dx,dy);
    }
    return { name:'webgl2', draw };
}

// 关闭硬件加速的 WebView 使用降采样遮罩。只读程序化噪声数据，无需逐帧回读视频及主画布。
function software() {
    const plane = document.createElement('canvas'), g = plane.getContext('2d');
    let frame, cells, next, glow;
    const clamp = (x,max=1) => Math.min(max,Math.max(0,x));
    const reflect = x => 1 - Math.abs((x*.5 - Math.floor(x*.5))*2 - 1);
    const pixel = (x,y) => (clamp(Math.floor(y*256),255) * 256 + clamp(Math.floor(x*256),255))*4;
    const block = (x,y) => source.pixels[pixel(reflect(x),reflect(y))]/255;
    function draw(ctx, warning, dx,dy,w,h) {
        if (warning) {
            // 网格包括合并后的外轮廓，内部公共边不会重复描红。
            for (let i=0; i<mesh.length; i+=21) {
                const flash = mesh[i+6], a = mesh[i+5]*255;
                const shade = (c,s) => Math.round(mesh[i+c]*a*(flash<0 ? 1 : s) + Math.max(0,flash)*255);
                ctx.fillStyle = 'rgb('+shade(2,.22)+','+shade(3,.06)+','+shade(4,.06)+')';
                ctx.beginPath();
                for (let v=i; v<i+21; v+=7) ctx.lineTo(dx+mesh[v]*w,dy+mesh[v+1]*h);
                ctx.closePath();
                ctx.fill();
            }
            return;
        }
        const mw = Math.max(1,width>>3), mh = Math.max(1,height>>3);
        const sx = mw*2, sy = mh*2;
        if (!frame || plane.width!==sx || plane.height!==sy) {
            plane.width=sx; plane.height=sy;
            frame=g.createImageData(sx,sy);
            cells=new Uint8Array(sx*sy);
            next=new Uint8Array(cells.length);
            glow=new Float32Array(cells.length);
        }
        const t = seconds / 20 * 2.59 * .70703125;
        function field(x,y) {
            const u=x*2.13, v=y*1.02;
            const a=block(u+t,v+t), b=block(u-t,v+t);
            const px=clamp(Math.floor((x+(a-b)*.070703125)*mw),mw-1);
            const py=clamp(Math.floor((1-y-(a+b-1)*.070703125)*mh),mh-1);
            return (py*sx+px)*4;
        }
        for (let y=0; y<mh; y++) for (let x=0; x<mw; x++) {
            const value=raster[field((x+.5)/mw,1-(y+.5)/mh)];
            const i=(y*sx+x)*2;
            cells[i]=cells[i+1]=cells[i+sx]=cells[i+sx+1]=value;
        }
        glow.fill(0);
        for (let ring=0;ring<source.weights.length;ring++) {
            next.set(cells);
            for (let i=0;i<cells.length;i++) {
                if (cells[i]) continue;
                const x=i%sx;
                for (let row=i-sx;row<=i+sx;row+=sx) {
                    if (cells[row] || (x>0 && cells[row-1]) || (x+1<sx && cells[row+1])) {
                        next[i]=1;
                        glow[i]=ring===0 ? 1 : source.weights[ring];
                        break;
                    }
                }
            }
            [next,cells]=[cells,next];
        }
        const pixels=frame.data;
        pixels.fill(0);
        for (let i=0;i<cells.length;i++) {
            if (!cells[i]) continue;
            const u=(i%sx+.5)/sx, v=1-(Math.floor(i/sx)+.5)/sy;
            const shade=field(u,v)+mw*4;
            const amount=glow[i], d=block(u*.8+t,v*.3+t);
            const spark=source.pixels[pixel((u*3+d)%1,(v*1.2+d)%1)+1];
            for (let c=0;c<3;c++) {
                const tint=raster[shade+c];
                pixels[i*4+c]=amount ? tint+(255-tint)*(amount===1?.33:.18) :
                    Math.max(0,(60+.478*tint-105*d)*.5)+spark*(.3+.7*tint/255);
            }
            pixels[i*4+3]=raster[shade+3]*(amount ? .8*amount : .667);
        }
        g.putImageData(frame,0,0);
        ctx.imageSmoothingEnabled=false;
        ctx.drawImage(plane,dx,dy,w,h);
    }
    return { name:'canvas2d', draw };
}
