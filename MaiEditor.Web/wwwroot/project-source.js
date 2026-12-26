import { tr } from './locale.js';
// 新建素材只在本机处理。读取与选择完成前不触碰现有谱面、文件句柄和播放状态。
import { editor } from './core.js';
import { panel, node, button } from './dialogs.js';
import { fromOsz } from './archives.js';
import { webmAudioDelay } from './webm-timing.js';

const maxMusic = 256 * 1024 * 1024;
const pause = () => new Promise(resolve => setTimeout(resolve, 0));

function videoInfo(file, signal) {
    return new Promise((resolve, reject) => {
        const clip = document.createElement('video');
        const url = URL.createObjectURL(file);
        const timer = setTimeout(() => done(Error(tr('读取视频超时，请检查文件是否完整'))), 20000);
        const cancel = () => done(signal.reason);
        function done(error) {
            clearTimeout(timer);
            signal.removeEventListener('abort', cancel);
            clip.onerror = clip.onloadedmetadata = clip.onloadeddata = null;
            const duration = clip.duration;
            clip.removeAttribute('src');
            clip.load();
            URL.revokeObjectURL(url);
            if (error) reject(error);
            else resolve(duration);
        }
        signal.addEventListener('abort', cancel, { once:true });
        clip.muted = true;
        clip.playsInline = true;
        clip.preload = 'metadata';
        clip.onerror = () => done(Error(tr('无法读取视频，请选择浏览器支持的编码')));
        // 封装信息先到而宽高尚不可用时，等首帧数据再区分纯音频文件。
        clip.onloadedmetadata = () => {
            if (clip.videoWidth && clip.videoHeight) done();
            else clip.preload = 'auto';
        };
        clip.onloadeddata = () => done(clip.videoWidth && clip.videoHeight ? null : Error(tr('所选文件没有视频画面')));
        clip.src = url;
    });
}

// 每块独立加入 Blob，避免再分配一条完整音轨，同时允许长视频中途取消。
async function wav(track, signal, progress) {
    const channels = track.numberOfChannels;
    const bytes = track.length * channels * 2;
    if (!bytes || channels > 2 || bytes + 44 > maxMusic) throw Error(tr('提取后的音轨为空或超过 256 MiB'));
    const header = new DataView(new ArrayBuffer(44));
    function tag(at, value) { for (let i = 0; i < value.length; i++) header.setUint8(at + i, value.charCodeAt(i)); }
    tag(0,'RIFF');
    header.setUint32(4,36 + bytes,true);
    tag(8,'WAVEfmt ');
    header.setUint32(16,16,true);
    header.setUint16(20,1,true);
    header.setUint16(22,channels,true);
    header.setUint32(24,track.sampleRate,true);
    header.setUint32(28,track.sampleRate * channels * 2,true);
    header.setUint16(32,channels * 2,true);
    header.setUint16(34,16,true);
    tag(36,'data');
    header.setUint32(40,bytes,true);
    const parts = [header];
    const input = Array.from({ length:channels }, (_, i) => track.getChannelData(i));
    for (let start = 0; start < track.length; start += 65536) {
        if (start % 524288 === 0) {
            progress(tr('正在写入音轨　') + Math.floor(start / track.length * 100) + '%');
            await pause();
            signal.throwIfAborted();
        }
        const count = Math.min(65536, track.length - start);
        const block = new DataView(new ArrayBuffer(count * 2 * channels));
        let offset = 0;
        for (let i = start; i < start + count; i++) {
            for (let c = 0; c < channels; c++) {
                const value = Math.round(input[c][i] * 32768);
                block.setInt16(offset, Math.max(-32768, Math.min(32767, value)), true);
                offset += 2;
            }
        }
        parts.push(new Blob([block]));
    }
    return new File(parts, 'track.wav', { type:'audio/wav' });
}

// 解码会转移原 ArrayBuffer。只留下有界的 MP4 元数据，避免把整部影片复制到 WASM。
function movieBox(buffer) {
    const bytes = new DataView(buffer);
    for (let at = 0, i = 0; i < 1024 && at + 8 <= buffer.byteLength; i++) {
        let length = bytes.getUint32(at), header = 8;
        if (length === 1) {
            if (at + 16 > buffer.byteLength) break;
            length = Number(bytes.getBigUint64(at + 8));
            header = 16;
        } else if (length === 0) length = buffer.byteLength - at;
        if (length < header || length > buffer.byteLength - at) break;
        if (bytes.getUint32(at + 4) === 0x6d6f6f76 && length <= 16 * 1024 * 1024)
            return new Uint8Array(buffer.slice(at, at + length));
        at += length;
    }
}

