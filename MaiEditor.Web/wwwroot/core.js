import { installLocale } from './locale.js';
import { dotnet } from './_framework/dotnet.js';
import { assetPath, toyPackage } from './platform.js';

if (toyPackage) dotnet.withResourceLoader((_type, _name, uri) => {
    const path = assetPath(uri);
    return path === uri ? undefined : path;
});

const runtime = await dotnet.create();
const { MaiEditor } = await runtime.getAssemblyExports('MaiEditor.Web.dll');
export const editor = MaiEditor.WebEditor;
export const studio = MaiEditor.Studio;
installLocale(studio.LocaleCatalog());
export function connect(imports) { runtime.setModuleImports('studio', imports); }
