namespace DaggerfallWorkshop.Game.Utility
{
    public static class DaggerfallDistance
    {
        // The cheaper the padding, the closer we get to plain substring search
        const float prefixWordsPadding = 0.8f;
        const float wordPrefixPadding = 0.8f;
        const float wordSuffixPadding = 0.4f;
        const float suffixWordsPadding = 0.4f;

        public static IDistance GetDistance()
        {
            return new DaggerfallEditDistance();
        }

        private sealed class DaggerfallEditDistance : EditDistance
        {
            public DaggerfallEditDistance()
                : base(
                    s => s.Trim().ToLowerInvariant(),
                    // Inserting/deleting separators is cheap
                    c => IsSeparator(c) ? 3f : 12f,
                    c => IsSeparator(c) ? 3f : 12f,
                    // fixing separators is cheap
                    (c1, c2) =>
                    {
                        if (IsSeparator(c1) && IsSeparator(c2))
                            return 3f;
                        return 18f;
                    },
                    (s, stop) =>
                    {
                        // exact prefix is very good
                        if (stop == 0)
                            return 0;
                        // beginning of word is good
                        char last_char = s[stop - 1];
                        if (IsSeparator(last_char))
                            return prefixWordsPadding * GetNumberOfWords(s, 0, stop);
                        // Otherwise small cost of longer prefixes
                        int beginningOfWord = stop - 1;
                        while (beginningOfWord > 0 && !IsSeparator(s[beginningOfWord - 1]))
                            beginningOfWord--;
                        return wordPrefixPadding * (stop - beginningOfWord) + prefixWordsPadding * GetNumberOfWords(s, 0, beginningOfWord);
                    },
                    (s, start) =>
                    {
                        int l = s.Length;
                        // exact suffix is very good
                        if (start == l)
                            return 0;
                        // ending of word is good
                        char first_char = s[start];
                        if (IsSeparator(first_char))
                            return suffixWordsPadding * GetNumberOfWords(s, start, l);
                        // Otherwise small cost of longer suffixes
                        int endOfWord = start + 1;
                        while (endOfWord < l && !IsSeparator(s[endOfWord]))
                            endOfWord++;
                        return wordSuffixPadding * (endOfWord - start) + suffixWordsPadding * GetNumberOfWords(s, endOfWord, l);
                    })
            {
            }

            // Equivalent to the seek_cost delegate above, computed in O(L) instead of O(L^2).
            protected override float[] ComputeSeekCosts(string s)
            {
                int l = s.Length;
                float[] costs = new float[l + 1];
                int separators = 0;
                int lastSeparator = -1;
                for (int stop = 1; stop <= l; stop++)
                {
                    int index = stop - 1;
                    if (IsSeparator(s[index]))
                    {
                        separators++;
                        costs[stop] = prefixWordsPadding * separators;
                        lastSeparator = index;
                    }
                    else
                    {
                        int beginningOfWord = lastSeparator + 1;
                        int separatorsBeforeWord = separators;
                        costs[stop] = wordPrefixPadding * (stop - beginningOfWord) +
                                      prefixWordsPadding * separatorsBeforeWord;
                    }
                }
                return costs;
            }

            // Equivalent to the trim_cost delegate above, computed in O(L) instead of O(L^2).
            protected override float[] ComputeTrimCosts(string s)
            {
                int l = s.Length;
                float[] costs = new float[l + 1];
                int[] suffixSeparators = new int[l + 1];
                for (int i = l - 1; i >= 0; i--)
                    suffixSeparators[i] = suffixSeparators[i + 1] + (IsSeparator(s[i]) ? 1 : 0);

                for (int start = 0; start < l; start++)
                {
                    if (IsSeparator(s[start]))
                    {
                        costs[start] = suffixWordsPadding * suffixSeparators[start];
                        continue;
                    }

                    int endOfWord = start + 1;
                    while (endOfWord < l && !IsSeparator(s[endOfWord]))
                        endOfWord++;
                    costs[start] = wordSuffixPadding * (endOfWord - start) +
                                   suffixWordsPadding * suffixSeparators[endOfWord];
                    start = endOfWord - 1;
                }
                return costs;
            }
        }

        private static bool IsSeparator(char c)
        {
            return (c == ' ' | c == '-' | c == '\'');
        }

        private static int GetNumberOfWords(string s, int start, int stop)
        {
            int count = 0;
            for (int i = start; i < stop; i++)
                if (IsSeparator(s[i]))
                    count++;

            return count;
        }
    }
}
