using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/contactenquiries")]
    [ApiController]
    public class ContactEnquiryController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public ContactEnquiryController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/contactenquiries
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] ContactEnquiryDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new ContactEnquiryDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.contact_inquiry.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Contact inquiry submitted successfully",
                id = entity.Id
            });
        }
    }
}
