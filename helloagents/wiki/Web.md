# MaiEditor 网页版

## 构建

使用 .NET 10 SDK，在仓库根目录执行以下命令。

```sh
dotnet publish MaiEditor.Web -c Release
node tools/web/smoke.mjs
```

将 `MaiEditor.Web/bin/Release/net10.0/publish/wwwroot/` 作为静态目录提供。使用 HTTP 本机开发地址或 HTTPS 站点，服务端为 `.wasm` 指定 `application/wasm`，为 `.js` 指定 JavaScript 类型。网页使用相对路径，部署在子目录时入口 URL 以斜杠结束。

测试使用 Node.js 22 或更高版本及 Chrome 或 Edge，浏览器不在标准位置时设置 `CHROME_PATH`。测试分别挂载在 `/` 与 `/toy/test/`，检查运行时、示例谱面、原版字体和音频。子目录测试用于验证资源路径，B 站网页和 App 的实际容器需要另外验证。

## 曲包与离线审阅

网页版与桌面版共用 `ChartPackage`、`ReviewFile` 和 `PackageArchive`。浏览器将文件按 1 MiB 分块传入独立的临时目录。导入曲包时先读清单，可选择包含或跳过素材。再核对清单摘要、文件内容、媒体头和审阅记录。导入失败或取消会清理临时目录。导出前需为曲包和所选媒体留出足够的浏览器内存。

`.maiz` 保留多难度谱面、播放位置、可选素材和审阅记录。`.maireview` 保留原稿、新版、批注、回复以及可选音轨。文件流程不连接房间服务。

## 素材

静态资源来自仓库的 `Skin`、`SFX`、`Fonts` 和 `MaiEditor.Resources`。保留 [GPL v3](../../LICENSE)、[来源说明与各组件许可](../../MaiEditor.Resources/THIRD-PARTY-NOTICES.txt)。不打包用户曲谱、音乐或本机配置。
