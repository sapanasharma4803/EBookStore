using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.Enum;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/auth")]
    [ApiController]
    public class AuthController : BaseApiController
    {
        private readonly MyDBContext _db;
        private readonly IConfiguration _configuration;
        public AuthController(MyDBContext db, IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
        }

        [HttpPost("signup")]
        public async Task<IActionResult> Signup(CustomerSignupRequest request)
        {
            if (!ModelState.IsValid)
                return Failure("Invalid input data");

            var emailExists = await _db.Customers
                .AnyAsync(x => x.CustomerEmail == request.Email);

            if (emailExists)
                return Failure("Email already registered");

            var customer = new Customer
            {
                CustomerEmail = request.Email,
                Status = CustomerStatus.Active,
                IsEmailVerified = false,
                CreatedDate = DateTime.UtcNow,
                LastLogin = DateTime.UtcNow
            };

            _db.Customers.Add(customer);
            await _db.SaveChangesAsync();

            var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);

            var credential = new CustomerCredential
            {
                CustomerId = customer.CustomerId,
                PasswordHash = passwordHash,
                IsLocked = false
            };

            _db.CustomerCredentials.Add(credential);
            await _db.SaveChangesAsync();

            return Success(new { }, "Signup successful");
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(CustomerLoginRequest request)
        {
            if (!ModelState.IsValid)
                return Failure("Invalid input data");

            //var customer = await _db.Customers
            //    .Include(c => c.CustomerCredential)
            //    .FirstOrDefaultAsync(x => x.CustomerEmail == request.Email);

            var credential = await _db.CustomerCredentials
      .Include(cc => cc.Customer)
      .FirstOrDefaultAsync(cc => cc.Customer.CustomerEmail == request.Email);

            if (credential == null || credential.Customer == null)
                return Failure("Invalid email or password", 401);

            if (credential.IsLocked)
                return Failure("Account is locked", 403);

            var passwordValid = BCrypt.Net.BCrypt.Verify(
                request.Password,
                credential.PasswordHash);

            if (!passwordValid)
                return Failure("Invalid email or password", 401);

            // Update last login
            credential.Customer.LastLogin = DateTime.UtcNow;
            await _db.SaveChangesAsync();

            var token = GenerateJwtToken(credential.Customer);

            return Success(token, "Login successful");
            //return Success(new { }, "Login successful");
        }
        private LoginResponse GenerateJwtToken(Customer customer)
        {
            var jwtSettings = _configuration.GetSection("JwtSettings");

            var keyBytes = Convert.FromBase64String(jwtSettings["Key"]!);
            var securityKey = new SymmetricSecurityKey(keyBytes);
            var credentials = new SigningCredentials(securityKey, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, customer.CustomerId.ToString()),
            new Claim(JwtRegisteredClaimNames.Name, customer.CustomerName ?? ""),
            new Claim(JwtRegisteredClaimNames.Email, customer.CustomerEmail ?? ""),
            new Claim("customerType", customer.CustomerType.ToString())
        };

            var expires = DateTime.UtcNow.AddMinutes(
                Convert.ToInt32(jwtSettings["ExpireMinutes"]));

            var token = new JwtSecurityToken(
                issuer: jwtSettings["Issuer"],
                audience: jwtSettings["Audience"],
                claims: claims,
                expires: expires,
                signingCredentials: credentials
            );

            return new LoginResponse
            {
                AccessToken = new JwtSecurityTokenHandler().WriteToken(token),
                ExpiresAt = expires
            };
        }
    }
}
