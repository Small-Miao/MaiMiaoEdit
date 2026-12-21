export const sdk = '//s1.hdslb.com/bfs/seed/toy/app/sdk/toy-sdk.js';
// 只改开发服务器返回的入口。正常发布的静态文件不带调试标记。
export function debugEntry(html) {
    if (!html.includes('</head>')) throw Error('调试入口缺少 head');
    return html.replace('</head>', '    <meta name="maieditor-debug" content="silent">\n</head>');
}
export function toyEntry(html) {
    if (html.includes('data-mai-toy') || !html.includes('</head>')) throw Error('请以独立网页的 index.html 生成 Toy 入口');
    return html.replace('</head>', '    <link rel="stylesheet" href="./toy/toy.css">\n' +
        '    <script data-mai-toy src="' + sdk + '"></script>\n</head>');
}
