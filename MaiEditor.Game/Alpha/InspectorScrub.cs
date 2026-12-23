using osu.Framework.Input.Events;
using osu.Game.Graphics.Containers;
using osu.Game.Graphics.Sprites;
using osuTK.Input;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class AlphaWorkbench
    {
        OsuScrollContainer? inspectorScroll;
        double savedFieldOffset;
        sealed record Scrub(Snapshot Before, Chart Chart, string Hint, AlphaArgument Argument, OsuSpriteText Value);
        Scrub? scrub;
        public bool Scrubbing => scrub != null;

        readonly PreviewQueue<(string Body,Chart Trial)> fieldQueue = new();
        bool finishingScrub;
        Chart? trialMap;
        string? trialValue;

        void CancelFieldPreview()
        {
            fieldQueue.Cancel();
            finishingScrub=false;
            trialMap=null;
            trialValue=null;
        }

        void QueueFieldPreview()
        {
            string text=source, value=raw;
            var initial=original;
            var effect=token;
            var item=note;
            double at=time, offset=first;
            int lane=stream;
            bool objectEdit=isNote;
            preview=null;
            trialMap=null;
            hint="";
            fieldQueue.Request(()=>
            {
                var next=AlphaEditing.Write(text,initial,at,lane,value,effect,item,objectEdit);
                var trial=next==text?initial:new Codec().Parse(next,offset);
                if(trial.Errors.Count>0)throw new FormatException(trial.Errors[0].Message);
                if(value.Length!=0 && !(objectEdit
                    ? trial.Notes.Any(n=>n.Stream==lane && n.Raw==value && Math.Abs(n.Time-at)<.01)
                    : trial.Alpha?.Tokens.Any(t=>t.Raw==value && Math.Abs(t.Time-at)<.01 && (t.Stream==lane || t.Name=="叠加流"))==true))
                    throw new FormatException("请检查手柄对应的指令或物件");
                return (next,trial);
            });
        }

        void PollFieldPreview()
        {
            bool intermediate=Scrubbing && !finishingScrub || bar?.IsDragged==true;
            fieldQueue.Poll(result=>
            {
                if(!dialog.Current || discarded || app.body!=source)return;
                if (fieldQueue.Busy) { app.UseChart(result.Trial); return; }
                preview=result.Body;
                trialMap=result.Trial;
                trialValue=raw;
                app.UseChart(result.Trial);
                hint="";
                Status();
            },error=>{hint=error.Message;Status();},intermediate);
            if(finishingScrub && !fieldQueue.Busy) FinishScrub(!dialog.Current);
        }

        void ResetFields()
        {
            inspectorScroll = null;
            savedFieldOffset = foldedSections = 0;
        }

        void BeginScrub(int index, AlphaArgument argument, OsuSpriteText label)
        {
            if (Scrubbing || app.doc.EditingLocked) return;
            if (app.Playing) app.Toggle();
            scrub = new(State(), app.chart, hint, argument, label);
            changing = true;
            current = index;
            nextSlide = 0;
        }

        void DragValue(float dx, bool final)
        {
            if (scrub is not { } s || !dialog.Current || finishingScrub) return;
            string value = ScrubValue(s.Argument, dx, app.cfg.Dim);
            string next = s.Argument.Replace(s.Before.Raw, value);
            if (next == raw) return;
            s.Value.Text = FieldValue(s.Argument, value);
            raw = next;
            if (rawLabel != null) rawLabel.Text = Short(raw, 44);
            Preview();
            Status();
            nextSlide = app.Clock.CurrentTime + 35;
        }

        // 预览期间不写文档。松开时仅产生一个撤销点，取消时连同预览和原始字符串一起恢复。
        public void FinishScrub(bool cancel)
        {
            if (scrub is not { } s) return;
            if (!cancel && raw!=s.Before.Raw && fieldQueue.Busy) { finishingScrub=true; return; }
            finishingScrub=false;
            if (cancel || raw==s.Before.Raw) CancelFieldPreview();
            scrub = null;
            changing = false;
            if (cancel || raw == s.Before.Raw || preview == null)
            {
                var error = hint;
                raw = s.Before.Raw;
                preview = s.Before.Body;
                current = s.Before.Index;
                hint = s.Hint;
                app.UseChart(s.Chart);
                if (!cancel && error != "") app.Msg(error);
            }
            else if (dialog.Docked)
            {
                app.UseChart(original);
                dialog.Run(CommitFieldEdit);
                return;
            }
            else
            {
                undo.Add(s.Before);
                if (undo.Count > 64) undo.RemoveAt(0);
                redo.Clear();
            }
            Properties();
        }

        sealed partial class ScrubHandle(AlphaWorkbench owner, int index, AlphaArgument arg, OsuSpriteText label) : ClickableContainer
        {
            protected override bool OnDragStart(DragStartEvent e)
            {
                if (e.Button != MouseButton.Left || Math.Abs(e.Delta.X) <= Math.Abs(e.Delta.Y)) return false;
                owner.BeginScrub(index, arg, label);
                return true;
            }

            float Distance(MouseButtonEvent e) => owner.app.stage.ToLocalSpace(e.ScreenSpaceMousePosition).X -
                owner.app.stage.ToLocalSpace(e.ScreenSpaceMouseDownPosition).X;

            protected override void OnDrag(DragEvent e) => owner.DragValue(Distance(e), false);
            protected override void OnDragEnd(DragEndEvent e)
            {
                owner.DragValue(Distance(e), true);
                owner.FinishScrub(!owner.dialog.Current);
            }
        }
    }
}
