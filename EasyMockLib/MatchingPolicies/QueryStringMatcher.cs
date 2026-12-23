using EasyMockLib.Models;
using System.Web;

namespace EasyMockLib.MatchingPolicies
{
    /// <summary>
    /// Query string matching shared by the mock matchers and <see cref="MockRepository"/>.
    /// </summary>
    internal static class QueryStringMatcher
    {
        /// <summary>
        /// Returns the mocks whose query string is satisfied by the query string of <paramref name="url"/>.
        /// A request without query parameters only matches mocks without query parameters.
        /// </summary>
        public static MockNode[] FilterByQuery(IEnumerable<MockNode> mocks, string url)
        {
            var incomingQuery = ParseQuery(url);
            if (incomingQuery.Count == 0)
            {
                // Fast path: no need to compare queries (mock URLs without '?' are not parsed at all).
                return mocks.Where(m => !HasQueryParameters(m.Url)).ToArray();
            }
            return mocks.Where(m => incomingQuery.ContainsQuery(ParseQuery(m.Url))).ToArray();
        }

        /// <summary>
        /// Returns true when the query string of <paramref name="url"/> satisfies the query string of <paramref name="mock"/>.
        /// </summary>
        public static bool MatchQuery(MockNode mock, string url)
        {
            var incomingQuery = ParseQuery(url);
            return incomingQuery.Count == 0
                ? !HasQueryParameters(mock.Url)
                : incomingQuery.ContainsQuery(ParseQuery(mock.Url));
        }

        public static bool HasQueryParameters(string url)
        {
            var queryStart = url.IndexOf('?');
            if (queryStart == -1 || queryStart == url.Length - 1)
            {
                return false;
            }
            // Something follows '?', but it may still contain no usable key (e.g. "?&" or "?#frag").
            return ParseQuery(url).Count > 0;
        }

        /// <summary>
        /// Parses the query string of a URL into a case-insensitive lookup of key to all of its values.
        /// Uses <see cref="HttpUtility.ParseQueryString(string)"/> so that keys without a value ("?a"),
        /// keys with an empty value ("?a=") and repeated keys ("?a=1&amp;a=2") are all handled.
        /// </summary>
        public static Dictionary<string, List<string>> ParseQuery(string url)
        {
            var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var queryStart = url.IndexOf('?');
            if (queryStart == -1)
            {
                return result;
            }
            var query = url.Substring(queryStart + 1);
            var fragmentStart = query.IndexOf('#');
            if (fragmentStart > -1)
            {
                query = query.Substring(0, fragmentStart);
            }

            var parsed = HttpUtility.ParseQueryString(query);
            foreach (var key in parsed.AllKeys)
            {
                var values = parsed.GetValues(key);
                if (values == null)
                {
                    continue;
                }
                if (key == null)
                {
                    // ParseQueryString puts segments without '=' (e.g. "?a") under a null key,
                    // with the segment text as the value. Treat each of them as a key with an empty value.
                    foreach (var name in values)
                    {
                        AddValue(result, name, string.Empty);
                    }
                }
                else
                {
                    foreach (var value in values)
                    {
                        AddValue(result, key, value);
                    }
                }
            }
            return result;
        }

        private static void AddValue(Dictionary<string, List<string>> query, string key, string value)
        {
            if (string.IsNullOrEmpty(key))
            {
                // Empty segments such as "?a=1&&b=2" or "?=1" carry no key to match on.
                return;
            }
            if (!query.TryGetValue(key, out var values))
            {
                values = [];
                query.Add(key, values);
            }
            values.Add(value);
        }
    }
}
