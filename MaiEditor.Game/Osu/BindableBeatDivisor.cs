// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 许可见 MaiEditor.Resources/OSU-LICENCE.txt。将分组切换和刻度映射移至此处供 Web 共用。
// MaiEditor 扩展到 192 分拍，浏览器直接读取当前值，无需框架绑定。
#nullable disable

using System.Linq;
#if !WEB
using osu.Framework.Bindables;
#endif
using osu.Game.Screens.Edit.Compose.Components;

namespace osu.Game.Screens.Edit
{
    public class BindableBeatDivisor
#if !WEB
        : BindableInt
#endif
    {
        public const int MINIMUM_DIVISOR = 1;
        public const int MAXIMUM_DIVISOR = 192;
        private int? lastCustomDivisor;

#if WEB
        public BeatDivisorPresetCollection Group { get; private set; } = BeatDivisorPresetCollection.COMMON;
        public int Value { get; private set; }

        public BindableBeatDivisor(int value = 1) => SetArbitraryDivisor(value);
#else
        public BeatDivisorPresetCollection Group
        {
            get => ValidDivisors.Value;
            private set => ValidDivisors.Value = value;
        }

        public Bindable<BeatDivisorPresetCollection> ValidDivisors { get; } = new Bindable<BeatDivisorPresetCollection>(BeatDivisorPresetCollection.COMMON);

        public BindableBeatDivisor(int value = 1)
            : base(value)
        {
            ValidDivisors.BindValueChanged(_ => updateBindableProperties(), true);
            BindValueChanged(_ => ensureValidDivisor());
        }
#endif

        /// <summary>
        /// Set a divisor, updating the valid divisor range appropriately.
        /// </summary>
        /// <param name="divisor">The intended divisor.</param>
        /// <param name="preferKnownPresets">Forces changing the valid divisors to a known preset.</param>
        /// <returns>Whether the divisor was successfully set.</returns>
        public bool SetArbitraryDivisor(int divisor, bool preferKnownPresets = false)
        {
            if (divisor < MINIMUM_DIVISOR || divisor > MAXIMUM_DIVISOR)
                return false;

            // If the current valid divisor range doesn't contain the proposed value, attempt to find one which does.
            if (preferKnownPresets || !Group.Presets.Contains(divisor))
            {
                if (BeatDivisorPresetCollection.COMMON.Presets.Contains(divisor))
                    Group = BeatDivisorPresetCollection.COMMON;
                else if (BeatDivisorPresetCollection.TRIPLETS.Presets.Contains(divisor))
                    Group = BeatDivisorPresetCollection.TRIPLETS;
                else
                    Group = BeatDivisorPresetCollection.Custom(divisor);
            }

            if (Group.Type == BeatDivisorType.Custom)
                lastCustomDivisor = Group.Presets.Last();

            Value = divisor;
            return true;
        }

        public void CycleDivisorType(int direction)
        {
            int totalTypes = 3;
            BeatDivisorType currentType = Group.Type;
            cycleOnce();

            if (lastCustomDivisor == null && currentType == BeatDivisorType.Custom)
                cycleOnce();

            switch (currentType)
            {
                case BeatDivisorType.Common:
                    SetArbitraryDivisor(4, true);
                    break;

                case BeatDivisorType.Triplets:
                    SetArbitraryDivisor(6, true);
                    break;

                case BeatDivisorType.Custom:
                    SetArbitraryDivisor(lastCustomDivisor.Value);
                    break;
            }

            void cycleOnce() => currentType = (BeatDivisorType)(((int)currentType + totalTypes + direction) % totalTypes);
        }

        public static float GetMappedPosition(float divisor) => 1 - 1 / divisor;

        public int Nearest(float position) => Group.Presets.MinBy(d => Math.Abs(GetMappedPosition(d) - position));

        public void SelectNext()
        {
            var presets = Group.Presets;
            if (presets.Cast<int?>().SkipWhile(preset => preset != Value).ElementAtOrDefault(1) is int newValue)
                Value = newValue;
        }

        public void SelectPrevious()
        {
            var presets = Group.Presets;
            if (presets.Cast<int?>().TakeWhile(preset => preset != Value).LastOrDefault() is int newValue)
                Value = newValue;
        }

#if !WEB
        private void updateBindableProperties()
        {
            ensureValidDivisor();

            MinValue = ValidDivisors.Value.Presets.Min();
            MaxValue = ValidDivisors.Value.Presets.Max();
        }

        private void ensureValidDivisor()
        {
            if (!ValidDivisors.Value.Presets.Contains(Value))
                Value = 1;
        }

        protected override int DefaultPrecision => 1;

        public override void BindTo(Bindable<int> them)
        {
            // bind to valid divisors first (if applicable) to ensure correct transfer of the actual divisor.
            if (them is BindableBeatDivisor otherBeatDivisor)
                ValidDivisors.BindTo(otherBeatDivisor.ValidDivisors);

            base.BindTo(them);
        }

        protected override Bindable<int> CreateInstance() => new BindableBeatDivisor();
#endif
    }
}
