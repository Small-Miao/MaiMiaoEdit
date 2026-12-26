// 桌面入口
using System;
using System.IO;
using System.Runtime.InteropServices;
using osu.Framework;
using osu.Framework.Platform;
using MaiEditor;
using MaiEditor.Updates;
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            if (DesktopUpdate.HandleStartup(args)) return;
            // 窗口回归会改变框架窗口模式及输入设置，使用独立的测试配置。
            using var host = Host.GetSuitableDesktopHost(Array.IndexOf(args, "--smoke") >= 0 ? "MaiEditor.Tests" : "MaiEditor");
            // 显式指定 OpenGL 时，在 SDL 创建窗口前加载系统库并保留到进程结束。
            // 部分 Windows 驱动在窗口销毁后仍会清理线程。只指定渲染器时框架默认使用 OpenGL 表面。
            if (OperatingSystem.IsWindows() &&
                (FrameworkEnvironment.PreferredGraphicsSurface == GraphicsSurfaceType.OpenGL ||
                 (FrameworkEnvironment.PreferredGraphicsSurface == null && FrameworkEnvironment.PreferredGraphicsRenderer != null)))
                NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, "opengl32.dll"), out _);
            using var game = new Studio(args);
            host.Run(game);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(Path.GetTempPath(), "MaiEditor-crash.log"), e.ToString());
            throw;
        }
    }
}
