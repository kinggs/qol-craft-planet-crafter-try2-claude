using System;

namespace QolCraft.Logic
{
    /// <summary>
    /// Per-container exclusion by label (STO-6). Matches the literal tag (default "[private]") and
    /// the bare inner word on word boundaries, case-insensitively: "Private", "Iron (private)" and
    /// "[private]" match; "Deprived" and "privateer" do not.
    /// </summary>
    public static class PrivateTag
    {
        public const string DefaultTag = "[private]";

        public static bool IsPrivate(string label, string tag = DefaultTag)
        {
            if (string.IsNullOrEmpty(label))
            {
                return false;
            }
            if (string.IsNullOrWhiteSpace(tag))
            {
                tag = DefaultTag;
            }
            tag = tag.Trim();
            if (label.IndexOf(tag, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
            string word = tag.Trim('[', ']', '(', ')', '{', '}', '<', '>', ' ');
            return word.Length > 0 && ContainsWholeWord(label, word);
        }

        public static bool ContainsWholeWord(string text, string word)
        {
            int start = 0;
            while (start <= text.Length - word.Length)
            {
                int at = text.IndexOf(word, start, StringComparison.OrdinalIgnoreCase);
                if (at < 0)
                {
                    return false;
                }
                bool leftOk = at == 0 || !char.IsLetterOrDigit(text[at - 1]);
                int end = at + word.Length;
                bool rightOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
                if (leftOk && rightOk)
                {
                    return true;
                }
                start = at + 1;
            }
            return false;
        }
    }
}
