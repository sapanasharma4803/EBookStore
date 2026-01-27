using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/usersupports")]
    [ApiController]
    public class UserSupportController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public UserSupportController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/usersupports
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] UserSupportDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new UserSupportDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.user_support.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Support submitted successfully",
                id = entity.Id
            });
        }
    }
}
