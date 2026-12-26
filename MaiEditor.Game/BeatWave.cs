using osu.Framework.Audio.Track;

namespace MaiEditor;

public partial class Studio
{
    int waveSamples;
    async void ReadPeaks(Waveform? source)
    {
        waveSamples = 0;
        if (source == null || !smoke)
            return;
        try
        {
            int count = (await source.GetPointsAsync().ConfigureAwait(false)).Count();
            Scheduler.Add(() => { if (wave == source) waveSamples = count; });
        }
        catch (Exception e)
        {
            Scheduler.Add(() => { if (wave == source) throw new InvalidOperationException(Ui.Tr("不能读取音轨波形"), e); });
        }
    }
}
