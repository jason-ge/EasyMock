using EasyMockLib.MatchingPolicies;
using EasyMockLib.Models;

namespace EasyMockTests
{
    public class QueryStringMatchTests
    {
        private const string Matched = "matched";

        private static MockRepository BuildRepository(params string[] mockUrls)
        {
            var repository = new MockRepository([], []);
            var mockFileNode = new MockFileNode("dummy.json");
            foreach (var (url, i) in mockUrls.Select((u, i) => (u, i)))
            {
                mockFileNode.Nodes.Add(new MockNode
                {
                    Url = url,
                    MethodName = "GET",
                    ServiceType = ServiceType.REST,
                    Description = mockUrls.Length == 1 ? Matched : $"mock{i}"
                });
            }
            repository.BuildRepository([mockFileNode]);
            return repository;
        }

        private static MockNode? GetMock(string mockUrl, string incomingUrl)
        {
            return BuildRepository(mockUrl).GetMock(ServiceType.REST, incomingUrl, "GET", "");
        }

        private static void AssertMatch(string mockUrl, string incomingUrl, bool expected)
        {
            MockNode? result = null;
            Assert.DoesNotThrow(() => result = GetMock(mockUrl, incomingUrl));
            if (expected)
            {
                Assert.That(result, Is.Not.Null, $"Expected mock '{mockUrl}' to match '{incomingUrl}'");
                Assert.That(result!.Description, Is.EqualTo(Matched));
            }
            else
            {
                Assert.That(result, Is.Null, $"Expected mock '{mockUrl}' not to match '{incomingUrl}'");
            }
        }

