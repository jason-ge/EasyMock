namespace EasyMockLib.MatchingPolicies
{
    internal static class DictionaryExtenstion
    {
        internal const string Wildcard = "(*)";

        /// <summary>
        /// Returns true when every key in <paramref name="mockQuery"/> is present in <paramref name="incomingQuery"/>
        /// with matching values. Keys and values are compared case-insensitively; the incoming query may contain extra keys.
        /// Values of a repeated key are compared as a set of values regardless of order.
        /// The wildcard "(*)" is only supported as a value (never as a key):
        ///  - a single "(*)" value matches the key with any value(s), including no value or an empty value;
        ///  - when mixed with other values of a repeated key (e.g. "a=1&amp;a=(*)"), each "(*)" matches exactly one value.
        /// </summary>
        public static bool ContainsQuery(this Dictionary<string, List<string>> incomingQuery, Dictionary<string, List<string>> mockQuery)
        {
            if (mockQuery == null || mockQuery.Count == 0)
            {
                return true;
            }
            foreach (var (key, mockValues) in mockQuery)
            {
                if (!incomingQuery.TryGetValue(key, out var incomingValues) || !ValuesMatch(incomingValues, mockValues))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ValuesMatch(List<string> incomingValues, List<string> mockValues)
        {
            if (mockValues.Count == 1 && mockValues[0] == Wildcard)
            {
                return true;
            }
            if (incomingValues.Count != mockValues.Count)
            {
                return false;
            }
            var remaining = new List<string>(incomingValues);
            foreach (var mockValue in mockValues)
            {
                if (mockValue == Wildcard)
                {
                    continue;
                }
                var index = remaining.FindIndex(v => string.Equals(v, mockValue, StringComparison.OrdinalIgnoreCase));
                if (index == -1)
                {
                    return false;
                }
                remaining.RemoveAt(index);
            }
            // Counts are equal, so whatever is left is covered one-to-one by the wildcards.
            return true;
        }
    }
}
