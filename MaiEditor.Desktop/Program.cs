// 桌面入口
using System;
using System.IO;
using osu.Framework;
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
