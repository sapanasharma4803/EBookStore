using EBookStore.Web.Data;
using EBookStore.Web.Helper;
using EBookStore.Web.Middleware;
using EBookStore.Web.Models;
using EBookStore.Web.Service;
using EBookStore.Web.Service.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using Serilog;
using Serilog.Events;
using Microsoft.AspNetCore.Http.Features;


var builder = WebApplication.CreateBuilder(args);

builder.Services.AddResponseCompression();
builder.Services.AddHttpContextAccessor();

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
    options.UseMySql(connectionstring, new MySqlServerVersion(new Version(8, 0, 36)));
});
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 104857600; // 100 MB
});
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = 104857600; // 100 MB
});

// ===== CORS Configuration =====
//builder.Services.AddCors(options =>
//{
//    options.AddPolicy("AllowAll", policy =>
//    {
//        policy
//            .AllowAnyOrigin()
//            .AllowAnyMethod()
//            .AllowAnyHeader();
//    });
//});

builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactApp", policy =>
    {
        policy.WithOrigins(
            "http://localhost:5178",
            "http://localhost:5177",
            "http://localhost:5176",
            "http://localhost:5175",
            "http://localhost:5174",
            "http://localhost:5173",
            "http://ebookapp.cloudpulsetech.in",
            "https://ebookapp.cloudpulsetech.in"
        )
        .AllowAnyHeader()
        .AllowAnyMethod()
        .AllowCredentials();
    });
});
//builder.Services.AddCors(options =>
//{
//    options.AddPolicy("ReactApp", policy =>
//    {
//        policy
//            .WithOrigins(
//                "http://localhost:5175",
//                "http://localhost:5176",
//                "http://ebookapp.cloudpulsetech.in"
//            )
//            .AllowAnyMethod()
//            .AllowAnyHeader()
//            .AllowCredentials();
//    });
//});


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

builder.Services.AddScoped<IAcademicPartnershipService, AcademicPartnershipService>();
builder.Services.AddScoped<ICertificationService, CertificationService>();
builder.Services.AddScoped<IEnquiryService, EnquiryService>();
builder.Services.AddScoped<ILibrarylicensingService, LibrarylicensingService>();
builder.Services.AddScoped<IRequestquoteService, RequestquoteService>();
builder.Services.AddScoped<ISupportService, SupportService>();
builder.Services.AddScoped<ICountryService, CountryService>();
builder.Services.AddScoped<IStateService, StateService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<ICustomerService, CustomerService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IMessageTemplateService, MessageTemplateService>();
builder.Services.AddScoped<ISocialLinkService, SocialLinkService>();
builder.Services.AddScoped<IBulkOrderService, BulkOrderService>();
builder.Services.AddScoped<IAuthorService, AuthorService>();
builder.Services.AddScoped<IWebsiteSettingService, WebsiteSettingService>();

builder.Services.AddScoped<ICmsPageService, CmsPageService>();
builder.Services.AddScoped<ICmsVideoService, CmsVideoService>();
builder.Services.AddScoped<IFaqService, FaqService>();
builder.Services.AddScoped<ITransactionService, TransactionService>();

builder.Services.AddScoped<ISalesReportService, SalesReportService>();
builder.Services.AddScoped<IBookPerformanceReportService, BookPerformanceReportService>();
builder.Services.AddScoped<ICustomerReportService, CustomerReportService>();
builder.Services.AddScoped<ILicensingReportService, LicensingReportService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();

builder.Services.AddScoped<IAdminUserService, AdminUserService>();
builder.Services.AddScoped<IBookService, BookService>();
builder.Services.AddScoped<IBookTemplateService, BookTemplateService>();
builder.Services.AddScoped<ICreateFactBookService, CreateFactBookService>();
builder.Services.AddSingleton<FactbookPdfV1Queue>();
builder.Services.AddScoped<IFactbookPdfV1JobService, FactbookPdfV1JobService>();
builder.Services.AddScoped<FactbookPdfV1Generator>();
builder.Services.AddHostedService<FactbookPdfV1BackgroundService>();
builder.Services.AddScoped<IPaymentService, CcAvenuePaymentService>();
builder.Services.AddScoped<EmailService>();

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
builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("EmailSettings"));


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

builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "DataProtectionKeys")))
    .SetApplicationName("EBookStoreApp");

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
app.UseStaticFiles();
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/author")),
    RequestPath = "/upload/author"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/book")),
    RequestPath = "/upload/book"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/book_banner")),
    RequestPath = "/upload/book_banner"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/category")),
    RequestPath = "/upload/category"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/category_banner")),
    RequestPath = "/upload/category_banner"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/certificate")),
    RequestPath = "/upload/certificate"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/cmspage")),
    RequestPath = "/upload/cmspage"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/cmsvideo")),
    RequestPath = "/upload/cmsvideo"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/profile")),
    RequestPath = "/upload/factbook"
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
    Path.Combine(app.Environment.WebRootPath, "upload/profile")),
    RequestPath = "/upload/profile"
});

var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".svg"] = "image/svg+xml";

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(
        Path.Combine(app.Environment.WebRootPath, "upload", "state")),
    RequestPath = "/upload/state",
    ServeUnknownFileTypes = true,
    DefaultContentType = "image/svg+xml",
    ContentTypeProvider = contentTypeProvider,
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["Access-Control-Allow-Origin"] = "*";
    }
});

app.UseRouting();

//app.UseCors("AllowAll"); // Apply the CORS policy Just After Routing
app.UseCors("ReactApp");
app.Use(async (context, next) =>
{
    if (HttpMethods.IsOptions(context.Request.Method))
    {
        context.Response.StatusCode = StatusCodes.Status204NoContent;
        await context.Response.CompleteAsync();
        return;
    }

    await next();
});


app.UseSession(); // Enables session management
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api"),
    appBuilder =>
    {
        appBuilder.UseMiddleware<AreaAdminSessionMiddleware>();
    });


//app.UseMiddleware<AreaAdminSessionMiddleware>();  // Admin Area Login Middleware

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