        #region 1. No value: "?a"
        [TestCase("/api/query?a", "/api/query?a", true)]
        [TestCase("/api/query?a", "/api/query?a&b=2", true)]
        [TestCase("/api/query?a", "/api/query?b=2&a", true)]
        [TestCase("/api/query?a", "/api/query?a=", true)]   // no value and empty value are equivalent
        [TestCase("/api/query?a", "/api/query?a=1", false)]
        [TestCase("/api/query?a", "/api/query?b", false)]
        [TestCase("/api/query?a&b", "/api/query?b&a", true)]
        [TestCase("/api/query?a&b", "/api/query?a", false)]
        [TestCase("/api/query?a=1", "/api/query?a", false)]
        [TestCase("/api/query?a=1&b=2", "/api/query?a=1&b", false)]
        public void NoValue(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region 2. Empty value: "?a="
        [TestCase("/api/query?a=", "/api/query?a=", true)]
        [TestCase("/api/query?a=", "/api/query?a", true)]   // no value and empty value are equivalent
        [TestCase("/api/query?a=", "/api/query?a=&b=2", true)]
        [TestCase("/api/query?a=", "/api/query?a=1", false)]
        [TestCase("/api/query?a=", "/api/query?b=", false)]
        [TestCase("/api/query?a=&b=", "/api/query?b=&a=", true)]
        [TestCase("/api/query?a=1", "/api/query?a=", false)]
        [TestCase("/api/query?a=1&b=2", "/api/query?a=1&b=", false)]
        public void EmptyValue(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region 3. Repeated values: "?a=1&a=2"
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1&a=2", true)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=2&a=1", true)]   // order of values does not matter
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1&b=3&a=2", true)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=2", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1&a=2&a=3", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1&a=1", false)]
        [TestCase("/api/query?a=1", "/api/query?a=1&a=2", false)]
        [TestCase("/api/query?a=1&a=1", "/api/query?a=1&a=1", true)]
        [TestCase("/api/query?a=1&a=1", "/api/query?a=1", false)]
        [TestCase("/api/query?a&a", "/api/query?a&a", true)]
        [TestCase("/api/query?a&a", "/api/query?a", false)]
        [TestCase("/api/query?a=&a=1", "/api/query?a&a=1", true)]
        [TestCase("/api/query?a=&a=1", "/api/query?a=1", false)]
        public void RepeatedValues(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region 4. Wildcard value "(*)" against the scenarios above
        [TestCase("/api/query?a=(*)", "/api/query?a", true)]           // no value
        [TestCase("/api/query?a=(*)", "/api/query?a=", true)]          // empty value
        [TestCase("/api/query?a=(*)", "/api/query?a=1&a=2", true)]     // repeated values
        [TestCase("/api/query?a=(*)", "/api/query?a=1", true)]
        [TestCase("/api/query?a=(*)", "/api/query?b=1", false)]        // key must still be present
        [TestCase("/api/query?a=(*)", "/api/query?b", false)]
        [TestCase("/api/query?a=(*)&b=2", "/api/query?a&b=2", true)]
        [TestCase("/api/query?a=(*)&b=2", "/api/query?a=&b=2", true)]
        [TestCase("/api/query?a=(*)&b=2", "/api/query?a=1&a=2&b=2", true)]
        [TestCase("/api/query?a=(*)&b=2", "/api/query?a=1&b=3", false)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1&a=2", true)]  // wildcard mixed with values matches one value each
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=9&a=1", true)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1&a", true)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1&a=", true)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=2&a=3", false)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1", false)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1&a=2&a=3", false)]
        [TestCase("/api/query?a=(*)&a=(*)", "/api/query?a=1&a=2", true)]
        [TestCase("/api/query?a=(*)&a=(*)", "/api/query?a=1", false)]
        public void WildcardValue(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }

        [TestCase("/api/query?(*)=1", "/api/query?a=1", false)]
        [TestCase("/api/query?(*)=1", "/api/query?b=1", false)]
        [TestCase("/api/query?(*)", "/api/query?a", false)]
        [TestCase("/api/query?(*)=(*)", "/api/query?a=1", false)]
        [TestCase("/api/query?(*)=1", "/api/query?(*)=1", true)]      // a "(*)" key is only matched literally
        public void WildcardKey_IsNotSupported(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }

        [TestCase("/api/query?a=(*)", "/api/query?a=(*)", true)]
        [TestCase("/api/query?a=1", "/api/query?a=(*)", false)]       // wildcard in the incoming request has no special meaning
        public void WildcardInIncomingRequest_IsLiteral(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region 5. Case sensitivity
        [TestCase("/api/query?a=1", "/API/Query?a=1", true)]
        [TestCase("/Api/QUERY?a=1", "/api/query?a=1", true)]
        [TestCase("/api/query?a=1", "/api/query?A=1", true)]
        [TestCase("/api/query?Name=Bob", "/api/query?nAmE=bOB", true)]
        [TestCase("/API/Query?NAME=BOB", "/api/query?name=bob", true)]
        [TestCase("/api/query?a=x&a=y", "/api/query?A=Y&a=X", true)]   // repeated key with mixed-case key names
        [TestCase("/api/query?a", "/api/query?A", true)]
        [TestCase("/api/query?A=", "/api/query?a=", true)]
        [TestCase("/api/query?a=(*)", "/API/QUERY?A=Anything", true)]
        [TestCase("/api/(*)/query?a=Bob", "/API/Users/QUERY?A=bob", true)]
        [TestCase("/api/query?a=bob", "/API/QUERY?A=bobby", false)]
        public void CaseInsensitive(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region 6. Incoming request without query parameters
        [TestCase("/api/query", "/api/query", true)]
        [TestCase("/api/query", "/api/query?", true)]
        [TestCase("/api/query?", "/api/query", true)]
        [TestCase("/api/query?", "/api/query?", true)]
        [TestCase("/api/query?&", "/api/query", true)]           // '?' followed by no usable key
        [TestCase("/api/query", "/api/query?&", true)]
        [TestCase("/api/query?a=1", "/api/query", false)]
        [TestCase("/api/query?a=1", "/api/query?", false)]
        [TestCase("/api/query?a", "/api/query", false)]
        [TestCase("/api/query?a=", "/api/query", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query", false)]
        [TestCase("/api/query?a=(*)", "/api/query", false)]      // wildcard value still requires the key
        [TestCase("/api/(*)/query?a=1", "/api/x/query", false)]
        [TestCase("/api/(*)/query", "/api/x/query", true)]
        [TestCase("/api/query", "/api/query?a=1", true)]         // a mock without query matches any query
        public void IncomingWithoutQuery(string mockUrl, string incomingUrl, bool expected)
        {
            AssertMatch(mockUrl, incomingUrl, expected);
        }

        [TestCase("/api/query")]
        [TestCase("/api/query?")]
        [TestCase("/API/Query")]
        public void IncomingWithoutQuery_SelectsMockWithoutQuery_EvenWhenListedLast(string incomingUrl)
        {
            var repository = BuildRepository(
                "/api/query?a=1",
                "/api/query?a=(*)",
                "/api/query");
            var result = repository.GetMock(ServiceType.REST, incomingUrl, "GET", "");
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Description, Is.EqualTo("mock2"));
        }

        [Test]
        public void IncomingWithoutQuery_ReturnsNull_WhenAllMocksRequireQuery()
        {
            var repository = BuildRepository("/api/query?a=1", "/api/query?a=(*)");
            Assert.That(repository.GetMock(ServiceType.REST, "/api/query", "GET", ""), Is.Null);
        }
        #endregion

        #region 7. Fallback from exact path to wildcard paths
        [TestCase("/api/x/query?a=1", "mock0")]    // exact path wins when its query matches
        [TestCase("/api/x/query?a=2", "mock1")]    // exact path query fails -> wildcard path
        [TestCase("/API/X/Query?A=2", "mock1")]
        [TestCase("/api/y/query?a=2", "mock1")]
        [TestCase("/api/x/query?a=3", "mock2")]    // exact and first wildcard path fail -> next wildcard path
        public void FallsBackToWildcardPath_WhenQueryDoesNotMatch(string incomingUrl, string expectedDescription)
        {
            var repository = BuildRepository(
                "/api/x/query?a=1",
                "/api/(*)/query?a=2",
                "/(*)/x/query?a=3");
            var result = repository.GetMock(ServiceType.REST, incomingUrl, "GET", "");
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Description, Is.EqualTo(expectedDescription));
        }

        [TestCase("/api/x/query?a=4")]
        [TestCase("/api/x/query")]
        [TestCase("/api/y/query?a=1")]
        public void FallsBackToWildcardPath_ReturnsNull_WhenNoPathMatchesQuery(string incomingUrl)
        {
            var repository = BuildRepository(
                "/api/x/query?a=1",
                "/api/(*)/query?a=2",
                "/(*)/x/query?a=3");
            Assert.That(repository.GetMock(ServiceType.REST, incomingUrl, "GET", ""), Is.Null);
        }

        [Test]
        public void FallsBackToWildcardPath_WhenExactPathHasNoMockForMethod()
        {
            var repository = new MockRepository([], []);
            var mockFileNode = new MockFileNode("dummy.json");
            mockFileNode.Nodes.Add(new MockNode { Url = "/api/x/query", MethodName = "POST", ServiceType = ServiceType.REST, Description = "post" });
            mockFileNode.Nodes.Add(new MockNode { Url = "/api/(*)/query", MethodName = "GET", ServiceType = ServiceType.REST, Description = "get" });
            repository.BuildRepository([mockFileNode]);

            Assert.That(repository.GetMock(ServiceType.REST, "/api/x/query", "GET", "")?.Description, Is.EqualTo("get"));
            Assert.That(repository.GetMock(ServiceType.REST, "/api/x/query", "POST", "")?.Description, Is.EqualTo("post"));
        }
        #endregion

        #region Selection among multiple mocks
        [TestCase("/api/query?a", "mock0")]
        [TestCase("/api/query?a=", "mock0")]
        [TestCase("/api/query?a=1&a=2", "mock1")]
        [TestCase("/api/query?a=2&a=1", "mock1")]
        [TestCase("/api/query?a=3", "mock2")]
        [TestCase("/api/query?A=3&B=4", "mock2")]
        public void SelectsMockMatchingQuery(string incomingUrl, string expectedDescription)
        {
            var repository = BuildRepository(
                "/api/query?a",
                "/api/query?a=1&a=2",
                "/api/query?a=(*)");
            var result = repository.GetMock(ServiceType.REST, incomingUrl, "GET", "");
            Assert.That(result, Is.Not.Null);
            Assert.That(result!.Description, Is.EqualTo(expectedDescription));
        }

        [Test]
        public void SelectsMockMatchingQuery_ReturnsNull_WhenNoMockMatches()
        {
            var repository = BuildRepository("/api/query?a", "/api/query?a=1&a=2");
            Assert.That(repository.GetMock(ServiceType.REST, "/api/query?a=1", "GET", ""), Is.Null);
            Assert.That(repository.GetMock(ServiceType.REST, "/api/query?b", "GET", ""), Is.Null);
        }
        #endregion
    }
}
