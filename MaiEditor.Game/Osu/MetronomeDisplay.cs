// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// See the LICENCE file in the repository root for full licence text.

using System;
using osu.Framework.Allocation;
using osu.Framework.Audio;
using osu.Framework.Audio.Sample;
using osu.Framework.Audio.Track;
using osu.Framework.Bindables;
using osu.Framework.Graphics;
using osu.Framework.Graphics.Colour;
using osu.Framework.Graphics.Containers;
using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Framework.Threading;
using osu.Framework.Timing;
using osu.Framework.Utils;


using osu.Game.Graphics;

using osu.Game.Overlays;

using osuTK;

namespace osu.Game.Screens.Edit.Timing
{
    public partial class MetronomeDisplay : CompositeDrawable
    {
        private Container swing = null!;

        private osu.Game.Graphics.Sprites.OsuSpriteText bpmText = null!;

        private Drawable weight = null!;
        private Drawable stick = null!;

        private Sample? sampleLatch;

        [Resolved] private OverlayColourProvider overlayColourProvider { get; set; } = null!;
        [Resolved] private MaiEditor.Studio editor {get; set;}=null!;
        private readonly BindableDouble interpolatedBpm = new();
        private bool isSwinging;
        private double effectiveBpm;
        private Sample? tick, downbeat;
        private ScheduledDelegate? latchDelegate;
        [BackgroundDependencyLoader]
        private void load(AudioManager audio)
        {
            sampleLatch = audio.Samples.Get(@"UI/metronome-latch");

            const float taper = 25;
            const float swing_vertical_offset = -23;
            const float lower_cover_height = 32;

            var triangleSize = new Vector2(90, 120 + taper);

            Margin = new MarginPadding(10);

            AutoSizeAxes = Axes.Both;

            tick=audio.Samples.Get("UI/metronome-tick"); downbeat=audio.Samples.Get("UI/metronome-tick-downbeat");

            InternalChildren = new Drawable[]
            {

                new Container
                {
                    Name = @"Taper adjust",
                    Masking = true,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Size = new Vector2(triangleSize.X, triangleSize.Y - taper),
                    Children = new Drawable[]
                    {
                        new Triangle
                        {
                            Name = @"Main body",
                            EdgeSmoothness = new Vector2(1),
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Size = triangleSize,
                            Colour = overlayColourProvider.Background3,
                        },
                    },
                },
                new Circle
                {
                    Name = "Centre marker",
                    Colour = overlayColourProvider.Background5,
                    RelativeSizeAxes = Axes.Y,
                    Width = 2,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Y = -(lower_cover_height + 3),
                    Height = 0.65f,
                },
                swing = new Container
                {
                    Name = @"Swing",
                    RelativeSizeAxes = Axes.Both,
                    Y = swing_vertical_offset,
                    Height = 0.80f,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Children = new[]
                    {
                        stick = new Circle
                        {
                            Name = @"Stick",
                            RelativeSizeAxes = Axes.Y,
                            Colour = overlayColourProvider.Colour2,
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Width = 4,
                        },
                        weight = new Container
                        {
                            Name = @"Weight",
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.Centre,
                            Size = new Vector2(10),
                            Rotation = 180,
                            RelativePositionAxes = Axes.Y,
                            Y = 0.4f,
                            Children = new Drawable[]
                            {
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Shear = new Vector2(0.2f, 0),
                                    Colour = overlayColourProvider.Colour1,
                                    EdgeSmoothness = new Vector2(1),
                                },
                                new Box
                                {
                                    RelativeSizeAxes = Axes.Both,
                                    Shear = new Vector2(-0.2f, 0),
                                    Colour = overlayColourProvider.Colour1,
                                    EdgeSmoothness = new Vector2(1),
                                },
                                new Circle
                                {
                                    Anchor = Anchor.Centre,
                                    Origin = Anchor.Centre,
                                    Colour = ColourInfo.GradientVertical(overlayColourProvider.Colour1, overlayColourProvider.Colour0),
                                    RelativeSizeAxes = Axes.Y,
                                    Width = 1,
                                    Height = 0.9f
                                },
                            }
                        },
                    }
                },
                new Container
                {
                    Name = @"Taper adjust",
                    Masking = true,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    Size = new Vector2(triangleSize.X, triangleSize.Y - taper),
                    Children = new Drawable[]
                    {
                        new Circle
                        {
                            Name = @"Locking wedge",
                            Anchor = Anchor.TopCentre,
                            Origin = Anchor.Centre,
                            Colour = overlayColourProvider.Background1,
                            Size = new Vector2(8),
                        }
                    },
                },
                new Circle
                {
                    Name = @"Swing connection point",
                    Y = swing_vertical_offset,
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.Centre,
                    Colour = overlayColourProvider.Colour0,
                    Size = new Vector2(8)
                },
                new Container
                {
                    Name = @"Lower cover",
                    Anchor = Anchor.BottomCentre,
                    Origin = Anchor.BottomCentre,
                    RelativeSizeAxes = Axes.X,
                    Masking = true,
                    Height = lower_cover_height,
                    Children = new Drawable[]
                    {
                        new Triangle
                        {
                            Anchor = Anchor.BottomCentre,
                            Origin = Anchor.BottomCentre,
                            Size = triangleSize,
                            Colour = overlayColourProvider.Background2,
                            EdgeSmoothness = new Vector2(1),
                            Alpha = 0.8f
                        },
                    }
                },
                bpmText = new osu.Game.Graphics.Sprites.OsuSpriteText
                {
                    Font = OsuFont.Default.With(size: 15), MaxWidth = 91,
                    Colour = overlayColourProvider.Content1,
                    Anchor = Anchor.BottomCentre, Origin = Anchor.BottomCentre, Y=-3
                }
            };
            interpolatedBpm.BindValueChanged(v => bpmText.Text = $"{v.NewValue:0.##} BPM");
        }
        internal bool HasSamples=>tick!=null&&downbeat!=null;
        internal void Tick(bool strong, double beat, double gain)
        {
            var sample=strong?downbeat:tick;
            if(sample!=null)
            {
                sample.Volume.Value=gain;
                sample.Play();
            }
            stick.FlashColour(overlayColourProvider.Content1,beat,Easing.OutQuint);
        }

