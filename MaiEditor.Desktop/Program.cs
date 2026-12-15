// 桌面入口
using System;
using System.IO;
using osu.Framework;
using MaiEditor;
internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        try
        {
            using var host = Host.GetSuitableDesktopHost("MaiEditor");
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
