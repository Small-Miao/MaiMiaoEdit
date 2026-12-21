const status = document.querySelector('#boot span');
try {
    const { editor } = await import('./core.js');
    const error = editor.Validate(editor.Example(), 5);
    if (error) throw new Error(error);
    status.textContent = 'Simai Studio   /   v' + editor.Version();
    document.documentElement.dataset.ready = 'true';
} catch (error) {
    status.textContent = '编辑器启动失败　' + error.message;
    console.error(error);
}
