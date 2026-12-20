// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/MajdataCore/JudgeLineStyles.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using System;
using System.Globalization;

namespace MajdataCore
{
    public static class JudgeLineStyles
    {
        public static readonly int[] Available = { 0, 1, 2, 3 };
        public static bool TryParse(string text, out int style)
        {
            if (string.Equals(text.Trim(), "false", StringComparison.OrdinalIgnoreCase))
            { style = 0; return true; }
            // Reserve positive IDs for additional styles without changing the chart format.
            return int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out style)
                && style >= 0 && style <= 65535;
        }
        public static int Supported(int style) => Array.IndexOf(Available, style) >= 0 ? style : 1;
    }
}
