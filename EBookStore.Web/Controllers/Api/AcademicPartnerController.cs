using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/academicpartners")]
    [ApiController]
    public class AcademicPartnerController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public AcademicPartnerController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/academicpartners
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AcademicPartnerDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new AcademicPartnerDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.academic_partnership.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Academic partnership submitted successfully",
                id = entity.Id
            });
        }
    }
}
