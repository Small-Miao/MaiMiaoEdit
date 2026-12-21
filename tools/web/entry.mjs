export const sdk = '//s1.hdslb.com/bfs/seed/toy/app/sdk/toy-sdk.js';
export function toyEntry(html) {
    if (html.includes('data-mai-toy') || !html.includes('</head>')) throw Error('请以独立网页的 index.html 生成 Toy 入口');
    return html.replace('</head>', '    <link rel="stylesheet" href="./toy/toy.css">\n' +
        '    <script data-mai-toy src="' + sdk + '"></script>\n</head>');
}
