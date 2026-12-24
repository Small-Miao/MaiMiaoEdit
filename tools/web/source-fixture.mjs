import { crc32, deflateRawSync } from 'node:zlib';

// .osz 的 ZIP 只需 UTF-8 名称和 deflate 条目，测试无需下载第三方谱面或安装额外工具。
function zip(entries) {
    const body = [], list = [];
    let offset = 0;
    for (const [key, bytes] of entries) {
        const name = Buffer.from(key), deflated = deflateRawSync(bytes);
        const header = Buffer.alloc(30), index = Buffer.alloc(46);
        header.writeUInt32LE(0x04034b50);
        header.writeUInt16LE(20,4);
        header.writeUInt16LE(0x800,6);
        header.writeUInt16LE(8,8);
        header.writeUInt32LE(crc32(bytes),14);
        header.writeUInt32LE(deflated.length,18);
        header.writeUInt32LE(bytes.length,22);
        header.writeUInt16LE(name.length,26);
        index.writeUInt32LE(0x02014b50);
        header.copy(index,6,4);
        index.writeUInt32LE(offset,42);
        body.push(header,name,deflated);
        list.push(index,name);
        offset += header.length + name.length + deflated.length;
    }
    const tail = Buffer.alloc(22);
    tail.writeUInt32LE(0x06054b50);
    tail.writeUInt16LE(entries.length,8);
    tail.writeUInt16LE(entries.length,10);
    tail.writeUInt32LE(Buffer.concat(list).length,12);
    tail.writeUInt32LE(offset,16);
    return Buffer.concat([...body,...list,tail]).toString('base64');
}

export function osz(different = false) {
    const audio = Buffer.alloc(4 * 16000 + 44);
    audio.write('RIFF');
    audio.writeUInt32LE(audio.length-8,4);
    audio.write('WAVEfmt ',8);
    audio.writeUInt32LE(16,16);
    audio.writeUInt16LE(1,20);
    audio.writeUInt16LE(1,22);
    audio.writeUInt32LE(8000,24);
    audio.writeUInt32LE(16000,28);
    audio.writeUInt16LE(2,32);
    audio.writeUInt16LE(16,34);
    audio.write('data',36);
    audio.writeUInt32LE(audio.length-44,40);
    const bg = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=','base64');
    function map(name,time) {
        return Buffer.from('osu file format v14\n[General]\nAudioFilename:SONG.WAV\n[Metadata]\nTitleUnicode:晴空航线\n' +
            'Artist:MaiEditor\nVersion:' + name + '\n[Events]\n0,0,"天,空.png",0,0\n[TimingPoints]\n' +
            time + ',500,4,1,0,100,1,0\n700,-50,4,1,0,100,0,0\n1874.75,400,3,1,0,100,1,0\n' +
            '2750.17,333.333333333333,4,1,0,100,1,0\n[HitObjects]\n128,128,0,1,0,0:0:0:0:');
    }
    return zip([['谱面/song.wav',audio],['谱面/天,空.png',bg],['谱面/a.osu',map('Normal',-125.25)],
        ['谱面/b.osu',map('Expert',different ? 60 : -125.25)]]);
}
