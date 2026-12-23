// 独立加载解析器，不启动页面、音频和画布。
// 运行时通过 onmessage 是否已绑定来区分独立 Worker 与内部线程。
self.addEventListener('message', async ({data}) => {
    try {
        const { dotnet } = await import('./_framework/dotnet.js');
        const runtime = await dotnet.create();
        runtime.setModuleImports('studio', {
            workerProgress: (title,done,total) => postMessage({title,done,total})
        });
        const { MaiEditor } = await runtime.getAssemblyExports('MaiEditor.Web.dll');
        const source = MaiEditor.WebEditor.Decompile(data.text,data.first);
        postMessage({source});
    } catch (error) {
        postMessage({error:String(error)});
    }
}, {once:true});
