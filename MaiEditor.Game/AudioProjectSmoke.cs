namespace MaiEditor;

public partial class Studio
{
    // 使用真实音频的独立副本，保存和重开均只触及本次创建的临时项目。
    void AudioProjectSmoke()
    {
        string root = Path.GetFullPath("MaiEditor.VisualTests/audio-project");
        Directory.CreateDirectory(root);
        string log = Path.Combine(root, "result.txt");
        File.WriteAllText(log, "");
        string fixture = Path.GetFullPath(args.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal))
            ?? throw new ArgumentException("--audio-audit 需要曲包中的音轨路径"));
        if (!ProjectSource.IsAudio(fixture) || !File.Exists(fixture))
            throw new FileNotFoundException("找不到测试音轨", fixture);
        var temp = Directory.CreateTempSubdirectory("MaiEditor-AudioTest-");
        string music = Path.Combine(temp.FullName, "曲目 01" + Path.GetExtension(fixture));
        string standard = Path.Combine(temp.FullName, "maidata.txt");
        string alias = Path.Combine(temp.FullName, "majdata.txt");
        string saved = "";
        Queue<Action> steps = new();

        void Check(bool ok, string label)
        {
            File.AppendAllText(log, (ok ? "OK " : "FAIL ") + label + Environment.NewLine);
            if (!ok)
                throw new InvalidOperationException($"{label}  doc={doc.Path}  audio={audioFile}  dialogs={dialogs.Count}  message={message}");
        }
        void Pick(string path, FileModeChoice mode = FileModeChoice.Chart)
        {
            steps.Enqueue(() => Browse(mode));
            steps.Enqueue(() => dialogs.Peek().Card.Children.OfType<DialogField>().Last().Text = path);
            steps.Enqueue(() => dialogs.Peek().Submit!());
        }

        steps.Enqueue(() =>
        {
            File.Copy(fixture, music);
            ShowHome(false, false);
        });
        Pick(music);
        steps.Enqueue(() =>
        {
            Check(!modal && welcome == null && doc.Path == null && title == "曲目 01" && page == 0, "独立音乐创建新项目");
            Check(audioFile == music && history.Entries.Count == 0, "未保存前使用所选音乐，不写最近谱面");
            SaveDialog(false);
        });
        steps.Enqueue(() =>
        {
            var dialog = dialogs.Peek();
            var address = dialog.Card.Children.OfType<DialogField>().First();
            // 地址与文件名之间还有筛选框。另存为时初始焦点在文件名上。
            Check(address.Text == temp.FullName && dialog.InitialFocus is DialogField { Text: "maidata.txt" },
                "首次保存默认音乐目录和标准谱面名");
            dialogs.Peek().Close();
            doc.Set(doc.Key, "\n(150){4}1,2,3,4,E");
            doc.Save(standard);
            saved = doc.Text;
            Remember();
            Check(history.Entries is [{ AudioFile: var file }] && file == music, "保存后记录曲谱与自定义音乐关联");
            StartDocument(new Document());
            ReturnHome();
        });
        Pick(music);
        steps.Enqueue(() =>
        {
            Check(!modal && welcome == null && page == 1 && doc.Path == standard && doc.Text == saved &&
                  !doc.Dirty && chart.Notes.Count == 4 && audioFile == music, "从同一 MP3 重开已保存谱面");
            Check(track.IsLoaded && track.Length > 0 && wave != null, "恢复可解码音轨与波形");
            StartDocument(new Document());
            ReturnHome();
            OpenRecent(history.Entries[0]);
            Check(doc.Path == standard && audioFile == music && chart.Notes.Count == 4, "最近项目恢复自定义音乐");
            doc.Set("title", "未保存修改");
        });
        Pick(fixture);
        steps.Enqueue(() =>
        {
            Check(dialogs.Count == 2 && doc.Dirty && audioFile == music, "打开有谱面的音乐先确认替换");
            dialogs.Peek().Close();
            dialogs.Peek().Close();
            Check(!modal && doc.Get("title") == "未保存修改" && doc.Path == standard, "取消替换保留当前项目");
        });
        Pick(fixture, FileModeChoice.Audio);
        steps.Enqueue(() =>
        {
            Check(!modal && doc.Path == standard && doc.Get("title") == "未保存修改" && audioFile == fixture,
                "单独载入音乐不替换已有谱面");
        });
        Pick(fixture);
        steps.Enqueue(() =>
        {
            Check(dialogs.Count == 2, "打开项目仍需确认");
            dialogs.Peek().Submit!();
            string folder = Path.GetDirectoryName(fixture)!;
            Check(!modal && doc.Path == Path.Combine(folder, "maidata.txt") && audioFile == fixture &&
                  !doc.Dirty && chart.Notes.Count > 0 && chart.Errors.Count == 0, "真实曲包通过音乐完整重开");
            Check(imagePath == Path.Combine(folder, "bg.png") && backdrop != null, "重开曲包时同步载入背景");
            Check(File.ReadAllText(standard) == saved, "替换与换曲没有写回原谱面");
            File.Move(standard, alias);
            ReturnHome();
        });
        Pick(music);
        steps.Enqueue(() =>
        {
            Check(!modal && doc.Path == alias && doc.Text == saved && chart.Notes.Count == 4 && audioFile == music, "别名谱面也可自动重开");
        });

        void Finish()
        {
            ChangeTrack(null);
            Scheduler.AddDelayed(() =>
            {
                try
                {
                    File.Delete(standard);
                    File.Delete(alias);
                    File.Delete(music);
                    temp.Delete();
                    if (Environment.ExitCode == 0)
                        File.AppendAllText(log, "PASS");
                }
                catch (Exception ex)
                {
                    File.AppendAllText(log, ex.ToString());
                    Environment.ExitCode = 1;
                }
                Exit();
            }, 600);
        }
        void Next()
        {
            if (!steps.TryDequeue(out var step))
            {
                Finish();
                return;
            }
            Scheduler.AddDelayed(() =>
            {
                try
                {
                    step();
                    Next();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(log, ex.ToString());
                    Environment.ExitCode = 1;
                    Finish();
                }
            }, 250);
        }
        Next();
    }
}
