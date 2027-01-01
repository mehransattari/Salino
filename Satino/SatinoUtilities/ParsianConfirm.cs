using System.Globalization;
using System.Net.Http;
using System.Security;
using System.Text;
using System.Xml.Linq;

namespace Satino.SatinoUtilities
{
    public sealed record ParsianConfirmResult(int Status, long Rrn, string MaskedCard)
    {
        private const int AlreadyConfirmed = -1533;
        public bool IsSuccess => (Status == 0 && Rrn > 0) || Status == AlreadyConfirmed;
    }

    /// <summary>
    /// Parsian's ConfirmPayment call. The bank's form post alone proves nothing, so an order is paid only after this.
    /// Plain SOAP instead of a WCF client: a mismatched WCF contract would read a missing Status as 0, which means success.
    /// </summary>
    public static class ParsianConfirm
    {
        private const string Ns = "https://pec.Shaparak.ir/NewIPGServices/Confirm/ConfirmService";
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

        public static ParsianConfirmResult Send(ParsianOptions options, long token)
        {
            var envelope = "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<soap:Envelope xmlns:soap=\"http://schemas.xmlsoap.org/soap/envelope/\"><soap:Body>" +
                $"<ConfirmPayment xmlns=\"{Ns}\"><requestData>" +
                $"<LoginAccount>{SecurityElement.Escape(options.LoginAccount)}</LoginAccount>" +
                $"<Token>{token.ToString(CultureInfo.InvariantCulture)}</Token>" +
                "</requestData></ConfirmPayment></soap:Body></soap:Envelope>";
            using var request = new HttpRequestMessage(HttpMethod.Post, options.ConfirmUrl)
            {
                Content = new StringContent(envelope, Encoding.UTF8, "text/xml")
            };
            request.Headers.Add("SOAPAction", $"\"{Ns}/ConfirmPayment\"");
            using var response = Http.Send(request);
            response.EnsureSuccessStatusCode();
            using var body = response.Content.ReadAsStream();
            return Parse(XDocument.Load(body));
        }

        public static ParsianConfirmResult Parse(XDocument document)
        {
            var result = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "ConfirmPaymentResult")
                ?? throw new InvalidOperationException("Parsian confirm response has no result.");
            string Value(string name) => result.Elements().FirstOrDefault(e => e.Name.LocalName == name)?.Value;
            if (!int.TryParse(Value("Status"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var status))
                throw new InvalidOperationException("Parsian confirm response has no status.");
            long.TryParse(Value("RRN"), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var rrn);
            return new ParsianConfirmResult(status, rrn, Value("CardNumberMasked"));
        }
    }
}
