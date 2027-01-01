using System.ServiceModel;

namespace Satino.SatinoUtilities
{
    public class PaymentOptions
    {
        public ZarinPalOptions ZarinPal { get; set; } = new();
        public ParsianOptions Parsian { get; set; } = new();

        /// <summary>Set once at startup from the "Payment" configuration section.</summary>
        public static PaymentOptions Current { get; set; } = new();

        /// <summary>HTTPS always, except for a gateway running on this same machine.</summary>
        internal static BasicHttpBinding BindingFor(string url)
        {
            var uri = new Uri(url);
            return new BasicHttpBinding(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback
                ? BasicHttpSecurityMode.None
                : BasicHttpSecurityMode.Transport);
        }
    }

    public class ZarinPalOptions
    {
        public string MerchantId { get; set; }
        public bool UseSandbox { get; set; } = true;
        /// <summary>Optional: replaces the addresses below, for example with a local fake gateway.</summary>
        public string ServiceUrlOverride { get; set; }
        public string ServiceUrl => !string.IsNullOrWhiteSpace(ServiceUrlOverride) ? ServiceUrlOverride : UseSandbox
            ? "https://sandbox.zarinpal.com/pg/services/WebGate/service"
            : "https://www.zarinpal.com/pg/services/WebGate/service";
        public string StartPayUrl => UseSandbox
            ? "https://sandbox.zarinpal.com/pg/StartPay/"
            : "https://www.zarinpal.com/pg/StartPay/";

        public ServiceZarinPalTest.PaymentGatewayImplementationServicePortTypeClient CreateClient() =>
            new(PaymentOptions.BindingFor(ServiceUrl), new EndpointAddress(ServiceUrl));
    }

    public class ParsianOptions
    {
        /// <summary>Set to false to hide this gateway and refuse new payments through it.</summary>
        public bool Enabled { get; set; } = true;
        public string LoginAccount { get; set; }
        /// <summary>Site root Parsian redirects back to, e.g. http://salinotbz.ir</summary>
        public string CallbackBaseUrl { get; set; }
        public string ServiceUrl { get; set; } = "https://pec.shaparak.ir/NewIPGServices/Sale/SaleService.asmx";
        public string ConfirmUrl { get; set; } = "https://pec.shaparak.ir/NewIPGServices/Confirm/ConfirmService.asmx";
        public string StartPayUrl { get; set; } = "https://pec.shaparak.ir/NewIPG/?token=";

        public ParsianSale.SaleServiceSoapClient CreateClient() =>
            new(PaymentOptions.BindingFor(ServiceUrl), new EndpointAddress(ServiceUrl));
    }
}
