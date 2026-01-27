using EBookStore.Web.Data;
using EBookStore.Web.Helper;
using EBookStore.Web.Middleware;
using EBookStore.Web.Service;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Events;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCompression();

// Add services to the container.
builder.Services.AddControllersWithViews();

//Serilog
//Determine log folder inside the app base directory
var logFolder = Path.Combine(AppContext.BaseDirectory, "Logs");
//Ensure Logs folder exists
if (!Directory.Exists(logFolder))
{
    Directory.CreateDirectory(logFolder);
}
// Configure Serilog to write rolling log files
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .MinimumLevel.Information()
    .Enrich.FromLogContext()
    .WriteTo.Console() // Also log to console for dev & container logs
    .WriteTo.File(
        path: Path.Combine(logFolder, "log-.txt"),   // logs/log-YYYYMMDD.txt
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,                   // keep last 30 days logs
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}"
    )
    .CreateLogger();

//Replace default logger with Serilog
builder.Host.UseSerilog();

// MY SQL DB Connection
var connectionstring = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<MyDBContext>(options =>
{
    options.UseMySql(connectionstring, ServerVersion.AutoDetect(connectionstring));
});

// ===== CORS Configuration =====
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy
            .AllowAnyOrigin()   
            .AllowAnyMethod()
            .AllowAnyHeader();
    });
});


// Configure DistributedMemoryCache and Session
builder.Services.AddDistributedMemoryCache(); // Enables memory caching for session storage
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30); // Session timeout duration
    options.Cookie.HttpOnly = true;                // Prevents client-side script access
    options.Cookie.IsEssential = true;             // Ensures cookie is stored even if consent isn't provided
});

builder.Services.AddScoped<IUserService, UserService>();

builder.Services.AddScoped<ISiteSettingService, SiteSettingService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();


builder.Services.Configure<EncryptionSettings>(
    builder.Configuration.GetSection("EncryptionSettings"));


// Add Swagger and MVC services

builder.Services.AddEndpointsApiExplorer();

builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "eBook Store API",
        Version = "v1",
        Description = "Public and internal APIs for eBook Store"
    });
});


var jwtSettings = builder.Configuration.GetSection("JwtSettings");

var jwtKey = jwtSettings["Key"]
    ?? throw new Exception("JWT Key is missing");

// Validate key length (Base64)
var keyBytes = Convert.FromBase64String(jwtKey);
if (keyBytes.Length < 32)
    throw new Exception("JWT key must be at least 256 bits (32 bytes)");

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings["Issuer"],
            ValidAudience = jwtSettings["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(keyBytes),

            ClockSkew = TimeSpan.Zero
        };
    });


var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseResponseCompression(); // Should before UseStaticFiles and UseRouting

if (app.Environment.IsDevelopment() || app.Environment.IsStaging())
{
    app.UseSwagger();

    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "eBook Store API v1");
        options.RoutePrefix = "swagger"; // https://domain/swagger
    });
}
app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/profile")),
    RequestPath = "/upload/profile"
});

app.UseRouting();

app.UseCors("AllowAll"); // Apply the CORS policy Just After Routing

app.UseSession(); // Enables session management
app.UseMiddleware<AreaAdminSessionMiddleware>();  // Admin Area Login Middleware

app.UseAuthentication();  // FOr JWT
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapControllers();

app.Run();
