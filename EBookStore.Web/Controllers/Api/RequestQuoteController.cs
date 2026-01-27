using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/requestquotes")]
    [ApiController]
    public class RequestQuoteController : BaseApiController
    {
        readonly MyDBContext _context;
        private readonly IConfiguration _configuration;

        public RequestQuoteController(MyDBContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // POST: api/requestquotes
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] RequestQuoteDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var entity = new RequestQuoteDto
            {
                FullName = dto.FullName,
                Email = dto.Email,
                Organisation = dto.Organisation,
                Designation = dto.Designation,
                MobileNo = dto.MobileNo,
                Address = dto.Address,
                Query = dto.Query
            };

            _context.request_quote.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Request quote submitted successfully",
                id = entity.Id
            });
        }
    }
}