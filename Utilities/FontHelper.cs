using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ThreadsES.Utilities
{
    public static class FontHelper
    {
        // Returns pairs of (fileName, alias) where fileName is the font file name as included in Resources/Fonts
        public static IEnumerable<(string fileName, string alias)> GetEmbeddedFonts()
        {
            yield break;
        }

        public static IEnumerable<string> GetFontAliases()
        {
            yield break;
        }
    }
}
