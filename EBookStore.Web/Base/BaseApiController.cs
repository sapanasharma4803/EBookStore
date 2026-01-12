using EBookStore.Web.Responses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace EBookStore.Web.Base
{
    [ApiController]
    public class BaseApiController : ControllerBase
    {
        protected IActionResult Success<T>(T data, string message = "Success", int statusCode = 200)
        {
            return StatusCode(statusCode, new ApiResponse<T>
            {
                Success = true,
                StatusCode = statusCode,
                Message = message,
                Data = data
            });
        }

        protected IActionResult Failure(string message = "Failed", int statusCode = 400)
        {
            return StatusCode(statusCode, new ApiResponse<string>
            {
                Success = false,
                StatusCode = statusCode,
                Message = message,
                Data = null
            });
        }

        protected IActionResult PaginatedSuccess<T>(T data, int pageNumber, int pageSize, int totalRecords, string message = "Success", int statusCode = 200)
        {
            return StatusCode(statusCode, new PagedResponse<T>
            {
                Success = true,
                StatusCode = statusCode,
                Message = message,
                Data = data,
                PageNumber = pageNumber,
                PageSize = pageSize,
                TotalRecords = totalRecords
            });
        }
    }
}
