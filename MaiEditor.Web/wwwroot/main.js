const status = document.querySelector('#boot span');
try {
    const { editor } = await import('./core.js');
    const error = editor.Validate(editor.Example(), 5);
    if (error) throw new Error(error);
    const { start } = await import('./studio.js');
    await start();
    document.querySelector('#boot').style.display = 'none';
    document.documentElement.dataset.ready = 'true';
} catch (error) {
    status.textContent = '编辑器启动失败　' + error.message;
    console.error(error);
}
