using EasyMockLib;
using EasyMockLib.Models;
using System.Xml;

namespace EasyMockTests
{
    public class RequestClassifierTests
    {
        #region GetServiceType
        [TestCase("GET", null)]
        [TestCase("GET", "")]
        [TestCase("GET", "application/json")]
        [TestCase("GET", "text/xml")]              // GET is always REST
        [TestCase("GET", "text/plain")]            // GET is always REST, whatever the content type
        [TestCase("get", "text/plain")]
        [TestCase("POST", "application/json")]
        [TestCase("POST", "application/json; charset=utf-8")]
        [TestCase("POST", "APPLICATION/JSON")]
        [TestCase("PUT", "application/json")]
        [TestCase("PATCH", "application/json")]
        [TestCase("DELETE", null)]                 // no body, no content type
        [TestCase("POST", null)]
        [TestCase("POST", "")]
        [TestCase("POST", "   ")]
        public void GetServiceType_Rest(string method, string? contentType)
        {
            Assert.That(RequestClassifier.GetServiceType(method, contentType), Is.EqualTo(ServiceType.REST));
        }

        [TestCase("POST", "text/xml")]
        [TestCase("POST", "text/xml; charset=utf-8")]
        [TestCase("POST", "Text/XML")]
        [TestCase("PUT", "text/xml")]
        public void GetServiceType_Soap(string method, string contentType)
        {
            Assert.That(RequestClassifier.GetServiceType(method, contentType), Is.EqualTo(ServiceType.SOAP));
        }

        [TestCase("POST", "text/plain")]
        [TestCase("POST", "application/xml")]
        [TestCase("POST", "application/soap+xml")]
        [TestCase("POST", "application/x-www-form-urlencoded")]
        [TestCase("POST", "multipart/form-data; boundary=abc")]
        [TestCase("PUT", "application/octet-stream")]
        [TestCase("DELETE", "text/html")]
        public void GetServiceType_Unsupported_ReturnsNull(string method, string contentType)
        {
            Assert.That(RequestClassifier.GetServiceType(method, contentType), Is.Null);
        }

        [TestCase("text/xml", true)]
        [TestCase("TEXT/XML; charset=utf-8", true)]
        [TestCase("application/json", false)]
        [TestCase("application/xml", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        public void IsSoapContentType(string? contentType, bool expected)
        {
            Assert.That(RequestClassifier.IsSoapContentType(contentType), Is.EqualTo(expected));
        }
        #endregion

        #region GetSoapAction
        private const string Envelope = """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:prof="http://example.com/profile">
              <soapenv:Header/>
              <soapenv:Body>{0}</soapenv:Body>
            </soapenv:Envelope>
            """;

        [TestCase("<prof:GetProfileRequest><prof:Id>1</prof:Id></prof:GetProfileRequest>", "GetProfile")]
        [TestCase("<prof:GetProfile><prof:Id>1</prof:Id></prof:GetProfile>", "GetProfile")]
        [TestCase("<GetProfileRequest/>", "GetProfile")]
        [TestCase("<prof:UpdateProfileRequest/><prof:Other/>", "UpdateProfile")]   // first element in the body
        public void GetSoapAction_ReturnsOperationName(string body, string expected)
        {
            Assert.That(RequestClassifier.GetSoapAction(string.Format(Envelope, body)), Is.EqualTo(expected));
        }

        [Test]
        public void GetSoapAction_InvalidXml_Throws()
        {
            Assert.Throws<XmlException>(() => RequestClassifier.GetSoapAction("<not xml"));
            Assert.Throws<XmlException>(() => RequestClassifier.GetSoapAction(""));
        }

        [Test]
        public void GetSoapAction_NotASoapEnvelope_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => RequestClassifier.GetSoapAction("<root><Body><GetProfileRequest/></Body></root>"));
        }

        [Test]
        public void GetSoapAction_EmptyBody_ThrowsFormatException()
        {
            Assert.Throws<FormatException>(() => RequestClassifier.GetSoapAction(string.Format(Envelope, "")));
        }
        #endregion
    }
}
