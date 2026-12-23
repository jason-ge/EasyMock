using EasyMockLib.MatchingPolicies;
using EasyMockLib.Models;

namespace EasyMockTests
{
    public class IsMockExistTests
    {
        private static MockRepository BuildRepository(params string[] mockUrls)
        {
            return BuildRepository(mockUrls.Select(u => (u, "GET")).ToArray());
        }

        private static MockRepository BuildRepository(params (string Url, string Method)[] mocks)
        {
            var repository = new MockRepository([], []);
            var mockFileNode = new MockFileNode("dummy.json");
            foreach (var (url, method) in mocks)
            {
                mockFileNode.Nodes.Add(new MockNode
                {
                    Url = url,
                    MethodName = method,
                    ServiceType = ServiceType.REST,
                    Description = url
                });
            }
            repository.BuildRepository([mockFileNode]);
            return repository;
        }

        private static void AssertExists(string mockUrl, string incomingUrl, bool expected)
        {
            var repository = BuildRepository(mockUrl);
            bool result = false;
            Assert.DoesNotThrow(() => result = repository.IsMockExist(incomingUrl, "GET"));
            Assert.That(result, Is.EqualTo(expected), $"IsMockExist('{incomingUrl}') with mock '{mockUrl}'");
        }

        #region Path and method
        [TestCase("/api/query", "/api/query", true)]
        [TestCase("/api/query", "/api/other", false)]
        [TestCase("/api/(*)/query", "/api/x/query", true)]
        [TestCase("/api/(*)/query", "/api/x/y/query", false)]
        public void PathMatch(string mockUrl, string incomingUrl, bool expected)
        {
            AssertExists(mockUrl, incomingUrl, expected);
        }

        [Test]
        public void MethodMustMatch()
        {
            var repository = BuildRepository(("/api/query?a=1", "POST"), ("/api/(*)/query?a=1", "POST"));
            Assert.Multiple(() =>
            {
                Assert.That(repository.IsMockExist("/api/query?a=1", "post"), Is.True);
                Assert.That(repository.IsMockExist("/api/query?a=1", "GET"), Is.False);
                Assert.That(repository.IsMockExist("/api/x/query?a=1", "Post"), Is.True);
                Assert.That(repository.IsMockExist("/api/x/query?a=1", "GET"), Is.False);
            });
        }

        [Test]
        public void QueryMustMatchMockWithSameMethod()
        {
            // The GET mock has the right query, but only the POST mock is on the requested method.
            var repository = BuildRepository(("/api/query?a=1", "GET"), ("/api/query?a=2", "POST"));
            Assert.That(repository.IsMockExist("/api/query?a=1", "POST"), Is.False);
            Assert.That(repository.IsMockExist("/api/query?a=2", "POST"), Is.True);
        }
        #endregion

