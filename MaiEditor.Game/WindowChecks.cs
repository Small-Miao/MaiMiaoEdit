// 桌面本机回归。输入只送进当前测试窗口，异步动作按条件推进，失败时保留该步截图和日志。
#if !ANDROID
using osu.Framework.Input.StateChanges;
using osuTK.Input;
using SixLabors.ImageSharp;
namespace MaiEditor;

public partial class Studio
{
    sealed class WindowChecks(Studio app, string folder, int timeout = 14000)
    {
        readonly Queue<(int Delay, string Label, Func<bool>? Ready, Action? Run, string? Image)> steps = [];
        readonly string root = Path.GetFullPath("MaiEditor.VisualTests/" + folder);
        string Log => Path.Combine(root, "result.txt");
        public void Do(Action work, int delay = 115) => steps.Enqueue((delay, "", null, work, null));
        public void Until(string label, Func<bool> ok) => steps.Enqueue((40, label, ok, null, null));
        public void Shot(string name) => steps.Enqueue((350, name, null, null, name));
        public void Check(bool ok, string label)
        {
            File.AppendAllText(Log, (ok ? "OK " : "FAIL ") + label + Environment.NewLine);
            if (!ok) throw new InvalidOperationException(label);
        }
        public void Run(Action? cleanup = null)
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Log, "");
            var mice = app.Host.AvailableInputHandlers.OfType<osu.Framework.Input.Handlers.Mouse.MouseHandler>()
                .Where(h => h.Enabled.Value).ToArray();
            foreach (var handler in mice) handler.Enabled.Value = false;
            var cursor = (osu.Framework.Bindables.Bindable<bool>)app.Host.Window!.CursorInWindow.GetBoundCopy();
            var input = app.GetContainingInputManager()!;
            Send = state => { cursor.Value = true; state.Apply(input.CurrentState, input); };
            void Finish()
            {
                try { cleanup?.Invoke(); }
                catch (Exception error) { File.AppendAllText(Log, error.Message); }
                foreach (var handler in mice) handler.Enabled.Value = true;
                app.Exit();
            }
            void Next()
            {
                if (!steps.TryDequeue(out var step))
                {
                    File.AppendAllText(Log, "PASS");
                    Finish();
                    return;
                }
                double deadline = app.Clock.CurrentTime + timeout;
                async void Execute()
                {
                    try
                    {
                        if (step.Ready != null)
                        {
                            if (!step.Ready())
                            {
                                if (app.Clock.CurrentTime > deadline) throw new TimeoutException(step.Label);
                                app.Scheduler.AddDelayed(Execute, 42);
                                return;
                            }
                            Check(true, step.Label);
                        }
                        step.Run?.Invoke();
                        if (step.Image != null)
                        {
                            using var shot = await app.Host.TakeScreenshotAsync();
                            await shot.SaveAsPngAsync(Path.Combine(root, step.Image + ".png"));
                        }
                        app.Scheduler.Add(Next);
                    }
                    catch (Exception error)
                    {
                        var status = app.dialogs.TryPeek(out var dialog) ? dialog.Status.Text.ToString() : "";
                        Environment.ExitCode = 1;
                        File.AppendAllText(Log, $"FAIL {step.Label}    page={app.page} level={app.doc.Level} modal={app.modal} review={app.review != null}    {app.message}    {status}    {error}");
                        try
                        {
                            using var shot = await app.Host.TakeScreenshotAsync();
                            await shot.SaveAsPngAsync(Path.Combine(root, "failed.png"));
                        }
                        catch (Exception captureError) { File.AppendAllText(Log, captureError.Message); }
                        app.Scheduler.Add(Finish);
                    }
                }
                app.Scheduler.AddDelayed(Execute, step.Delay);
            }
            app.Scheduler.AddDelayed(Next, 300);
        }

        Action<IInput> Send = null!;
        public void Move(Vector2 p) => Send(new MousePositionAbsoluteInput { Position = app.stage.ToScreenSpace(p) });
        public void Wheel(Vector2 point, float delta)
        {
            Move(point);
            Send(new MouseScrollRelativeInput { Delta = new(0, delta) });
        }
        public void MouseState(MouseButton button, bool down) => Send(new MouseButtonInput(button, down));
        public void KeyState(Key key, bool down) => Send(new KeyboardKeyInput(key, down));
        public void Click(Vector2 p, MouseButton key = MouseButton.Left)
        {
            Move(p);
            Send(new MouseButtonInput(key, true));
            Send(new MouseButtonInput(key, false));
        }
        public void Drag(Vector2 origin, Vector2 target)
        {
            Move(origin);
            Send(new MouseButtonInput(MouseButton.Left, true));
            for (int i = 1; i <= 8; i++) Move(origin + (target - origin) * (i / 8f));
            Send(new MouseButtonInput(MouseButton.Left, false));
        }
        public void Press(Key key, bool control = false)
        {
            if (control) Send(new KeyboardKeyInput(Key.ControlLeft, true));
            Send(new KeyboardKeyInput(key, true));
            Send(new KeyboardKeyInput(key, false));
            if (control) Send(new KeyboardKeyInput(Key.ControlLeft, false));
        }
        public void InDialog(int x, int y) => Click((app.stage.Size - app.dialogs.Peek().Card.Size) / 2 + new Vector2(x, y));
    }
}
#endif
