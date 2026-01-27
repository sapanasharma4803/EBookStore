using EBookStore.Web.DTOs;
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
        public DbSet<AdminUser> adminUser { get; set; } // Main Admin
        public DbSet<AdminUserAddress> adminUserAddress { get; set; }

        public DbSet<Role> Roles { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }

        // Book Related
        public DbSet<Book> Books { get; set; }
        public DbSet<Category> category { get; set; }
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
        public DbSet<CartItem> cartitem { get; set; }
        public DbSet<Transaction> Transactions { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }
        
        // Website Related
        public DbSet<WebsiteSettings> WebsiteSettings { get; set; }
        public DbSet<WebsiteContent> WebsiteContents { get; set; }
        
        public DbSet<SocialLink> SocialLinks { get; set; }
        public DbSet<MessageTemplate> MessageTemplates { get; set; }
        public DbSet<Country> Countries { get; set; }

        //Front end related
        public DbSet<Menu> Menus { get; set; }
        public DbSet<cms_pages> CmsPages { get; set; }
        public DbSet<cms_video_pages> cms_video_pages { get; set; }
        public DbSet<cms_videos> cms_videos { get; set; }

        public DbSet<BulkOrderDto> bulk_orders { get; set; }
        public DbSet<LibraryLicenseDto> library_licensing { get; set; }
        public DbSet<AcademicPartnerDto> academic_partnership { get; set; }
        public DbSet<ContactEnquiryDto> contact_inquiry { get; set; }
        public DbSet<UserSupportDto> user_support { get; set; }
        public DbSet<RequestQuoteDto> request_quote { get; set; }
        public DbSet<Certification> certifications { get; set; }
        public DbSet<CertificationImage> certification_images { get; set; }
        public DbSet<FaqDto> faqs { get; set; }

        //Recommendation list
        public DbSet<RecommendationDto> recommendations {  get; set; }

        //Cart, Wish list and Checkout       
        public DbSet<Wishlist> wishlist { get; set; }
        public DbSet<Orders> Orders { get; set; }
        public DbSet<Order_Items> Order_Items { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<AdminUser>().ToTable("adminuser");
            modelBuilder.Entity<AdminUserAddress>().ToTable("adminuseraddresses");

            modelBuilder.Entity<Role>().ToTable("role");
            modelBuilder.Entity<UserRole>().ToTable("userrole");

            modelBuilder.Entity<Book>().ToTable("book");
            //modelBuilder.Entity<Category>().ToTable("category");
            modelBuilder.Entity<Category>()
                        .HasOne(c => c.ParentCategory)
                        .WithMany(c => c.Children)
                        .HasForeignKey(c => c.ParentCategoryId)
                        .OnDelete(DeleteBehavior.Restrict);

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
            modelBuilder.Entity<Menu>().ToTable("menu");            
            modelBuilder.Entity<cms_pages>().ToTable("cms_pages");
            modelBuilder.Entity<cms_video_pages>().ToTable("cms_video_pages");
            
            modelBuilder.Entity<cms_videos>()
            .HasOne(v => v.cms_video_pages)
            .WithMany(p => p.cms_videos)
            .HasForeignKey(v => v.video_page_id)
            .HasPrincipalKey(p => p.video_page_id);

            modelBuilder.Entity<BulkOrderDto>().ToTable("bulk_orders");
            modelBuilder.Entity<LibraryLicenseDto>().ToTable("library_licensing");
            modelBuilder.Entity<AcademicPartnerDto>().ToTable("academic_partnership");
            modelBuilder.Entity<ContactEnquiryDto>().ToTable("contact_inquiry");
            modelBuilder.Entity<UserSupportDto>().ToTable("user_support");
            modelBuilder.Entity<RequestQuoteDto>().ToTable("request_quote");

            modelBuilder.Entity<Certification>(entity =>
            {
                entity.ToTable("certifications");
                entity.HasKey(e => e.id);
            });

            modelBuilder.Entity<CertificationImage>(entity =>
            {
                entity.ToTable("certification_images");
                entity.HasKey(e => e.id);

                // 🔥 EXPLICIT FK MAPPING
                entity.Property(e => e.certification_id)
                      .HasColumnName("certification_id");

                entity.HasOne(e => e.certification)
                      .WithMany(c => c.certification_images)
                      .HasForeignKey(e => e.certification_id)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            modelBuilder.Entity<FaqDto>().ToTable("faqs");

            modelBuilder.Entity<RecommendationDto>().ToTable("recommendations");

            modelBuilder.Entity<Wishlist>()
            .HasOne(w => w.Book)
            .WithMany()
            .HasForeignKey(w => w.book_id);

            modelBuilder.Entity<Orders>()
            .HasMany(o => o.items)
            .WithOne(i => i.order)
            .HasForeignKey(i => i.order_id)
            .OnDelete(DeleteBehavior.Cascade);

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
