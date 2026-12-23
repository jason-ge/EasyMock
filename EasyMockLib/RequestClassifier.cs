using EasyMockLib.Models;
using System.Xml.Linq;

namespace EasyMockLib
{
    /// <summary>
    /// Decides how an incoming HTTP request is handled by the mock service.
    /// </summary>
    public static class RequestClassifier
    {
        public const string JsonContentType = "application/json";
        public const string SoapContentType = "text/xml";

        private static readonly XNamespace SoapEnvelopeNamespace = "http://schemas.xmlsoap.org/soap/envelope/";

        /// <summary>
        /// Returns the service type for a request, or null when its content type is not supported.
        /// GET requests and requests without a content type (e.g. DELETE or POST without a body) are REST.
        /// Content types are compared case-insensitively and may carry parameters such as "; charset=utf-8".
        /// </summary>
        public static ServiceType? GetServiceType(string httpMethod, string? contentType)
        {
            if (httpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(contentType)
                || contentType.StartsWith(JsonContentType, StringComparison.OrdinalIgnoreCase))
            {
                return ServiceType.REST;
            }
            if (IsSoapContentType(contentType))
            {
                return ServiceType.SOAP;
            }
            return null;
        }

        public static bool IsSoapContentType(string? contentType)
        {
            return contentType != null && contentType.StartsWith(SoapContentType, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Returns the SOAP action of a SOAP envelope: the name of the first element in the SOAP body,
        /// without a "Request" suffix. Throws when the content is not a SOAP envelope with a non-empty body.
        /// </summary>
        public static string GetSoapAction(string soapEnvelope)
        {
            XDocument doc = XDocument.Parse(soapEnvelope);
            var body = doc.Descendants(SoapEnvelopeNamespace + "Body").FirstOrDefault()
                ?? throw new FormatException("The request is not a SOAP envelope: no soap:Body element was found.");
            var operation = body.Elements().FirstOrDefault()
                ?? throw new FormatException("The SOAP body is empty.");
            return operation.Name.LocalName.Replace("Request", "");
        }
    }
}
