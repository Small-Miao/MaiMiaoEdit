using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using osu.Framework.Android;

namespace MaiEditor;

[Activity(ConfigurationChanges = DEFAULT_CONFIG_CHANGES, Exported = true, LaunchMode = DEFAULT_LAUNCH_MODE,
    MainLauncher = true, ScreenOrientation = ScreenOrientation.SensorLandscape)]
public sealed partial class MainActivity : AndroidGameActivity
{
    protected override osu.Framework.Game CreateGame()
    {
        var root = Studio.AssetRoot;
        Directory.CreateDirectory(root);
        foreach (var folder in new[] { "Skin/sd", "Skin/dx", "Skin/MajdataViewX", "SFX" })
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
            foreach (var name in Assets!.List(folder) ?? [])
                Extract(folder + "/" + name);
        }
        Extract("MaiEditor.png");
        Extract("THIRD-PARTY-NOTICES.txt");
        void Extract(string name)
        {
            string path = Path.Combine(root, name);
            if (File.Exists(path)) return;
            using var stream = Assets!.Open(name);
            using (var output = File.Create(path + ".tmp")) stream.CopyTo(output);
            File.Move(path + ".tmp", path, true);
        }
        return new Studio([]) { MobileHost = this };
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.AddFlags(WindowManagerFlags.Fullscreen | WindowManagerFlags.KeepScreenOn);
    }
}

public partial class Studio
{
    internal static string AssetRoot => Path.Combine(data, "assets-" + typeof(Studio).Assembly.GetName().Version);
}
