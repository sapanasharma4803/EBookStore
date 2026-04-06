using Microsoft.Playwright;

namespace EBookStore.Web.Service
{
    public static class FactbookPdfGenerator
    {
        public static async Task<string> GeneratePdfAsync(
            string htmlUrl,
            string pdfRoot,
            string baseUrl
        )
        {
            var jobId = Guid.NewGuid().ToString("N");
            var pdfPath = Path.Combine(pdfRoot, $"{jobId}.pdf");

            //Build full hosting URL            
            var url = baseUrl + htmlUrl; // adjust port if needed

            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(
                new BrowserTypeLaunchOptions { Headless = true });

            var page = await browser.NewPageAsync();
            await page.GotoAsync(url, new PageGotoOptions { WaitUntil = WaitUntilState.NetworkIdle });

            await page.PdfAsync(new PagePdfOptions
            {
                Path = pdfPath,
                Format = "A4",
                PrintBackground = true
            });

            return "/upload/factbook/pdf/" + jobId + ".pdf";
        }
    }
}
