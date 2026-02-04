using EBookStore.Web.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/countries")]
    [ApiController]
    public class CountryController : ControllerBase
    {
        private readonly MyDBContext _context;

        public CountryController(MyDBContext context)
        {
            _context = context;
        }

        // GET: api/countries
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var countries = await _context.Countries
                .Where(x => x.Status)
                .OrderBy(x => x.CountryName)
                .Select(x => new
                {
                    x.CountryId,
                    x.CountryName,
                    x.CountryCodeAlpha2,
                    x.PhoneCountryCode
                })
                .ToListAsync();

            return Ok(countries);
        }
    }
}
