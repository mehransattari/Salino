using Satino.Areas.Admin.Models;
using Satino.DataLayer;
using Satino.SatinoUtilities;

namespace Satino.Areas.Admin.Controllers
{
    /// <summary>The whole catalog out to a CSV file and back in, always through a preview.</summary>
    [Area("Admin")]
    [Authorize(Roles = "Admin1")]
    [AutoValidateAntiforgeryToken]
    public class ProductTransferController(ILogger<ProductTransferController> log) : SatinoController
    {
        // A little more than the file, for the other fields of the form.
        private const int MaxRequest = ProductTransfer.MaxBytes + 64 * 1024;

        private readonly SatinoContext db = new();

        private ProductTransfer Transfer => new(db, Server, User.Identity.Name, log);

        public ActionResult Index() => View();

        public ActionResult Export() => File(Transfer.Export(), "text/csv", $"products-{DateTime.Now:yyyyMMdd-HHmm}.csv");

        [HttpPost]
        [RequestSizeLimit(MaxRequest)]
        public ActionResult Preview(IFormFile file) => Run(file, content => Transfer.Preview(content));

        [HttpPost]
        [RequestSizeLimit(MaxRequest)]
        public ActionResult Apply(IFormFile file, string stamp) => Run(file, content => Transfer.Apply(content, stamp));

        private ActionResult Run(IFormFile file, Func<byte[], TransferResult> job)
        {
            if (file == null || file.Length == 0) return Refuse("یک فایل CSV انتخاب کنید.");
            if (file.Length > ProductTransfer.MaxBytes) return Refuse("حجم فایل باید حداکثر ۵ مگابایت باشد.");
            using var content = new MemoryStream();
            file.CopyTo(content);
            try { return CamelJson(job(content.ToArray())); }
            catch (FormatException e) { return Refuse(e.Message); }
        }

        private ActionResult Refuse(string message)
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return CamelJson(SaveResult.Fail(message));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) db.Dispose();
            base.Dispose(disposing);
        }
    }
}