async function fromVideo(file, signal, progress) {
    if (file.size < 12 || file.size > 1024 ** 3) throw Error(tr('视频为空或超过 1 GiB'));
    const index = file.name.lastIndexOf('.');
    const extension = file.name.slice(index).toLowerCase();
    const header = new Uint8Array(await file.slice(0,12).arrayBuffer());
    signal.throwIfAborted();
    try { editor.CheckVideoHeader(extension, header); }
    catch { throw Error(tr('视频格式与扩展名不符，请检查文件是否完整')); }
    const duration = await videoInfo(file, signal);
    signal.throwIfAborted();
    if (Number.isFinite(duration) && duration * 48000 * 2 > maxMusic) throw Error(tr('视频过长，请缩短后再试'));
    progress(tr('正在提取音轨，原视频将保留为 PV…'));
    const input = await file.arrayBuffer();
    signal.throwIfAborted();
    const movie = ['.mp4','.mov','.m4v'].includes(extension) ? movieBox(input) : null;
    const webm = ['.webm','.mkv'].includes(extension) ? webmAudioDelay(input) : 0;
    let track;
    try { track = await new OfflineAudioContext(2,1,48000).decodeAudioData(input); }
    catch { throw Error(tr('视频没有音轨或浏览器无法解码，请选择带声音的视频')); }
    signal.throwIfAborted();
    if (track.numberOfChannels > 2) {
        if (track.length * 4 + 44 > maxMusic) throw Error(tr('提取后的音频超过 256 MiB'));
        const stereo = new OfflineAudioContext(2,track.length,track.sampleRate);
        const source = stereo.createBufferSource();
        source.buffer = track;
        source.connect(stereo.destination);
        source.start();
        track = await stereo.startRendering();
    }
    const delay = movie ? editor.MovieAudioDelay(movie, track.duration) :
        Number.isFinite(duration) && track.duration + webm / 2 > duration ? 0 : webm;
    const lead = Math.round(delay * track.sampleRate);
    if (lead > 0) {
        const length = track.length + lead;
        if (length * track.numberOfChannels * 2 + 44 > maxMusic) throw Error(tr('提取后的音轨超过 256 MiB'));
        const aligned = new AudioBuffer({ numberOfChannels:track.numberOfChannels, length, sampleRate:track.sampleRate });
        for (let c = 0; c < track.numberOfChannels; c++) aligned.copyToChannel(track.getChannelData(c), c, lead);
        track = aligned;
    }
    const music = await wav(track, signal, progress);
    const video = new File([file], 'pv' + extension, { type:file.type });
    return { text:editor.NewSong(file.name.slice(0,index)), media:{ music, video }, level:5, track,
        notice:tr('已载入 PV 并提取音轨，可在 Timing 调整 BPM 和偏移') };
}

export async function createFromFile(file, osz) {
    const { dialog, head, body, foot, status } = panel(osz ? tr('从 .osz 新建') : tr('从视频新建'),'source-project');
    const controller = new AbortController();
    const signal = controller.signal;
    const cancel = button(tr('取消'), () => dialog.close());
    foot.append(cancel);
    dialog.addEventListener('close', () => controller.abort(), { once:true });
    const progress = message => body.replaceChildren(node('p',message));
    function select(options) {
        head.querySelector('strong').textContent = tr('选择 .osz 难度');
        dialog.setAttribute('aria-label', tr('选择 .osz 难度'));
        status.textContent = options.length + tr(' 个难度');
        progress(tr('各难度的素材或节拍不同。请选择一份作为新谱的起点，原谱音符不会导入。'));
        return new Promise((resolve, reject) => {
            signal.addEventListener('abort', () => reject(signal.reason), { once:true });
            for (const [i, map] of options.entries()) {
                const row = button('', () => {
                    progress(tr('正在提取音频和背景…'));
                    resolve(i);
                });
                row.append(node('strong',map.Name + '　·　' + map.Title),
                    node('span',Number(map.Bpm.toFixed(3)) + ' BPM　·　' + map.Points + tr(' 个点　·　') +
                        map.Offset + ' ms　·　' + map.Audio + '　·　' + (map.Background || tr('无 BG'))));
                body.append(row);
            }
            body.querySelector('button')?.focus();
        });
    }
    try {
        progress(osz ? tr('正在读取难度和节拍…') : tr('正在检查视频…'));
        const result = osz ? await fromOsz(file, select, signal) : await fromVideo(file, signal, progress);
        signal.throwIfAborted();
        return { ...result, folder:file.name, fromSource:true };
    } catch (error) {
        if (signal.aborted) return null;
        throw error;
    } finally { dialog.close(); }
}
