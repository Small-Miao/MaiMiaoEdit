// 与桌面端共用程序集内的语言表，不额外加载网络资源。
// 以下四条用于 .NET 加载前的启动页，随后由共享语言表接管。
const strings = new Map([
    ['正在打开谱面编辑器…', [null, 'Opening the chart editor…', '譜面エディターを開いています…']],
    ['按任意键跳过', [null, 'Press any key to skip', 'キーを押してスキップ']],
    ['编辑器启动失败', [null, 'Editor failed to start', 'エディターの起動に失敗しました']],
    ['Simai 谱面编辑器', [null, 'Simai chart editor', 'Simai 譜面エディター']]
]);
let language = 0;

export function installLocale(catalog) {
    for (const line of catalog.split(/\r?\n/)) {
        if (!line || line.startsWith('#')) continue;
        const entry = line.split('\t').map(value => value.replaceAll('\\n','\n'));
        strings.set(entry[0], entry);
    }
}

export function setLanguage(value) {
    const previous = language;
    language = value === 1 || value === 2 ? value : 0;
    document.documentElement.lang = ['zh-CN','en','ja'][language];
    document.querySelector('#studio')?.setAttribute('aria-label', tr('Simai 谱面编辑器'));
    return previous !== language;
}

// 插值只替换模板里的索引，不对用户文本做二次替换或翻译。
export function format(template, ...args) {
    return tr(template).replace(/\{(\d+)\}/g, (match, id) => args[id] ?? match);
}

export function tr(value) {
    if (!language || !value) return value;
    const key = value.trim();
    const target = strings.get(key)?.[language];
    if (!target) return value;
    if (key.length === value.length) return target;
    const index = value.indexOf(key);
    return value.slice(0,index) + target + value.slice(index + key.length);
}
