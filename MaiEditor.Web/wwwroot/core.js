import { dotnet } from './_framework/dotnet.js';

const runtime = await dotnet.create();
const { MaiEditor } = await runtime.getAssemblyExports('MaiEditor.Web.dll');
export const editor = MaiEditor.WebEditor;
export const studio = MaiEditor.Studio;
export function connect(imports) { runtime.setModuleImports('studio', imports); }
