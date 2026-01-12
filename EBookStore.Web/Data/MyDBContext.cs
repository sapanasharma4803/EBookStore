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
        public DbSet<BookImage> BookImages { get; set; }
        public DbSet<States> States { get; set; }
        

        // Customer Related
        public DbSet<Customer> Customers { get; set; }
        public DbSet<CustomerCredential> CustomerCredentials { get; set; }
        public DbSet<CustomerAddress> CustomerAddresses { get; set; }


        // Order Related
        public DbSet<CartItem> CartItems { get; set; }
        public DbSet<Transaction> Transactions { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        

        // Website Related


        public DbSet<WebsiteSettings> WebsiteSettings { get; set; }
        public DbSet<WebsiteContent> WebsiteContents { get; set; }
        
        public DbSet<SocialLink> SocialLinks { get; set; }
        public DbSet<MessageTemplate> MessageTemplates { get; set; }
        public DbSet<Country> Countries { get; set; }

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
            modelBuilder.Entity<BookImage>().ToTable("bookimage");
            
            modelBuilder.Entity<Customer>().ToTable("customer");
            modelBuilder.Entity<CustomerCredential>().ToTable("customercredential");
            modelBuilder.Entity<CustomerAddress>().ToTable("customeraddress");

            modelBuilder.Entity<CartItem>().ToTable("cartitem");
            modelBuilder.Entity<Transaction>().ToTable("transaction");
            modelBuilder.Entity<OrderItem>().ToTable("orderitem"); 

            modelBuilder.Entity<WebsiteSettings>().ToTable("websitesettings");
            modelBuilder.Entity<WebsiteContent>().ToTable("websitecontent");
            modelBuilder.Entity<SocialLink>().ToTable("sociallink");
            modelBuilder.Entity<Country>().ToTable("country");
            modelBuilder.Entity<MessageTemplate>().ToTable("messagetemplate");
            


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
