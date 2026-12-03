using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Schedule.Core.Services
{
    /// <summary>
    /// Puts the pictures an HTML document points at next to itself (like &lt;img src="documentation-assets/step-1.png"&gt;)
    /// straight into the page, so it shows them without fetching anything else. Used by the document viewer on cards and
    /// for the copies kept in Docs.
    /// </summary>
    public static class DocumentPictures
    {
        // <img src="documentation-assets/step-1.png"> and the like: a picture next to the document (not a web address or data)
        private static readonly Regex LocalPicture = new(
            @"(\bsrc\s*=\s*)([""'])([^""'#?:]+\.(?:png|jpe?g|gif|webp))\2",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// The page with every picture <paramref name="find"/> can supply put into it. Pictures it can't find are left as
        /// they are. Only pages saved as UTF-8 (nearly all of them) are changed, so nothing else gets garbled.
        /// </summary>
        public static async Task<byte[]> InlineAsync(byte[] html, Func<string, Task<(byte[] Data, string ContentType)?>> find)
        {
            string text;
            try
            {
                text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(html);
            }
            catch (DecoderFallbackException)
            {
                return html;
            }

            List<Match> found = LocalPicture.Matches(text).ToList();
            if (found.Count == 0)
            {
                return html;
            }

            var pictures = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in found.Select(m => m.Groups[3].Value).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (await find(path) is { } file && file.ContentType.StartsWith("image/"))
                {
                    pictures[path] = $"data:{file.ContentType};base64,{Convert.ToBase64String(file.Data)}";
                }
            }
            if (pictures.Count == 0)
            {
                return html;
            }

            string changed = LocalPicture.Replace(text, m =>
                pictures.TryGetValue(m.Groups[3].Value, out string data) ? m.Groups[1].Value + m.Groups[2].Value + data + m.Groups[2].Value : m.Value);
            return Encoding.UTF8.GetBytes(changed);
        }

        /// <summary>"documentation-assets/step%201.png" → "step 1.png".</summary>
        public static string FileNameOf(string path)
        {
            string decoded = Uri.UnescapeDataString(path ?? "").Replace('\\', '/');
            return decoded.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim() ?? "";
        }

        /// <summary>The same file apart from the end of its name (a big .png saved as .jpg still counts).</summary>
        public static bool SameBaseName(string a, string b) =>
            string.Equals(Path.GetFileNameWithoutExtension(a), Path.GetFileNameWithoutExtension(b), StringComparison.OrdinalIgnoreCase);
    }
}