        #region Query scenarios
        [TestCase("/api/query?a", "/api/query?a", true)]                 // no value
        [TestCase("/api/query?a", "/api/query?a=", true)]
        [TestCase("/api/query?a", "/api/query?a=1", false)]
        [TestCase("/api/query?a=", "/api/query?a=", true)]               // empty value
        [TestCase("/api/query?a=", "/api/query?a=1", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=2&a=1", true)]     // repeated values
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1", false)]
        [TestCase("/api/query?a=1&a=2", "/api/query?a=1&a=2&a=3", false)]
        [TestCase("/api/query?a=1", "/api/query?a=1&b=2", true)]         // extra incoming keys are allowed
        [TestCase("/api/query?a=1&b=2", "/api/query?a=1", false)]
        public void QueryMatch(string mockUrl, string incomingUrl, bool expected)
        {
            AssertExists(mockUrl, incomingUrl, expected);
        }

        [TestCase("/api/query?a=(*)", "/api/query?a", true)]
        [TestCase("/api/query?a=(*)", "/api/query?a=", true)]
        [TestCase("/api/query?a=(*)", "/api/query?a=1&a=2", true)]
        [TestCase("/api/query?a=(*)", "/api/query?b=1", false)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1&a=9", true)]
        [TestCase("/api/query?a=1&a=(*)", "/api/query?a=1", false)]
        [TestCase("/api/query?(*)=1", "/api/query?a=1", false)]          // wildcard key is not supported
        [TestCase("/api/(*)/query?a=(*)", "/api/x/query?a=1", true)]
        [TestCase("/api/(*)/query?a=(*)", "/api/x/query?b=1", false)]
        public void WildcardValue(string mockUrl, string incomingUrl, bool expected)
        {
            AssertExists(mockUrl, incomingUrl, expected);
        }

        [TestCase("/api/query?Name=Bob", "/API/Query?nAmE=bOB", true)]
        [TestCase("/API/QUERY?A=1&A=2", "/api/query?a=2&a=1", true)]
        [TestCase("/Api/(*)/Query?A=(*)", "/api/X/query?a", true)]
        [TestCase("/api/query?a=bob", "/API/QUERY?A=bobby", false)]
        public void CaseInsensitive(string mockUrl, string incomingUrl, bool expected)
        {
            AssertExists(mockUrl, incomingUrl, expected);
        }
        #endregion

        #region Incoming request without query parameters
        [TestCase("/api/query", "/api/query?", true)]
        [TestCase("/api/query?", "/api/query", true)]
        [TestCase("/api/query?&", "/api/query", true)]
        [TestCase("/api/query?a=1", "/api/query", false)]
        [TestCase("/api/query?a=1", "/api/query?", false)]
        [TestCase("/api/query?a", "/api/query", false)]
        [TestCase("/api/query?a=(*)", "/api/query", false)]
        [TestCase("/api/(*)/query?a=1", "/api/x/query", false)]
        [TestCase("/api/query", "/api/query?a=1", true)]                 // a mock without query matches any query
        public void IncomingWithoutQuery(string mockUrl, string incomingUrl, bool expected)
        {
            AssertExists(mockUrl, incomingUrl, expected);
        }

        [Test]
        public void IncomingWithoutQuery_TrueWhenAnyMockHasNoQuery()
        {
            var repository = BuildRepository("/api/query?a=1", "/api/query?a=(*)", "/api/query");
            Assert.That(repository.IsMockExist("/api/query", "GET"), Is.True);
        }
        #endregion

        #region Static and dynamic paths
        [Test]
        public void FallsBackToDynamicPath_WhenStaticPathQueryDoesNotMatch()
        {
            var repository = BuildRepository("/api/x/query?a=1", "/api/(*)/query?a=2");
            Assert.Multiple(() =>
            {
                Assert.That(repository.IsMockExist("/api/x/query?a=1", "GET"), Is.True);
                Assert.That(repository.IsMockExist("/api/x/query?a=2", "GET"), Is.True);
                Assert.That(repository.IsMockExist("/api/x/query?a=3", "GET"), Is.False);
                Assert.That(repository.IsMockExist("/api/x/query", "GET"), Is.False);
            });
        }

        [Test]
        public void ChecksEveryMatchingDynamicPath()
        {
            var repository = BuildRepository("/api/(*)/query?a=1", "/(*)/x/query?a=2");
            Assert.That(repository.IsMockExist("/api/x/query?a=2", "GET"), Is.True);
            Assert.That(repository.IsMockExist("/api/x/query?a=3", "GET"), Is.False);
        }
        #endregion

        #region Consistency with GetMock
        private static readonly string[] ConsistencyMocks =
        [
            "/api/query?a",
            "/api/query?a=1&a=2",
            "/api/query?b=(*)",
            "/api/(*)/items?c=",
            "/api/plain",
            "/api/x/query?a=1",
            "/api/(*)/query?a=2",
            "/(*)/x/query?a=3",
        ];

        [TestCase("/api/query")]
        [TestCase("/api/query?")]
        [TestCase("/api/query?a")]
        [TestCase("/api/query?a=")]
        [TestCase("/api/query?a=1")]
        [TestCase("/api/query?a=2&a=1")]
        [TestCase("/api/query?B")]
        [TestCase("/api/query?b=1&b=2")]
        [TestCase("/API/X/Items?C")]
        [TestCase("/api/x/items?c=1")]
        [TestCase("/api/x/items")]
        [TestCase("/api/plain")]
        [TestCase("/api/plain?z=1")]
        [TestCase("/api/missing?a")]
        [TestCase("/api/x/query?a=1")]   // exact path
        [TestCase("/api/x/query?a=2")]   // exact path query fails -> first wildcard path
        [TestCase("/api/x/query?a=3")]   // exact and first wildcard path fail -> second wildcard path
        [TestCase("/api/x/query?a=4")]
        [TestCase("/api/x/query")]
        [TestCase("/api/y/query?a=2")]
        [TestCase("/api/y/query?a=1")]
        public void AgreesWithGetMock(string incomingUrl)
        {
            var repository = BuildRepository(ConsistencyMocks);
            var exists = repository.IsMockExist(incomingUrl, "GET");
            var mock = repository.GetMock(ServiceType.REST, incomingUrl, "GET", "");
            Assert.That(exists, Is.EqualTo(mock != null));
        }
        #endregion
    }
}
