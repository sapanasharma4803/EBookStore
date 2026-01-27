using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/librarylicenses")]
    [ApiController]
    public class LibraryLicenseController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public LibraryLicenseController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/librarylicenses
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] LibraryLicenseDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new LibraryLicenseDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.library_licensing.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Library license submitted successfully",
                id = entity.Id
            });
        }
    }
}
