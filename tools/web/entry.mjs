export const sdk = '//s1.hdslb.com/bfs/seed/toy/app/sdk/toy-sdk.js';
export function toyEntry(html, packaged = false) {
    if (html.includes('data-mai-toy') || !html.includes('</head>')) throw Error('请以独立网页的 index.html 生成 Toy 入口');
    const assets = packaged ? '    <meta name="maieditor-assets" content="toy">\n' : '';
    return html.replace('</head>', assets + '    <link rel="stylesheet" href="./toy/toy.css">\n' +
        '    <script data-mai-toy src="' + sdk + '"></script>\n</head>');
}
