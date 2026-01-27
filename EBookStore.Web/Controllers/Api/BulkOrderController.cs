using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/bulkorders")]
    [ApiController]
    public class BulkOrderController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public BulkOrderController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/bulkorders
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] BulkOrderDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new BulkOrderDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.bulk_orders.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Bulk orders submitted successfully",
                id = entity.Id
            });
        }
    }
}
