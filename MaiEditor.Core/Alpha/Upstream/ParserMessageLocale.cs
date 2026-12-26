// SPDX-License-Identifier: GPL-3.0-only
// 来源 Jian04/MajdataViewAlpha @ 82573f7d42c1f7162b7204390387b547f6be7915
// Assets/MajdataCore/ParserMessageLocale.cs。MaiEditor 于 2026-12-20 移植。详见 THIRD-PARTY-NOTICES.txt。
// MaiEditor 于 2026-12-26 适配多语言错误提示。
#nullable disable warnings
using System.Globalization;

namespace MajdataCore
{
    /// <summary>
    /// Chooses the single language used for parser messages. Showing Chinese and
    /// English together doubled the length of every squiggle tooltip, so the
    /// editor sets this from its own UI language and the player follows the
    /// system culture.
    /// </summary>
    public static class ParserMessageLocale
    {
        private static bool? _preferChinese;

        public static bool PreferChinese
        {
            get
            {
                _preferChinese ??= DetectChinese();
                return _preferChinese.Value;
            }
            set => _preferChinese = value;
        }

        /// <summary>
        /// Follows the given UI culture name, for example "zh-CN" or "en-US".
        /// </summary>
        public static void SetCulture(string cultureName)
        {
            _preferChinese = !string.IsNullOrEmpty(cultureName) &&
                             cultureName.StartsWith(
                                 "zh",
                                 System.StringComparison.OrdinalIgnoreCase);
        }

        // MaiEditor 使用同一份语言表补齐日文。先翻译模板，原样保留谱师输入的指令和参数。
        internal static string Local(string chinese) => MaiEditor.Ui.Language == 2 ? MaiEditor.Ui.Tr(chinese) : chinese;
        internal static string Format(System.FormattableString chinese) =>
            MaiEditor.Ui.Language == 2 ? MaiEditor.Ui.F(chinese) : chinese.ToString(CultureInfo.CurrentCulture);

        public static string Pick(string chinese, string english) =>
            PreferChinese || MaiEditor.Ui.Language == 2 ? Local(chinese) : english;

        private static bool DetectChinese()
        {
            try
            {
                return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
                    .Equals("zh", System.StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return true;
            }
        }
    }
}
