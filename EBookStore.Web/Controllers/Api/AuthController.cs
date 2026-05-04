using DocumentFormat.OpenXml.Spreadsheet;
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
        }

        [HttpGet("shibboleth/callback")]
        public async Task<IActionResult> Callback(
        [FromQuery] string? idp,
        [FromQuery] string? mail,
        [FromQuery] string? affiliation,
        [FromQuery] string? entitlement)
        {

            if (string.IsNullOrWhiteSpace(idp) && string.IsNullOrWhiteSpace(mail) && string.IsNullOrWhiteSpace(affiliation) && string.IsNullOrWhiteSpace(entitlement))
                return RedirectFailed("missing details");
            
            var customer = await _db.Customers
    .FirstOrDefaultAsync(x => x.CustomerEmail == mail);

            if (customer == null)
            {
                customer = new Customer
                {
                    CustomerEmail = mail,
                    Status = CustomerStatus.Active,
                    IsEmailVerified = false,
                    CreatedDate = DateTime.UtcNow,
                    LastLogin = DateTime.UtcNow
                };

                _db.Customers.Add(customer);
                await _db.SaveChangesAsync();
                //pendin task-
                //Add column in table for shibbolath user (upgrade code required)
                //Form shibbolath sp php code sending plain text we need token/encryption also
            }
            else
            {
                customer.LastLogin = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }

            var token = GenerateJwtToken(customer);

            Response.Cookies.Append("app_token", token.AccessToken, new CookieOptions
            {
                HttpOnly = true,

                // For HTTP testing:
                Secure = false,
                SameSite = SameSiteMode.Lax,

                // For HTTPS production use:
                // Secure = true,
                // SameSite = SameSiteMode.None,

                Expires = token.ExpiresAt
            });

            var successUrl = "https://ebookapp.cloudpulsetech.in/indiastatpublications/shibboleth-success";
            // we need to update url 

            return Redirect(successUrl);
        }

        [HttpGet("shibboleth/me")]
        public IActionResult Me()
        {
            var token = Request.Cookies["app_token"];

            if (string.IsNullOrWhiteSpace(token))
            {
                return Unauthorized(new
                {
                    isAuthenticated = false,
                    message = "Login cookie not found."
                });
            }

            var jwtSettings = _configuration.GetSection("JwtSettings");

            if (string.IsNullOrWhiteSpace(jwtSettings["Key"]))
            {
                return Unauthorized(new
                {
                    isAuthenticated = false,
                    message = "JWT key missing."
                });
            }

            var keyBytes = Convert.FromBase64String(jwtSettings["Key"]!);
            var securityKey = new SymmetricSecurityKey(keyBytes);
            var tokenHandler = new JwtSecurityTokenHandler();

            try
            {
                tokenHandler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = securityKey,

                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings["Issuer"],

                    ValidateAudience = true,
                    ValidAudience = jwtSettings["Audience"],

                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(2)
                }, out var validatedToken);

                var jwtToken = (JwtSecurityToken)validatedToken;

                var customerId = jwtToken.Claims
                    .FirstOrDefault(x => x.Type == JwtRegisteredClaimNames.Sub)?.Value;

                var customerName = jwtToken.Claims
                    .FirstOrDefault(x => x.Type == JwtRegisteredClaimNames.Name)?.Value;

                var customerEmail = jwtToken.Claims
                    .FirstOrDefault(x => x.Type == JwtRegisteredClaimNames.Email)?.Value;

                var customerType = jwtToken.Claims
                    .FirstOrDefault(x => x.Type == "customerType")?.Value;

                return Ok(new
                {
                    isAuthenticated = true,
                    data = new
                    {
                        id = customerId,
                        accessToken = token,
                        customerName = customerName,
                        customerEmail = customerEmail,
                        customerType = customerType
                    }
                });
            }
            catch (SecurityTokenExpiredException)
            {
                return Unauthorized(new
                {
                    isAuthenticated = false,
                    message = "Login token expired."
                });
            }
            catch
            {
                return Unauthorized(new
                {
                    isAuthenticated = false,
                    message = "Invalid login token."
                });
            }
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
                Id=customer.CustomerId,
                AccessToken = new JwtSecurityTokenHandler().WriteToken(token),
                ExpiresAt = expires
            };
        }

        private IActionResult RedirectFailed(string reason)
        {
            var failedUrl = "https://ebookapp.cloudpulsetech.in/indiastatpublications/checkout";

            return Redirect($"{failedUrl}?reason={Uri.EscapeDataString(reason)}");
        }
    }
}
