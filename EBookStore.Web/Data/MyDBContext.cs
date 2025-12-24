using EBookStore.Web.Models;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace EBookStore.Web.Data
{
    public class MyDBContext : DbContext
    {
        public MyDBContext(DbContextOptions<MyDBContext> options) : base(options)
        {

        }

        // Admin User
        public DbSet<AdminUser> AdminUser { get; set; } // Main Admin
        public DbSet<Role> Roles { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }


        // Book Related
        public DbSet<Book> Books { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<BookTag> BookTags { get; set; }
        public DbSet<BookCategory> BookCategories { get; set; }
        public DbSet<BookPrice> BookPrices { get; set; }
        public DbSet<BookState> BookStates { get; set; }
        public DbSet<States> States { get; set; }


        // Order Related

        // Website Related

        public DbSet<WebsiteSettings> WebsiteSettings { get; set; }
        
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<AdminUser>().ToTable("adminuser");
            modelBuilder.Entity<Role>().ToTable("role");
            modelBuilder.Entity<UserRole>().ToTable("userrole");

            modelBuilder.Entity<Book>().ToTable("book");
            modelBuilder.Entity<Category>().ToTable("category");
            modelBuilder.Entity<BookTag>().ToTable("booktag");
            modelBuilder.Entity<BookCategory>().ToTable("bookcategory");
            modelBuilder.Entity<States>().ToTable("states");
            modelBuilder.Entity<BookState>().ToTable("bookstate");
            modelBuilder.Entity<BookPrice>().ToTable("bookprice");


            modelBuilder.Entity<WebsiteSettings>().ToTable("websitesettings");

            // Seed default data for WebsiteSettings // Seed Data
            modelBuilder.Entity<WebsiteSettings>().HasData(
                new WebsiteSettings
                {
                    Id = 1, // Make sure to set a valid ID for the seed data
                    ToEmail = "info@indiastatpublications.com",
                    FromEmail = "info@indiastatpublications.com",
                    GeneralEmail = "info@indiastatpublications.com",
                    Logo = "",
                    Favicon = "",
                    BusinessName = "indiastatpublications",
                    StoreURL = "https://www.indiastatpublications.com/",
                    StoreName = "indiastatpublications",
                    PhoneNumber = "+1234567890",
                    Address = "123 Example St, Example City, EX 12345",
                    RegistrationNumber = "123456789",
                    GoogleAnalyticsCode = ""
                });

        }
    }
}
