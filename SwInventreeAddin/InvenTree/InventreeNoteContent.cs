using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace SwInventreeAddin.InvenTree
{
    /// <summary>
    /// Converts between the plain text the add-in keeps in a SolidWorks custom
    /// property and the HTML an InvenTree Note stores. Servers from API v537
    /// keep note content as sanitised HTML (the legacy markdown notes were
    /// converted to HTML on upgrade), so plain text must be encoded on Push and
    /// markup stripped on Fetch — otherwise tags leak into the document and
    /// the notes comparison never matches.
    /// </summary>
    internal static class InventreeNoteContent
    {
        private static readonly Regex LineBreak =
            new Regex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // Line breaks around list and table tags are layout of the HTML, not text.
        private static readonly Regex ListAndTableTag =
            new Regex(@"(?:(?<!\s)\s+)?(</?(ul|ol|li|table|thead|tbody|tr|td|th)\b[^>]*>)\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // A list or table straight after text ("<li>one<ul>") starts its own line.
        private static readonly Regex ListOrTableAfterText =
            new Regex(@"(?<!^|</?(p|div|li|ul|ol|h[1-6]|table|thead|tbody|tr|td|th|pre|blockquote)\b[^>]*>)(?=<(ul|ol|table)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        // The web editor wraps cell and list item text in a paragraph. A cell's end
        // separates words; blocks closing together ("</p></li>") end one line, not two.
        private static readonly Regex CellEnd =
            new Regex(@"(</p\s*>)?</t[dh]\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BlockEnd =
            new Regex(@"(</(p|div|li|ul|ol|h[1-6]|tr|pre|blockquote)\s*>)+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex AnyTag =
            new Regex(@"<[^>]*>", RegexOptions.Compiled);

        public static string ToPlainText(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return string.Empty;

            var text = html.Replace("\r\n", "\n");
            text = LineBreak.Replace(text, "\n");
            text = ListAndTableTag.Replace(text, "$1");
            text = ListOrTableAfterText.Replace(text, "\n");
            text = CellEnd.Replace(text, " ");
            text = BlockEnd.Replace(text, "\n");
            text = AnyTag.Replace(text, string.Empty);
            text = WebUtility.HtmlDecode(text);

            var lines = text.Split('\n').Select(l => l.TrimEnd());
            return string.Join("\n", lines).Trim('\n', ' ');
        }

        public static string ToHtml(string plainText)
        {
            if (string.IsNullOrWhiteSpace(plainText)) return string.Empty;

            var lines = plainText.Replace("\r\n", "\n").Split('\n')
                .Select(WebUtility.HtmlEncode);
            return "<p>" + string.Join("<br>", lines) + "</p>";
        }
    }
}
