using EasyMockLib.MatchingPolicies;
using EasyMockLib.Models;

namespace EasyMockTests
{
    /// <summary>
    /// Body matching on configured paths must behave the same for JSON (REST) and XML (SOAP):
    ///  - a path missing from both the request and the mock counts as equal;
    ///  - a path missing from only one of them does not.
    /// Each test puts a decoy mock first: when no mock matches, the matchers fall back to the first mock,
    /// so getting "target" back proves the target mock really matched.
    /// </summary>
    public class BodyMatchTests
    {
        private const string Decoy = "decoy";
        private const string Target = "target";

        // The decoy has a value no test request uses for every configured path, so it never matches itself.
        private static readonly string[] DecoyFields = ["id=decoy", "name=decoy", "customer=<address>decoy</address>"];

        // Each field is written as "name=value"; the value "null" means an explicit JSON null.
        private static string Json(params string[] fields)
        {
            return "{" + string.Join(",", fields.Select(f =>
            {
                var (name, value) = Split(f);
                return value == "null" ? $"\"{name}\":null" : $"\"{name}\":\"{value}\"";
            })) + "}";
        }

        private static string Xml(params string[] fields)
        {
            return "<soapenv:Envelope xmlns:soapenv=\"http://schemas.xmlsoap.org/soap/envelope/\"><soapenv:Body><OpRequest>"
                + string.Concat(fields.Select(f =>
                {
                    var (name, value) = Split(f);
                    return $"<{name}>{value}</{name}>";
                }))
                + "</OpRequest></soapenv:Body></soapenv:Envelope>";
        }

        private static (string, string) Split(string field)
        {
            var parts = field.Split('=', 2);
            return (parts[0], parts[1]);
        }

        private static MockNode Mock(string description, ServiceType serviceType, string body)
        {
            return new MockNode
            {
                Url = "/api/x",
                MethodName = "POST",
                ServiceType = serviceType,
                Description = description,
                Request = new Request { RequestBody = new Body { Content = body } }
            };
        }

        private static string? MatchJson(string[] incoming, string[] mock, List<string> paths)
        {
            var mocks = new[]
            {
                Mock(Decoy, ServiceType.REST, Json(DecoyFields)),
                Mock(Target, ServiceType.REST, Json(mock)),
            };
            return new JsonMockMatch().MatchMock(Json(incoming), "/api/x", mocks, paths)?.Description;
        }

        private static string? MatchXml(string[] incoming, string[] mock, List<string> paths)
        {
            var mocks = new[]
            {
                Mock(Decoy, ServiceType.SOAP, Xml(DecoyFields)),
                Mock(Target, ServiceType.SOAP, Xml(mock)),
            };
            return new XmlMockMatch().MatchMock(Xml(incoming), "/api/x", mocks, paths)?.Description;
        }

        // incoming fields | mock fields | configured paths | expected
        private static IEnumerable<TestCaseData> Scenarios()
        {
            yield return new TestCaseData(new[] { "other=1" }, new[] { "other=2" }, new[] { "id" }, Target)
                .SetName("{m}_PathMissingInBoth_Matches");
            yield return new TestCaseData(new[] { "other=1" }, new[] { "id=1" }, new[] { "id" }, Decoy)
                .SetName("{m}_PathMissingInIncomingOnly_DoesNotMatch");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "other=1" }, new[] { "id" }, Decoy)
                .SetName("{m}_PathMissingInMockOnly_DoesNotMatch");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "id=1" }, new[] { "id" }, Target)
                .SetName("{m}_PathPresentAndEqual_Matches");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "id=2" }, new[] { "id" }, Decoy)
                .SetName("{m}_PathPresentAndDifferent_DoesNotMatch");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "id=1" }, new[] { "id", "name" }, Target)
                .SetName("{m}_OnePathEqual_OtherMissingInBoth_Matches");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "id=2" }, new[] { "id", "name" }, Decoy)
                .SetName("{m}_OnePathDifferent_OtherMissingInBoth_DoesNotMatch");
            yield return new TestCaseData(new[] { "id=1" }, new[] { "id=1", "name=a" }, new[] { "id", "name" }, Decoy)
                .SetName("{m}_OnePathEqual_OtherMissingInIncomingOnly_DoesNotMatch");
            yield return new TestCaseData(new[] { "id=1", "name=a" }, new[] { "id=1" }, new[] { "id", "name" }, Decoy)
                .SetName("{m}_OnePathEqual_OtherMissingInMockOnly_DoesNotMatch");
            yield return new TestCaseData(new[] { "x=1" }, new[] { "y=2" }, new[] { "id", "name" }, Target)
                .SetName("{m}_AllPathsMissingInBoth_Matches");
        }

        [TestCaseSource(nameof(Scenarios))]
        public void JsonMatch(string[] incoming, string[] mock, string[] paths, string expected)
        {
            Assert.That(MatchJson(incoming, mock, [.. paths]), Is.EqualTo(expected));
        }

        [TestCaseSource(nameof(Scenarios))]
        public void XmlMatch(string[] incoming, string[] mock, string[] paths, string expected)
        {
            Assert.That(MatchXml(incoming, mock, [.. paths]), Is.EqualTo(expected));
        }

        [TestCaseSource(nameof(Scenarios))]
        public void JsonAndXmlAgree(string[] incoming, string[] mock, string[] paths, string expected)
        {
            Assert.That(MatchXml(incoming, mock, [.. paths]), Is.EqualTo(MatchJson(incoming, mock, [.. paths])));
        }

        [Test]
        public void Json_ExplicitNull_IsNotTheSameAsMissing()
        {
            Assert.That(MatchJson(["id=null"], ["id=null"], ["id"]), Is.EqualTo(Target));
            Assert.That(MatchJson(["id=null"], ["other=1"], ["id"]), Is.EqualTo(Decoy));
            Assert.That(MatchJson(["other=1"], ["id=null"], ["id"]), Is.EqualTo(Decoy));
        }

        [Test]
        public void Xml_NestedPathMissingInBoth_Matches()
        {
            Assert.That(MatchXml(["id=1"], ["id=1"], ["customer/address"]), Is.EqualTo(Target));
            Assert.That(MatchXml(["customer=<address>a</address>"], ["id=1"], ["customer/address"]), Is.EqualTo(Decoy));
        }
    }
}
