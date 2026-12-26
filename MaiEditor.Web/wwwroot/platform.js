// 只有上传用 ZIP 调整了资源扩展名。独立网页和开发入口沿用原路径。
export const toyPackage = document.querySelector('meta[name="maieditor-assets"]')?.content === 'toy';
export const isToy = toyPackage || !!document.querySelector('script[data-mai-toy]');

export function preferencesKey() {
    return isToy ? 'maieditor.preferences:' + new URL('.', location.href).pathname : 'maieditor.preferences';
}

export function assetPath(uri) {
    if (!toyPackage || typeof uri !== 'string') return uri;
    return uri.replace(/\.(?:bin|dat)(?=[?#]|$)/i, '.data').replace(/\.txt(?=[?#]|$)/i, '.md');
}