        protected override void Update()
        {
            base.Update();
            var point=editor.PlaybackPoint;
            int multiplier=editor.MetroDivisor;
            double bpm=point.Bpm*multiplier;
            if(effectiveBpm!=bpm)
            {
                effectiveBpm=bpm;
                float ratio=(float)Interpolation.ApplyEasing(Easing.OutQuad,Math.Clamp((bpm-30)/480,0,1));
                weight.MoveToY((float)Interpolation.Lerp(.1f,.83f,ratio),600,Easing.OutQuint);
                this.TransformBindableTo(interpolatedBpm,bpm,300,Easing.OutExpo);
            }
            if(editor.Playing)
            {
                if(!isSwinging)
                {
                    latchDelegate?.Cancel();
                    swing.ClearTransforms();
                    isSwinging=true;
                }
                // 从音轨相位重建原版半拍预摇，拖动和循环时不累积误差。
                double phase=(editor.PlaybackTime-point.Time)*multiplier/point.Beat+.5;
                double f=Interpolation.ApplyEasing(Easing.InOutQuad,phase-Math.Floor(phase));
                swing.Rotation=(float)((f*2-1)*27.5*(((long)Math.Floor(phase)&1)==0?1:-1));
            }
            else if(isSwinging)
            {
                isSwinging=false;
                bool near=Math.Abs(swing.Rotation)<1;
                swing.Delay(near?0:350).RotateTo(0,near?60:1000,Easing.OutQuint);
                stick.FadeColour(overlayColourProvider.Colour2,1000,Easing.OutQuint);
                latchDelegate=Scheduler.AddDelayed(()=>{
                    if(sampleLatch!=null&&editor.MetronomeEnabled)
                    {
                        sampleLatch.Volume.Value=editor.ClockVolume;
                        sampleLatch.Play();
                    }
                },near?0:730);
            }
        }
    }
}
