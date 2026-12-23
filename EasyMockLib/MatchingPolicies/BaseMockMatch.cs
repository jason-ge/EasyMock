using EasyMockLib.Models;

namespace EasyMockLib.MatchingPolicies
{
    public abstract class BaseMockMatch
    {
        protected IEnumerable<MockNode> MatchByQuery(IEnumerable<MockNode> mocks, string url)
        {
            return QueryStringMatcher.FilterByQuery(mocks, url);
        }

        protected bool MatchQuery(MockNode mock, string url)
        {
            return QueryStringMatcher.MatchQuery(mock, url);
        }

        protected static Dictionary<string, List<string>> ParseQuery(string url)
        {
            return QueryStringMatcher.ParseQuery(url);
        }
    }
}
