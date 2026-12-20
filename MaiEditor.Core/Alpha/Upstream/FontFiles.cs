// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/MajdataCore/FontFiles.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
#nullable disable warnings
using System;
using System.IO;

namespace MajdataCore
{
    public static class FontFiles
    {
        public static bool IsFontFile(string path)
        {
            var extension = Path.GetExtension(path) ?? "";
            return extension.Equals(".ttf", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".otf", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".ttc", StringComparison.OrdinalIgnoreCase);
        }
    }
}
